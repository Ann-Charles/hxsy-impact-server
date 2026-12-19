using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore
{
    // Native bank quick moves use slot/group 0xffff. Resolve a real address
    // against the frozen owner image, then use the ordinary move/merge planner.
    public InventoryMoveResult PlanAutomaticStorageMove(CharacterAssetMutationContext context, long character,
        InventorySlot source, InventoryContainerKind targetKind, ushort? targetGroup = null)
    {
        var before = context.State.Inventory;
        var from = ValidateSlot(before, source);
        if (!(from.Kind is InventoryContainerKind.Bank or InventoryContainerKind.AccountBank && targetKind == InventoryContainerKind.Bag
            || from.Kind == InventoryContainerKind.Bag && targetKind is InventoryContainerKind.Bank or InventoryContainerKind.AccountBank))
            throw new InventoryOperationException(InventoryError.InvalidSlot);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new InventoryOperationException(InventoryError.EmptySource);
        var groups = before.Containers.Where(c => c.Kind == targetKind && (targetGroup is null || c.GroupId == targetGroup))
            .OrderBy(c => c.GroupId).ThenBy(c => c.Id).ToArray();
        var ids = groups.Select(c => c.Id).ToHashSet();
        var occupied = before.Items.ToDictionary(i => new InventorySlot(i.ContainerId, i.Slot));
        var limit = Math.Min(ushort.MaxValue, Definition(item.TemplateId).MaxStack);
        var merge = before.Items.Where(i => ids.Contains(i.ContainerId) && Compatible(item, i) && i.Quantity < limit)
            .OrderBy(i => limit - i.Quantity < item.Quantity).ThenBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray();
        InventorySlot? target = merge.FirstOrDefault(i => limit - i.Quantity >= item.Quantity) is { } full
            ? new(full.ContainerId, full.Slot) : null;
        if (target is null)
            foreach (var group in groups)
            {
                for (ushort slot = 0; slot < group.Capacity; slot++)
                    if (!occupied.ContainsKey(new(group.Id, slot))) { target = new(group.Id, slot); break; }
                if (target is not null) break;
            }
        if (target is null && merge.FirstOrDefault() is { } partial) target = new(partial.ContainerId, partial.Slot);
        return PlanMove(context, character, source, target ?? throw new InventoryOperationException(InventoryError.StackFull));
    }
}
