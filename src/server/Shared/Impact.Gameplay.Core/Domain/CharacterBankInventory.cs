namespace Impact.Server.Domain;

public static class CharacterBankInventory
{
    // Explicit local service policy, not a recovered official capacity or a purchased expansion.
    public const ushort InitialCapacity = 40;
    public const ushort AttachmentGroup = 4;
    public const ushort AttachmentCapacity = 6;

    public static InventorySnapshot Ensure(InventorySnapshot current)
    {
        var occupied = current.Containers.Select(c => c.Id).ToHashSet();
        var containers = current.Containers.ToList();
        void Add(ushort capacity, InventoryContainerKind kind, ushort group)
        {
            var id = Enumerable.Range(0, ushort.MaxValue + 1).Select(i => (ushort)i).First(i => !occupied.Contains(i));
            occupied.Add(id); containers.Add(new(id, capacity, kind, group));
        }
        if (!containers.Any(c => c.Kind == InventoryContainerKind.Bank)) Add(InitialCapacity, InventoryContainerKind.Bank, 0);
        if (!containers.Any(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == AttachmentGroup))
            Add(AttachmentCapacity, InventoryContainerKind.BagExpansion, AttachmentGroup);
        return containers.Count == current.Containers.Count ? current : current with { Containers = containers.ToArray() };
    }

    public static void Validate(InventorySnapshot snapshot, Func<uint, ItemDefinition?>? resolve = null)
    {
        var banks = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bank).ToArray();
        var attachment = snapshot.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == AttachmentGroup);
        if (attachment is not null && (attachment.Capacity != AttachmentCapacity || banks.All(c => c.GroupId != 0)))
            throw new InvalidDataException("Personal bank attachment domain differs.");
        if (banks.Any(c => c.GroupId >= AttachmentCapacity || c.Capacity is 0 or > 4096))
            throw new InvalidDataException("Invalid personal bank group/capacity.");
        var installed = snapshot.Items.Where(i => attachment is not null && i.ContainerId == attachment.Id).ToArray();
        if (installed.Length != banks.Count(c => c.GroupId != 0))
            throw new InvalidDataException("Personal bank bags and owned child groups differ.");
        foreach (var item in installed)
        {
            var child = banks.SingleOrDefault(c => c.GroupId == item.Slot);
            if (item.Slot is 0 or >= AttachmentCapacity || item.Quantity != 1 || item.ExpiresUtcSeconds != 0 || child is null
                || resolve is not null && child.Capacity != BagExpansionInventory.Capacity(item, resolve))
                throw new InvalidDataException("Personal bank bag lost its actual child capacity.");
        }
    }

    public static void ValidateTransition(InventorySnapshot before, InventorySnapshot after)
    {
        Validate(before); Validate(after);
        var old = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bank && c.GroupId == 0);
        var next = after.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bank && c.GroupId == 0);
        if (old != next && (old is not null || next is not { Capacity: InitialCapacity }))
            throw new InvalidDataException("Character bank topology changed outside its initial declaration.");
        var previous = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == AttachmentGroup);
        var following = after.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == AttachmentGroup);
        if (previous != following && (previous is not null || following is not { Capacity: AttachmentCapacity }))
            throw new InvalidDataException("Personal bank attachment declaration changed.");
    }

    internal static InventorySnapshot WithoutBank(InventorySnapshot snapshot)
    {
        var ids = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bank
            || c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == AttachmentGroup).Select(c => c.Id).ToHashSet();
        return new(snapshot.Containers.Where(c => !ids.Contains(c.Id)).ToArray(),
            snapshot.Items.Where(i => !ids.Contains(i.ContainerId)).ToArray());
    }
}
