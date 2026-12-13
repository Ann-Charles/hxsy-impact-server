using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public static class KeyCombinePlanner
{
    public static (InventorySnapshot Inventory, long Instance) Plan(CharacterAssetMutationContext context, long character,
        InventoryAddress source, KeyCombineDefinition recipe, long now, Func<uint, ItemDefinition?> resolve,
        ClientResourceCatalog resources, bool preview, long? expectedInstance = null)
    {
        var before = context.State.Inventory; var definition = resolve(recipe.Material)
            ?? throw new InvalidDataException("key-combine-material-missing");
        var bag = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bag && c.GroupId == source.Group);
        var item = bag is null ? null : before.Items.SingleOrDefault(i => i.ContainerId == bag.Id && i.Slot == source.Slot);
        if (source.Kind != 0 || item is null || item.TemplateId != recipe.Material || item.CharacterId != character
            || expectedInstance is not null && item.InstanceId != expectedInstance
            || context.State.Profile.Level < Math.Max(recipe.Level, definition.RequiredLevel)
            || definition.MaximumLevel != 0 && context.State.Profile.Level > definition.MaximumLevel
            || definition.RequiredClassMask != 0 && (definition.RequiredClassMask & context.State.Profile.ClassMask) == 0)
            throw new InvalidDataException("key-combine-original-source-or-level-invalid");
        var bags = BagExpansionInventory.Bags(before, resolve).Select(c => c.Id).ToHashSet();
        var consumption = InventoryConsumptionStore.PlanByTemplate(before.Items, character, recipe.Material, recipe.Count, bags);
        var after = before;
        foreach (var use in consumption)
        {
            if (ItemLifetime.UseIssue(use.Before, definition, now) is { } issue) throw new InvalidDataException(issue);
            after = ItemUseStore.PlanItemConsumption(after, character, use.Before, use.Consumed);
        }
        var product = resolve(recipe.Product) ?? throw new InvalidDataException("key-combine-product-missing");
        var prototype = new ClientQuestRewardItemCatalog(resources, resolve).Create(recipe.Product) with { CharacterId = character };
        var delivery = InventoryDeliveryPlanner.Plan(after, product, recipe.ProductCount, prototype, resolve,
            preview ? null : context.AllocateItem, now);
        return (preview ? before : delivery.After, item.InstanceId);
    }
}
