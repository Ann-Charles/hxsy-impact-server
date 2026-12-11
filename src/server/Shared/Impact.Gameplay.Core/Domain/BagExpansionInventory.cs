namespace Impact.Server.Domain;

// Ordinary character bags only. Native kind5/group4 (bank) has a separate owner.
// Installed bag instance at kind5/group0/slotN owns kind0/groupN. The relationship
// is retained in the same frozen inventory, not an independently saved cache.
public static class BagExpansionInventory
{
    public const ushort ContainerId = 5;
    public static InventoryContainer Container(ushort slots)
    {
        if (slots is < 1 or >= (ushort)short.MaxValue) throw new InvalidDataException("Invalid expansion slot count.");
        return new(ContainerId, checked((ushort)(slots + 1)), InventoryContainerKind.BagExpansion);
    }

    public static ushort Capacity(InventoryItem item, Func<uint, ItemDefinition?> resolve)
    {
        var definition = resolve(item.TemplateId);
        if (item.Quantity != 1 || item.ExpiresUtcSeconds != 0
            || definition is not { ItemType: 56, BagExpansionCapacity: > 0 })
            throw new InventoryOperationException(InventoryError.InvalidSlot,
                $"Expansion template={item.TemplateId}: requires one qualified permanent type56 bag.");
        return definition.BagExpansionCapacity;
    }

