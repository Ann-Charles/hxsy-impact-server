namespace Impact.Server.Domain;

public sealed record InventoryOrganizationMerge(InventorySlot Source, InventorySlot Target);
public sealed record InventoryOrganizationMove(InventorySlot Source, InventorySlot Target);
public sealed record InventoryOrganizationPlan(InventorySnapshot Merged, InventorySnapshot After,
    IReadOnlyList<InventoryOrganizationMove> Moves);

// Current C498 supplies merge candidates. Stable compaction is a local policy;
// it does not guess an official item-category comparator or move equipment.
public static class InventoryOrganizationPlanner
{
    public static InventoryOrganizationPlan Plan(InventorySnapshot before,
        IReadOnlyList<InventoryOrganizationMerge> merges, Func<uint, ItemDefinition?> resolve)
    {
        var bags = BagExpansionInventory.Bags(before, resolve);
        if (!bags.Any(c => c.GroupId == 0)) throw new InventoryOperationException(InventoryError.UnknownContainer);
        var byId = bags.ToDictionary(c => c.Id);
        var capacity = bags.Sum(c => (long)c.Capacity);
        // Current C498 has a u16 merge count, with actual slot/group addresses.
        if (merges.Count > ushort.MaxValue || merges.Count > capacity * capacity)
            throw new InventoryOperationException(InventoryError.InvalidQuantity);
        var items = before.Items.ToDictionary(i => new InventorySlot(i.ContainerId, i.Slot));
        foreach (var merge in merges)
            foreach (var slot in new[] { merge.Source, merge.Target })
                if (!byId.TryGetValue(slot.ContainerId, out var container) || slot.Slot >= container.Capacity)
                    throw new InventoryOperationException(InventoryError.InvalidSlot);
        foreach (var merge in merges)
        {
            if (merge.Source == merge.Target) throw new InventoryOperationException(InventoryError.InvalidSlot);
            if (!items.TryGetValue(merge.Source, out var source)) continue;
            var definition = resolve(source.TemplateId)
                ?? throw new InvalidDataException($"Organization item definition missing: client_id={source.TemplateId}.");
            if (!items.TryGetValue(merge.Target, out var target) || definition.MaxStack <= 1
                || !InventoryDeliveryPlanner.Compatible(source, target, resolve)) continue;
            var amount = Math.Min(source.Quantity, Math.Max(0, Math.Min(ushort.MaxValue, definition.MaxStack) - target.Quantity));
            if (amount == 0) continue;
            items[merge.Target] = target with { Quantity = target.Quantity + amount };
            if (amount == source.Quantity) items.Remove(merge.Source);
            else items[merge.Source] = source with { Quantity = source.Quantity - amount };
        }
        InventorySnapshot Snapshot() => new(before.Containers,
            items.Values.OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray());
        var merged = Snapshot();
        var moves = new List<InventoryOrganizationMove>();
        // Compact each bag independently. Native S59616 orders destinations by
        // slot then group; interleaving independent groups cannot overwrite a
        // source awaiting a cross-group compaction move. Explicit merges above
        // can cross groups and are installed before this movement ACK.
        foreach (var bag in bags)
        {
            var remaining = items.Values.Where(i => i.ContainerId == bag.Id).OrderBy(i => i.Slot).ToArray();
            for (var index = 0; index < remaining.Length; index++)
            {
                var item = remaining[index];
                var destination = new InventorySlot(bag.Id, checked((ushort)index));
                var source = new InventorySlot(bag.Id, item.Slot);
                if (source == destination) continue;
                if (items.ContainsKey(destination)) throw new InvalidDataException("Organization destination remains occupied.");
                items.Remove(source);
                items[destination] = item with { Slot = destination.Slot };
                moves.Add(new(source, destination));
            }
        }
        return new(merged, Snapshot(), moves);
    }
}
