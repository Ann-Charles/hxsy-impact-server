using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public static class QuestTransportCostPlanner
{
    public static InventorySnapshot Plan(InventorySnapshot before, long character, ushort level, SceneKnownEnchantState enchants,
        ClientQuestTransportPolicy policy, Func<uint, ItemDefinition?> items, long now)
    {
        if (policy.IsFree(level, enchants)) return before;
        var bags = BagExpansionInventory.Bags(before, items).Select(c => c.Id).ToHashSet();
        foreach (var template in policy.Stones)
        {
            var definition = items(template) ?? throw new InvalidDataException($"quest-transport-stone-definition/{template}");
            if (definition.ItemType != 57) throw new InvalidDataException("quest-transport-stone-type");
            if (!before.Items.Any(i => i.CharacterId == character && bags.Contains(i.ContainerId) && i.TemplateId == template && i.Quantity > 0)) continue;
            var consumed = InventoryConsumptionStore.PlanByTemplate(before.Items, character, template, 1, bags);
            var after = before;
            foreach (var use in consumed)
            {
                if (ItemLifetime.UseIssue(use.Before, definition, now) is { } issue) throw new InvalidDataException(issue);
                after = ItemUseStore.PlanItemConsumption(after, character, use.Before, use.Consumed);
            }
            return after;
        }
        throw new InvalidDataException("任务传送需要未满50级的新手传送优待 Buff，或背包中的一颗传送石。");
    }
}
