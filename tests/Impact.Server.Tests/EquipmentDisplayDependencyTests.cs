using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class EquipmentDisplayDependencyTests
{
    // .58 model composition at 0x1403CAC7B dereferences equipment group7 whenever
    // group1 exists. The native S4480 reader creates all 32 slots even for bitmap0.
    internal static Task Run()
    {
        InitialPlayerAbility[] abilities = [new(51501, 1),
            new(51502, 1),
            new(62005, 1),
            new(62006, 1),
            new(62009, 1),
            new(62029, 0xA5)];
        var emptyCostume = new InventorySnapshot(
            [new(7, 8, GroupId: 7),
                new(10, 32, InventoryContainerKind.Equipment),
                new(22, 32, InventoryContainerKind.Equipment, 1)], []);
        var empty = EncodeUnchanged(emptyCostume, abilities);
        Require(empty.Groups.Count == 4 && empty.Groups.Keys.Order().SequenceEqual(new byte[] { 0, 1, 2, 7 }),
            "An empty costume group lacks the native model dependency, or a bag was encoded as equipment");
        Require(empty.Groups[7].Length == 32 && empty.Groups[7].All(item => item is null),
            "Native model dependency must contain 32 empty display slots");
        Require(empty.Groups[2].Length == 32 && empty.Groups[2].All(item => item is null),
            "Tooltip inspection must never use the native11-slot group2 fallback");

        // A costume-only snapshot also requires group7; its internal ID must not be
        // fabricated from a wire group number or conflict with an existing bag ID.
        var costumeOnly = new InventorySnapshot([new(7, 30), new(19, 32, InventoryContainerKind.Equipment, 1)], []);
        var only = EncodeUnchanged(costumeOnly, []);
        Require(only.Groups.Count == 3 && only.Groups.ContainsKey(1) && only.Groups.ContainsKey(2) && only.Groups.ContainsKey(7),
            "Costume-only initialization lacks its native display dependency");

        var ordinaryItem = Item(10, 31, 4001, 0x18, 11);
        var costumeItem = Item(22, 2, 4101, 0x10, 12);
        var worn = emptyCostume with { Items = [ordinaryItem, costumeItem] };
        var equipped = EncodeUnchanged(worn, abilities);
        Require(equipped.Groups.Count == 4 && equipped.Groups[0][31] == Expected(ordinaryItem)
            && equipped.Groups[1][2] == Expected(costumeItem),
            "Adding the display dependency changed ordinary or costume DataItem records");
        Require(equipped.Groups[7].All(item => item is null), "Synthetic display dependency contains a fabricated item");

        // Existing native display records must survive, with no duplicate group7.
        // Internal IDs and wire groups intentionally differ, and input order is unsorted.
        var displayItem = Item(55, 13, 4201, 0x08, 13);
        var realDisplay = new InventorySnapshot(
            [new(55, 32, InventoryContainerKind.Equipment, 7), .. worn.Containers],
            [displayItem, .. worn.Items]);
        var existing = EncodeUnchanged(realDisplay, abilities);
        Require(existing.Groups.Count == 4 && existing.Groups[7][13] == Expected(displayItem)
            && existing.Groups[7].Count(item => item is not null) == 1,
            "An existing group7 was duplicated, cleared or overwritten by the empty dependency");
        Require(existing.Groups[0][31] == Expected(ordinaryItem) && existing.Groups[1][2] == Expected(costumeItem),
            "Preserving a real display group changed other equipment records");

        // A bag with group1 is unrelated to native equipment group1. Legacy ordinary
        // equipment requires the tooltip group2 but must not acquire group7.
        var legacy = new InventorySnapshot([new(33, 30, GroupId: 1), new(10, 32, InventoryContainerKind.Equipment)], []);
        var legacyPacket = InventoryPackets.EquipmentState(legacy, Define);
        Require(legacyPacket.SequenceEqual(Convert.FromHexString("80110200000000000200000000000006000000000000000000000000000000")),
            "Display dependency changed the legacy ordinary-only packet");
        var unchanged = EncodeUnchanged(legacy, []);
        Require(unchanged.Groups.Count == 2 && unchanged.Groups.ContainsKey(0) && unchanged.Groups.ContainsKey(2)
            && !unchanged.Groups.ContainsKey(7),
            "A bag group1 incorrectly activated the equipment model dependency");
        var noEquipment = EncodeUnchanged(new([], []), abilities);
        Require(noEquipment.Groups.Count == 1 && noEquipment.Groups[2].Length == 32,
            "An inventory without equipment retained the unsafe group2 fallback");
        var inspectionItem = Item(66, 20, 4301, 0x08, 14);
        var realInspection = new InventorySnapshot(
            [new(66, 21, InventoryContainerKind.Equipment, 2), .. worn.Containers],
            [inspectionItem, .. worn.Items]);
        var preserved = EncodeUnchanged(realInspection, abilities);
        Require(preserved.Groups.Count == 4 && preserved.Groups[2][20] == Expected(inspectionItem)
            && preserved.Groups[2].Length == 32 && preserved.Groups[2].Count(item => item is not null) == 1,
            "A real group2 was duplicated or lost its highest tooltip-scanned record");
        return Task.CompletedTask;
    }

    private static Decoded EncodeUnchanged(InventorySnapshot snapshot, IReadOnlyList<InitialPlayerAbility> abilities)
    {
        var containerReference = snapshot.Containers;
        var itemReference = snapshot.Items;
        var containers = snapshot.Containers.ToArray();
        var items = snapshot.Items.ToArray();
        var packet = InventoryPackets.EquipmentState(snapshot, Define, abilities);
        Require(ReferenceEquals(containerReference, snapshot.Containers) && ReferenceEquals(itemReference, snapshot.Items)
            && snapshot.Containers.SequenceEqual(containers) && snapshot.Items.SequenceEqual(items),
            "Wire dependency mutated the authoritative business snapshot");
        var decoded = Decode(packet);
        Require(decoded.Abilities.SequenceEqual(abilities), "Equipment dependency shifted or rewrote the ability vector");
        return decoded;
    }

    private static Decoded Decode(byte[] packet)
    {
        var reader = new Wire(packet);
        Require(reader.U16() == 4480, "Equipment initialization message ID differs");
        var groups = new Dictionary<byte, ParsedItem?[]>();
        var count = reader.Byte();
        for (var index = 0; index < count; index++)
        {
            var group = reader.Byte();
            var bitmap = reader.U32();
            var slots = new ParsedItem?[32];
            Require(groups.TryAdd(group, slots), "Equipment initialization declared a duplicate native group");
            for (var slot = 0; slot < 32; slot++)
            {
                if ((bitmap & (1u << slot)) == 0) continue;
                var template = reader.U32();
                var quantity = reader.U16();
                var field58 = reader.U16();
                Require(reader.U16() == 0, "Local DataItem unexpectedly contains a string");
                var flags = reader.Byte();
                Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 })
                    && reader.U32() == uint.MaxValue && reader.U16() == 1,
                    "DataItem optional mask or local defaults shifted");
                slots[slot] = new(template, quantity, field58, flags);
            }
        }
        var abilityCount = reader.U16();
        var abilities = new InitialPlayerAbility[abilityCount];
        for (var index = 0; index < abilityCount; index++)
            abilities[index] = new(reader.U16(), reader.Byte());
        Require(reader.U16() == 6, "Equipment fixed-field count shifted");
        for (var index = 0; index < 6; index++)
            Require(reader.U16() == 0, "Equipment fixed-field value changed");
        Require(reader.Byte() == 0 && reader.Byte() == 0, "Equipment additional-group counts changed");
        reader.End();
        return new(groups, abilities);
    }

    private static InventoryItem Item(ushort container, ushort slot, uint template, byte flags, ushort field58) =>
        new(template, 99, container, slot, template, 1, 50, flags, field58);

    private static ParsedItem Expected(InventoryItem item) =>
        new(item.TemplateId, checked((ushort)item.Quantity), item.Field58, item.BindFlags);

    private static ItemDefinition? Define(uint id) => id is 4001 or 4101 or 4201 or 4301
        ? new(id, 1, 50, null, null, "Synthetic model dependency item") : null;

    private sealed record ParsedItem(uint Template, ushort Quantity, ushort Field58, byte BindFlags);
    private sealed record Decoded(IReadOnlyDictionary<byte, ParsedItem?[]> Groups, IReadOnlyList<InitialPlayerAbility> Abilities);

    private sealed class Wire(byte[] bytes)
    {
        private int offset;
        internal byte Byte() => bytes[offset++];
        internal ushort U16() { var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2)); offset += 2; return value; }
        internal uint U32() { var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4)); offset += 4; return value; }
        internal byte[] Raw(int length) { var value = bytes.AsSpan(offset, length).ToArray(); offset += length; return value; }
        internal void End() => Require(offset == bytes.Length, "Equipment packet has unexpected trailing bytes");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
