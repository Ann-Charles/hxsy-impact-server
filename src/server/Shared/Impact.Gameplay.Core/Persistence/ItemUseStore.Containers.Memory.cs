using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    private CharacterAssetMutation<ItemUseExecutionResult> PlanContainerUseMemory(CharacterAssetMutationContext context,
        long character, InventorySlot source, uint template, uint quantity, long now,
        ItemRewardContainerDefinition definition, string parameter, PlayerRuntimeHealth? health,
        long? expectedInstance, bool validateOnly, Func<long, long>? randomBelow = null,
        Func<int, int>? equipmentRandomBelow = null)
    {
        if (health is null) Reject(ItemUseError.InvalidTarget, "memory-item-live-health-required");
        var qualified = RequireMemoryItemSource(context, character, source, template, quantity, now, health, expectedInstance);
        var selection = QualifyContainerDefinition(template, definition, parameter);
        var templates = QualifyContainerRewards(template, definition);
        if (validateOnly)
        {
            // Validate every potential award without drawing RNG, allocating an
            // instance or consuming the container during a preview.
            var preview = new ItemContainerUseResult(context.State.Inventory, context.State.Inventory,
                qualified.Profile, template, quantity, 0, definition.Source);
            return new(context.State.Inventory, context.State.Profile,
                new(preview.Before, preview.After, preview.Profile, null, null) { Container = preview }) { Changed = false };
        }
        var after = PlanItemConsumption(context.State.Inventory, character, qualified.Item, checked((int)quantity));
        var total = ApplyContainerAwards(character, qualified.Item, quantity, template, definition,
            selection, templates, randomBelow, equipmentRandomBelow, prototype =>
            after = InventoryDeliveryPlanner.Plan(after, templates[prototype.TemplateId], prototype.Quantity,
                prototype, inventory.GetDefinition, context.AllocateItem, now).After);
        var originalIds = context.State.Inventory.Items.Select(i => i.InstanceId).ToHashSet();
        var receipt = new ItemContainerUseResult(context.State.Inventory, after, qualified.Profile, template,
            quantity, after.Items.Count(i => !originalIds.Contains(i.InstanceId)), definition.Source) { AwardedQuantity = total };
        return new(after, context.State.Profile,
            new(receipt.Before, receipt.After, receipt.Profile, null, null) { Container = receipt });
    }

    private static ItemContainerReward? QualifyContainerDefinition(uint template, ItemRewardContainerDefinition definition, string parameter)
    {
        if (definition.ItemId != template || definition.Rewards.Count == 0
            || definition.RequiresSelection == (definition.Draw is not null)) Reject(ItemUseError.MalformedDefinition);
        if (!definition.RequiresSelection)
        {
            if (parameter.Length != 0) Reject(ItemUseError.InvalidSelection);
            return null;
        }
        if (!TrySelection(parameter, out var id, out var property)) Reject(ItemUseError.InvalidSelection);
        var matches = definition.Rewards.Where(r => r.ItemId == id && r.PropertyId == property).ToArray();
        // Request has two tokens. Unequal quantities on equal IDs are ambiguous.
        if (matches.Length == 0 || matches.Distinct().Count() != 1) Reject(ItemUseError.InvalidSelection);
        return matches[0];
    }

    private Dictionary<uint, ItemDefinition> QualifyContainerRewards(uint template, ItemRewardContainerDefinition definition)
    {
        var creation = new Dictionary<uint, ItemDefinition>();
        foreach (var reward in definition.Rewards)
        {
            var item = inventory.GetDefinition(reward.ItemId)
                ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition, $"box={template},reward={reward.ItemId}:missing-template");
            if (reward.PropertyId != 0 || reward.Quantity == 0) Reject(ItemUseError.MalformedDefinition);
            if (reward.Equipment is { } equipment)
            {
                if (reward.StaticTemplate is not null || item.MaxStack != 1 || item.Id != equipment.TemplateId
                    || item.ItemType != equipment.ItemType || item.RequiredLevel != equipment.RequiredLevel
                    || !item.EffectIds.SequenceEqual(equipment.FixedEffectIds)) Reject(ItemUseError.MalformedDefinition);
            }
            else if (reward.StaticTemplate is not { } expected || expected.Id != item.Id
                || expected.ItemType != item.ItemType || expected.MaxStack != item.MaxStack
                || !expected.EffectIds.SequenceEqual(item.EffectIds)
                || InventoryItemFactory.CreateBase(expected) != InventoryItemFactory.CreateBase(item))
                Reject(ItemUseError.MalformedDefinition);
            creation[reward.ItemId] = item;
        }
        return creation;
    }

    private static long ApplyContainerAwards(long character, InventoryItem source, uint quantity,
        uint template, ItemRewardContainerDefinition definition, ItemContainerReward? selection,
        IReadOnlyDictionary<uint, ItemDefinition> templates, Func<long, long>? randomBelow,
        Func<int, int>? equipmentRandomBelow, Action<InventoryItem> apply)
    {
        long total = 0;
        // Generate one prototype, then immediately check/apply bag capacity.
        // A huge award on a full bag stops before generating the rest. Memory
        // owns only a local proposal and staged IDs; SQL owns one transaction.
        for (var opened = 0u; opened < quantity; opened++)
        {
            var drawn = selection is not null ? new[] { selection }
                : definition.Draw!(randomBelow ?? (range => Random.Shared.NextInt64(range)));
            foreach (var reward in drawn)
            {
                if (!definition.Rewards.Contains(reward)) Reject(ItemUseError.MalformedDefinition);
                try { total = checked(total + reward.Quantity); }
                catch (OverflowException) { throw new ItemUseOperationException(ItemUseError.InvalidQuantity); }
                if (reward.Equipment is null)
                    apply(InventoryItemFactory.CreateBase(templates[reward.ItemId], character) with
                        { Quantity = reward.Quantity, BindFlags = (byte)(source.BindFlags & 4) });
                else
                {
                    for (var generated = 0; generated < reward.Quantity; generated++)
                    {
                        InventoryItem prototype;
                        try
                        {
                            prototype = InventoryItemFactory.CreateEquipment(templates[reward.ItemId], reward.Equipment,
                                character, equipmentRandomBelow) with { BindFlags = (byte)(source.BindFlags & 4) };
                        }
                        catch (InvalidDataException error)
                        { throw new ItemUseOperationException(ItemUseError.MalformedDefinition, $"box={template},reward={reward.ItemId}:{error.Message}"); }
                        apply(prototype);
                    }
                }
            }
        }
        // The accepted inventory contains every roll (including equipment
        // quality). Background batch retries only save these fixed instances.
        return total;
    }
}