    public static IReadOnlyList<InventoryContainer> Bags(InventorySnapshot snapshot, Func<uint, ItemDefinition?> resolve)
    {
        Validate(snapshot, resolve);
        return snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag)
            .OrderBy(c => c.GroupId).ThenBy(c => c.Id).ToArray();
    }

    // Archive validates fixed topology/ownership, without recalculating a template.
    public static void Validate(InventorySnapshot snapshot, Func<uint, ItemDefinition?>? resolve = null)
    {
        if (snapshot.Containers.Select(c => c.Id).Distinct().Count() != snapshot.Containers.Count
            || snapshot.Containers.Select(c => (c.Kind, c.GroupId)).Distinct().Count() != snapshot.Containers.Count
            || snapshot.Containers.Any(c => !Enum.IsDefined(c.Kind) || c.Capacity == 0))
            throw new InvalidDataException("Inventory container identity, group or capacity differs.");
        var attachments = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == 0).ToArray();
        if (snapshot.Containers.Any(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId is not (0 or 4)))
            throw new InvalidDataException("Unsupported bag attachment group.");
        if (attachments.Length > 1) throw new InvalidDataException("Only ordinary character expansion slots are enabled.");
        var attachment = attachments.SingleOrDefault();
        if (attachment is not null && (attachment.Id != ContainerId || attachment.GroupId != 0
            || attachment.Capacity is < 2 or > (ushort)short.MaxValue))
            throw new InvalidDataException("Invalid ordinary expansion container.");
        var installed = snapshot.Items.Where(i => attachment is not null && i.ContainerId == attachment.Id).ToArray();
        var children = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag && c.GroupId != 0).ToArray();
        if (installed.Select(i => i.Slot).Distinct().Count() != installed.Length
            || children.Select(c => c.GroupId).Distinct().Count() != children.Length || installed.Length != children.Length)
            throw new InvalidDataException("Expansion instances and child bags differ.");
        foreach (var item in installed)
        {
            var child = children.SingleOrDefault(c => c.GroupId == item.Slot);
            if (item.Slot == 0 || item.Slot >= attachment!.Capacity || item.Quantity != 1
                || item.ExpiresUtcSeconds != 0 || child is null || child.Capacity is < 1 or > (ushort)short.MaxValue
                || resolve is not null && child.Capacity != Capacity(item, resolve))
                throw new InvalidDataException($"Expansion instance={item.InstanceId}: invalid binding/capacity.");
        }
        CharacterBankInventory.Validate(snapshot, resolve);
    }

    public static void ValidateTransition(InventorySnapshot before, InventorySnapshot after)
    {
        Validate(before); Validate(after);
        // Ordinary equipment, gems, the base bag and the declared attachment
        // domain cannot be changed by an expansion inventory proposal.
        bool Fixed(InventoryContainer c) => c.Kind != InventoryContainerKind.Bag || c.GroupId == 0;
        if (!before.Containers.Where(Fixed).OrderBy(c => c.Id)
            .SequenceEqual(after.Containers.Where(Fixed).OrderBy(c => c.Id)))
            throw new InvalidDataException("Expansion changed an unrelated container definition.");
    }

    public static InventoryMoveResult Move(InventorySnapshot before, long character, InventorySlot source,
        InventorySlot target, bool automaticUnequip, int quantity, Func<uint, ItemDefinition?> resolve,
        InventoryContainerKind childKind = InventoryContainerKind.Bag,
        InventoryContainerKind attachmentKind = InventoryContainerKind.BagExpansion, ushort attachmentGroup = 0)
    {
        Validate(before, resolve);
        var containers = before.Containers.ToList();
        var items = before.Items.ToList();
        var attachment = containers.Single(c => c.Kind == attachmentKind && c.GroupId == attachmentGroup);
        var from = containers.SingleOrDefault(c => c.Id == source.ContainerId)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        if (from.Kind == attachmentKind && from.Id != attachment.Id)
            throw new InventoryOperationException(InventoryError.InvalidSlot);
        var item = items.SingleOrDefault(i => i.ContainerId == from.Id && i.Slot == source.Slot)
            ?? throw new InventoryOperationException(InventoryError.EmptySource);
        if (quantity != 0 || item.Quantity != 1 || item.CharacterId != character)
            throw new InventoryOperationException(InventoryError.InvalidQuantity);
        if (from.Kind == attachmentKind)
        {
            _ = Capacity(item, resolve);
            if (source.Slot == 0 || source.Slot >= attachment.Capacity)
                throw new InventoryOperationException(InventoryError.InvalidSlot);
        }
        var oldChild = from.Kind == attachmentKind
            ? containers.Single(c => c.Kind == childKind && c.GroupId == source.Slot) : null;
        if (automaticUnequip)
        {
            if (oldChild is null || items.Any(i => i.ContainerId == oldChild.Id))
                throw new InventoryOperationException(InventoryError.BagNotEmpty);
            var occupied = items.Select(i => new InventorySlot(i.ContainerId, i.Slot)).ToHashSet();
            target = Bags(before, resolve).Where(c => c.Id != oldChild.Id)
                .SelectMany(c => Enumerable.Range(0, c.Capacity).Select(s => new InventorySlot(c.Id, (ushort)s)))
                .Where(s => !occupied.Contains(s)).Select(s => (InventorySlot?)s).FirstOrDefault()
                ?? throw new InventoryOperationException(InventoryError.StackFull);
        }
        var to = containers.SingleOrDefault(c => c.Id == target.ContainerId)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        if (source.Slot >= from.Capacity || target.Slot >= to.Capacity
            || from.Kind == attachmentKind && from.Id != attachment.Id
            || to.Kind == attachmentKind && to.Id != attachment.Id
            || from.Kind != InventoryContainerKind.Bag && from.Kind != childKind && from.Kind != attachmentKind
            || to.Kind != InventoryContainerKind.Bag && to.Kind != childKind && to.Kind != attachmentKind
            || from.Kind != attachmentKind && to.Kind != attachmentKind
            || to.Kind == attachmentKind && target.Slot == 0)
            throw new InventoryOperationException(InventoryError.InvalidSlot);
        if (source == target) return new(before, source, target);
        var other = items.SingleOrDefault(i => i.ContainerId == to.Id && i.Slot == target.Slot);
        if (other is not null && (other.CharacterId != character || other.Quantity != 1))
            throw new InventoryOperationException(InventoryError.InvalidQuantity);
        var targetChild = to.Kind == attachmentKind
            ? containers.SingleOrDefault(c => c.Kind == childKind && c.GroupId == target.Slot) : null;
        if (from.Kind == attachmentKind && to.Kind == attachmentKind)
        {
            // Contents travel with their bag instance; internal IDs remain stable.
            var movingChild = oldChild ?? throw new InvalidDataException("Installed bag lost its child.");
            containers[containers.IndexOf(movingChild)] = movingChild with { GroupId = target.Slot };
            if (targetChild is not null)
                containers[containers.IndexOf(targetChild)] = targetChild with { GroupId = source.Slot };
        }
        else
        {
            var installing = to.Kind == attachmentKind;
            var slot = installing ? target.Slot : source.Slot;
            var child = installing ? targetChild : oldChild;
            var loose = installing ? from : to;
            if (loose.Kind == childKind && loose.GroupId == slot)
                throw new InventoryOperationException(InventoryError.BagSelfReference);
            var replacement = installing ? item : other;
            if (replacement is null)
            {
                if (child is null || items.Any(i => i.ContainerId == child.Id))
                    throw new InventoryOperationException(InventoryError.BagNotEmpty);
                containers.Remove(child);
            }
            else
            {
                var capacity = Capacity(replacement, resolve);
                if (child is not null)
                {
                    if (items.Any(i => i.ContainerId == child.Id && i.Slot >= capacity))
                        throw new InventoryOperationException(InventoryError.BagShrinkOccupied);
                    containers[containers.IndexOf(child)] = child with { Capacity = capacity };
                }
                else
                {
                    var used = containers.Select(c => c.Id).ToHashSet();
                    var id = Enumerable.Range(0, ushort.MaxValue).Select(i => (ushort)i).First(i => !used.Contains(i));
                    containers.Add(new(id, capacity, childKind, slot));
                }
            }
        }
        items[items.IndexOf(item)] = item with { ContainerId = target.ContainerId, Slot = target.Slot };
        if (other is not null) items[items.IndexOf(other)] = other with { ContainerId = source.ContainerId, Slot = source.Slot };
        // Current 1404AD9C0 applies template flag0x200 -> instance flag0x10
        // at attachment movement. Retain that result so later slot publication
        // and compact re-entry do not undo the client's native binding.
        for (var index = 0; index < items.Count; index++)
            if (items[index].ContainerId == attachment.Id
                && (items[index].InstanceId == item.InstanceId || other is not null && items[index].InstanceId == other.InstanceId)
                && (resolve(items[index].TemplateId)!.StaticFlags & 0x200) != 0)
                items[index] = items[index] with { BindFlags = (byte)(items[index].BindFlags | 0x10) };
        var after = new InventorySnapshot(containers.OrderBy(c => c.Id).ToArray(),
            items.OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray());
        Validate(after, resolve);
        if (attachmentKind == InventoryContainerKind.BagExpansion && attachmentGroup == 0) ValidateTransition(before, after);
        if (attachmentKind == InventoryContainerKind.BagExpansion && attachmentGroup == 4)
            CharacterBankInventory.ValidateTransition(before, after);
        return new(after, source, target);
    }
}
