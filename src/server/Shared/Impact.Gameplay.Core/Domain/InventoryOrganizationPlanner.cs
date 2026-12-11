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
        return PlanScope(before, bags, merges, resolve);
    }

    // Current .63 bank sort scopes one page plus its installed child bags.
    public static InventoryOrganizationPlan PlanBank(InventorySnapshot before, ushort kind, ushort group,
        Func<uint, ItemDefinition?> resolve)
    {
        if (kind is not (4 or 12) || kind == 4 && group != 0
            || kind == 12 && group is not (0 or 10 or 20 or 30 or 40 or 50))
            throw new InventoryOperationException(InventoryError.UnknownContainer);
        if (kind == 4) BagExpansionInventory.Validate(before, resolve);
        var bags = before.Containers.Where(c => (ushort)c.Kind == kind && c.GroupId >= group && c.GroupId <= group + 5)
            .OrderBy(c => c.GroupId).ToArray();
        if (!bags.Any(c => c.GroupId == group)) throw new InventoryOperationException(InventoryError.UnknownContainer);
        var ids = bags.Select(c => c.Id).ToHashSet();
        var items = before.Items.Where(i => ids.Contains(i.ContainerId)).OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray();
        // Shared compatibility below preserves every instance field. Attachment
        // cells and all other bank pages remain outside this operation.
        var merges = new List<InventoryOrganizationMerge>();
        foreach (var source in items.Reverse())
            foreach (var target in items.TakeWhile(i => i.InstanceId != source.InstanceId))
                if (source.TemplateId == target.TemplateId)
                    merges.Add(new(new(source.ContainerId, source.Slot), new(target.ContainerId, target.Slot)));
        return PlanScope(before, bags, merges, resolve, acrossGroups: true);
    }

    private static InventoryOrganizationPlan PlanScope(InventorySnapshot before, IReadOnlyList<InventoryContainer> bags,
        IReadOnlyList<InventoryOrganizationMerge> merges, Func<uint, ItemDefinition?> resolve, bool acrossGroups = false)
    {
        var byId = bags.ToDictionary(c => c.Id);
        var capacity = bags.Sum(c => (long)c.Capacity);
        // Current C498 has a u16 merge count, with actual slot/group addresses.
        if (merges.Count > capacity * capacity)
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
        var domains = acrossGroups ? new[] { bags } : bags.Select(bag => (IReadOnlyList<InventoryContainer>)new[] { bag });
        foreach (var domain in domains)
        {
            var order = domain.Select((c, index) => (c.Id, index)).ToDictionary(p => p.Id, p => p.index);
            var destinations = domain.SelectMany(c => Enumerable.Range(0, c.Capacity)
                .Select(slot => new InventorySlot(c.Id, checked((ushort)slot)))).ToArray();
            var remaining = items.Values.Where(i => order.ContainsKey(i.ContainerId))
                .OrderBy(i => order[i.ContainerId]).ThenBy(i => i.Slot).ToArray();
            for (var index = 0; index < remaining.Length; index++)
            {
                var item = remaining[index];
                var destination = destinations[index];
                var source = new InventorySlot(item.ContainerId, item.Slot);
                if (source == destination) continue;
                if (items.ContainsKey(destination)) throw new InvalidDataException("Organization destination remains occupied.");
                items.Remove(source);
                items[destination] = item with { ContainerId = destination.ContainerId, Slot = destination.Slot };
                moves.Add(new(source, destination));
            }
        }
        return new(merged, Snapshot(), moves);
    }
}
