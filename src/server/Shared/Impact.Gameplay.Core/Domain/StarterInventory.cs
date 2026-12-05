namespace Impact.Server.Domain;

public sealed record StarterInventoryEntry(ushort ContainerId, ushort Slot, uint TemplateId,
    int Quantity, ushort Durability = 0, byte BindFlags = 0, ushort Field58 = 0);

public static class StarterInventory
{
    public const string ProfileKey = "Impact58ObservedClass4-v1";

    public static readonly IReadOnlyList<InventoryContainer> InitialContainers =
        Array.AsReadOnly(new InventoryContainer[]
        {
            new(0, 30),
            new(1, 32, InventoryContainerKind.Equipment),
            new(2, 32, InventoryContainerKind.Equipment, 1)
        });

    private static readonly IReadOnlyList<StarterInventoryEntry> ObservedClass4Equipment =
        Array.AsReadOnly(new[]
        {
            new StarterInventoryEntry(1, 2, 10067, 1, BindFlags: 0x18, Field58: 1),
            new StarterInventoryEntry(1, 7, 10068, 1, BindFlags: 0x18, Field58: 1),
            new StarterInventoryEntry(1, 8, 10069, 1, BindFlags: 0x18, Field58: 1)
        });

    // Default character-creation costumes from C_Parameter.ini (head/body slot 1 per body family):
    // BodyType 0 (女): 945 -> 110201, 951 -> 110206
    // BodyType 1 (男): 933 -> 110201, 939 -> 110202
    // BodyType 2 (萝莉): 994 -> 110201, 1000 -> 110210 (matches official .58 capture)
    // BodyType 3 (正太): 1111 -> 110201, 1117 -> 110214
    private static readonly IReadOnlyDictionary<uint, IReadOnlyList<StarterInventoryEntry>> CreationCostumesByBody =
        new Dictionary<uint, IReadOnlyList<StarterInventoryEntry>>
        {
            [0] = Array.AsReadOnly(new[]
            {
                new StarterInventoryEntry(2, 1, 110201, 1, BindFlags: 0x18),
                new StarterInventoryEntry(2, 2, 110206, 1, BindFlags: 0x18)
            }),
            [1] = Array.AsReadOnly(new[]
            {
                new StarterInventoryEntry(2, 1, 110201, 1, BindFlags: 0x18),
                new StarterInventoryEntry(2, 2, 110202, 1, BindFlags: 0x18)
            }),
            [2] = Array.AsReadOnly(new[]
            {
                new StarterInventoryEntry(2, 1, 110201, 1, BindFlags: 0x18),
                new StarterInventoryEntry(2, 2, 110210, 1, BindFlags: 0x18)
            }),
            [3] = Array.AsReadOnly(new[]
            {
                new StarterInventoryEntry(2, 1, 110201, 1, BindFlags: 0x18),
                new StarterInventoryEntry(2, 2, 110214, 1, BindFlags: 0x18)
            })
        };

    // Only this profession has an observed .58 level-1 armor fixture.
    // Bag container 0 starts empty with capacity 30; account gifts are excluded.
    public static IReadOnlyList<StarterInventoryEntry> ForClass(uint classMask) =>
        classMask == 4 ? ObservedClass4Equipment : Array.Empty<StarterInventoryEntry>();

    public static IReadOnlyList<StarterInventoryEntry> CreationCostumes(ReadOnlySpan<byte> appearance)
    {
        if (appearance.Length != 32) return Array.Empty<StarterInventoryEntry>();
        var bodyType = CharacterBodyType.Read(appearance);
        return CreationCostumesByBody.TryGetValue(bodyType, out var costumes)
            ? costumes
            : Array.Empty<StarterInventoryEntry>();
    }

    public static IReadOnlyList<StarterInventoryEntry> ForCharacter(uint classMask, ReadOnlySpan<byte> appearance,
        Func<uint, ItemDefinition?>? resolve = null, IReadOnlyList<StarterInventoryEntry>? classStarter = null)
    {
        var baseItems = classStarter ?? ForClass(classMask);
        var costumes = CreationCostumes(appearance);
        var combined = new List<StarterInventoryEntry>(baseItems.Count + costumes.Count);
        foreach (var item in baseItems)
            if (resolve is null || resolve(item.TemplateId) is not null)
                combined.Add(item);
        foreach (var item in costumes)
            if ((resolve is null || resolve(item.TemplateId) is not null)
                && !combined.Any(existing => existing.ContainerId == item.ContainerId && existing.Slot == item.Slot))
                combined.Add(item);
        return combined;
    }
}
