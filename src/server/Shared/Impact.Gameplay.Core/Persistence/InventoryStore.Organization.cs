using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record InventoryOrganizationReceipt(InventorySnapshot Before, InventoryOrganizationPlan Plan);

public sealed partial class InventoryStore
{
    public CharacterAssetMutation<InventoryOrganizationReceipt> PlanMemoryOrganization(
        CharacterAssetMutationContext context,
        Func<InventorySnapshot, IReadOnlyList<InventoryOrganizationMerge>> resolve)
    {
        var before = context.State.Inventory;
        var plan = InventoryOrganizationPlanner.Plan(before, resolve(before), GetDefinition);
        return new(plan.After, context.State.Profile, new(before, plan))
        { Changed = !before.Items.SequenceEqual(plan.After.Items) };
    }

    public InventoryOrganizationReceipt Organize(long accountId, long characterId,
        Func<InventorySnapshot, IReadOnlyList<InventoryOrganizationMerge>> resolve)
    {
        if (databasePath.Assets is { } assets)
            return assets.Mutate<InventoryOrganizationReceipt>(accountId, characterId,
                context => PlanMemoryOrganization(context, resolve));
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        var state = new CharacterAssetReadContext(connection, transaction, accountId, characterId);
        var before = state.Inventory;
        var plan = InventoryOrganizationPlanner.Plan(before, resolve(before), GetDefinition);
        var merged = plan.Merged.Items.ToDictionary(i => i.InstanceId);
        foreach (var item in before.Items)
        {
            var quantity = merged.GetValueOrDefault(item.InstanceId)?.Quantity ?? 0;
            if (quantity != item.Quantity) SetQuantity(connection, transaction, item, quantity);
        }
        // Stable compaction targets only holes, in ascending order. It needs no
        // temporary slots and preserves every surviving instance and its metadata.
        var bySlot = plan.Merged.Items.ToDictionary(i => new InventorySlot(i.ContainerId, i.Slot));
        foreach (var move in plan.Moves)
        {
            var item = bySlot[move.Source];
            Relocate(connection, transaction, item, move.Target);
            bySlot.Remove(move.Source);
            bySlot[move.Target] = item with { Slot = move.Target.Slot };
        }
        state.AfterInventoryWrite(plan.After);
        transaction.Commit();
        return new(before, plan);
    }
}
