namespace Impact.Server.Domain;

public static class CharacterBankInventory
{
    // Explicit local service policy, not a recovered official capacity or a purchased expansion.
    public const ushort InitialCapacity = 40;

    public static InventorySnapshot Ensure(InventorySnapshot current)
    {
        if (current.Containers.Any(c => c.Kind == InventoryContainerKind.Bank)) return current;
        var occupied = current.Containers.Select(c => c.Id).ToHashSet();
        var id = Enumerable.Range(0, ushort.MaxValue + 1).Select(i => (ushort)i).First(i => !occupied.Contains(i));
        return current with { Containers = current.Containers.Append(new(id, InitialCapacity, InventoryContainerKind.Bank)).ToArray() };
    }
}
