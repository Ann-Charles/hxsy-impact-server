using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class InventoryProtocolTests
{
    internal static Task Run()
    {
        ItemDefinition? Define(uint id) => id switch
        {
            10067 => new(id, 999, 0, 2, null, "Protocol count test"),
            110201 => new(id, 1, 50, null, null, "Protocol durability test") { WireUsesDurability = true },
            _ => null
        };
        InventoryItem Item(ushort container, ushort slot, long instance = 1) =>
            new(instance, 7, container, slot, 10067, 9, 50, 0x18, 11);

        // Independent reader positions from 0x14116A0C0: the bag bitmap is MSB first.
        var bag = new InventorySnapshot([new(10, 33, GroupId: 9)],
            new ushort[] { 0, 7, 8, 31, 32 }.Select((slot, i) => Item(10, slot, i + 1)).ToArray());
        var final = new Wire(InventoryPackets.FinalState(bag, Define));
        Require(final.U16() == 8383 && final.Byte() == 1, "Bag message/count differs");
        Require(final.U16() == 33 && final.U16() == 9 && final.U16() == 5, "Bag capacity/group/bitmap count differs");
        Require(final.Raw(5).SequenceEqual(new byte[] { 0x81, 0x80, 0, 1, 0x80 }), "Bag bitmap bit order differs");
        foreach (var _ in bag.Items)
            ReadLocalItem(final, 10067, 9, 11, 0x18);
        Require(final.Byte() == 1 && final.Byte() == 0 && final.U16() == 21, "Bag auxiliary group/capacity differs");
        for (var index = 0; index < 21; index++) Require(final.U32() == 0, "Auxiliary item slot is not empty");
        Require(final.U16() == 0, "Bag final string differs");
        final.End();

        // Independent 0x141168AF0 fixed 32-slot LSB bitmap, including its high bit.
        var equipment = new InventorySnapshot([new(20, 32, InventoryContainerKind.Equipment)],
            new ushort[] { 2, 7, 8, 31 }.Select((slot, i) => Item(20, slot, i + 1)).ToArray());
        var equip = new Wire(InventoryPackets.EquipmentState(equipment, Define));
        Require(equip.U16() == 4480 && equip.Byte() == 2 && equip.Byte() == 0, "Equipment message/group differs");
        Require(equip.U32() == 0x80000184, "Equipment slot bitmap bit order differs");
        foreach (var _ in equipment.Items)
            ReadLocalItem(equip, 10067, 9, 11, 0x18);
        Require(equip.Byte() == 2 && equip.U32() == 0, "Tooltip inspection dependency differs");
        Require(equip.U16() == 0 && equip.U16() == 6, "Equipment trailing counts differ");
        for (var index = 0; index < 6; index++)
            Require(equip.U16() == 0, "Equipment fixed field differs");
        Require(equip.Byte() == 0 && equip.Byte() == 0, "Equipment additional groups differ");
        equip.End();

        // Independent fixture: official ground/air registrations, then six fixed u16 zeros.
        var noEquipment = new InventorySnapshot([], []);
        var jump = InventoryPackets.EquipmentState(noEquipment, Define, InitialPlayerAbilities.LocalBaseline);
        Require(jump.SequenceEqual(Convert.FromHexString("8011010200000000020035F20136F20106000000000000000000000000000000")),
            "Ground/air skill registration or fixed-array boundary differs");
        var jumpReader = new Wire(jump);
        Require(jumpReader.U16() == 4480 && jumpReader.Byte() == 1 && jumpReader.Byte() == 2
            && jumpReader.U32() == 0 && jumpReader.U16() == 2,
            "Initial ability count is not independent of equipment groups");
        Require(jumpReader.U16() == 62005 && jumpReader.Byte() == 1
            && jumpReader.U16() == 62006 && jumpReader.Byte() == 1 && jumpReader.U16() == 6,
            "Initial ability ID/value or fixed-field count differs");
        for (var index = 0; index < 6; index++)
            Require(jumpReader.U16() == 0, "Initial ability changed a fixed equipment field");
        Require(jumpReader.Byte() == 0 && jumpReader.Byte() == 0, "Initial ability changed additional groups");
        jumpReader.End();
        Require(InventoryPackets.EquipmentState(equipment, Define, []).SequenceEqual(
            InventoryPackets.EquipmentState(equipment, Define)), "Empty abilities changed the existing codec");
        Expect<InvalidDataException>(() => InventoryPackets.EquipmentState(noEquipment, Define, [new(0, 1)]));
        Expect<InvalidDataException>(() => InventoryPackets.EquipmentState(noEquipment, Define,
            [new(62005, 1), new(62005, 2)]));
        Expect<InvalidDataException>(() => InventoryPackets.EquipmentState(noEquipment, Define,
            new InitialPlayerAbility[ushort.MaxValue + 1]));

        // RawValue is opaque, so the codec preserves byte values without assigning a level/flag meaning.
        var rawValue = new Wire(InventoryPackets.EquipmentState(noEquipment, Define, [new(0x1234, 0xA5)]));
        rawValue.Raw(8);
        Require(rawValue.U16() == 1 && rawValue.U16() == 0x1234 && rawValue.Byte() == 0xA5,
            "Initial ability raw byte was reinterpreted");
        rawValue.Raw(16);
        rawValue.End();
        var registeredItems = new Wire(InventoryPackets.EquipmentState(equipment, Define, InitialPlayerAbilities.LocalBaseline));
        Require(registeredItems.U16() == 4480 && registeredItems.Byte() == 2 && registeredItems.Byte() == 0
            && registeredItems.U32() == 0x80000184, "Skill registration changed the equipment bitmap");
        foreach (var _ in equipment.Items)
            ReadLocalItem(registeredItems, 10067, 9, 11, 0x18);
        Require(registeredItems.Byte() == 2 && registeredItems.U32() == 0, "Registered skill tooltip dependency differs");
        Require(registeredItems.U16() == 2 && registeredItems.U16() == 62005 && registeredItems.Byte() == 1
            && registeredItems.U16() == 62006 && registeredItems.Byte() == 1,
            "Skill registration changed equipment records or its trailing boundary");
        registeredItems.Raw(16);
        registeredItems.End();

        var empty = InventoryPackets.SlotUpdate(new(0, 9, 7), null, Define);
        Require(empty.Length == 12, "Empty item must be exactly four bytes after the address");
        var emptyReader = new Wire(empty);
        Require(emptyReader.U16() == 17962 && emptyReader.U16() == 0 && emptyReader.U16() == 9
            && emptyReader.U16() == 7 && emptyReader.U32() == 0, "Empty slot update layout differs");
        emptyReader.End();

        var count = new Wire(InventoryPackets.SlotUpdate(new(0, 9, 0), Item(10, 0), Define));
        count.Raw(8);
        ReadLocalItem(count, 10067, 9, 11, 0x18); // A nonzero durability cannot override stack quantity.
        count.End();
        var durableItem = Item(10, 0) with { TemplateId = 110201, Quantity = 1, Durability = 50, Field58 = 50 };
        var durability = new Wire(InventoryPackets.SlotUpdate(new(0, 9, 0), durableItem, Define));
        durability.Raw(8);
        ReadLocalItem(durability, 110201, 50, 50, 0x18);
        durability.End();
        Expect<InvalidDataException>(() => InventoryPackets.SlotUpdate(new(0, 9, 0), Item(10, 0) with { TemplateId = 1 }, Define));

        var moveBody = U16Body(0, 2, 9, 1, 7, 3);
        var move = InventoryRequests.ParseMove(moveBody);
        Require(move.Source == new InventoryAddress(0, 9, 2) && move.Target == new InventoryAddress(1, 3, 7),
            "Move request kind/slot/group order differs");
        var splitBody = U16Body(2, 9, 7, 3, 4, 0);
        var split = InventoryRequests.ParseSplit(splitBody);
        Require(split.Source == new InventoryAddress(0, 9, 2) && split.Target == new InventoryAddress(0, 3, 7)
            && split.Quantity == 4, "Split request order differs");
        var discardBody = U16Body(0, 2, 9, 4);
        Require(InventoryRequests.ParseDiscard(discardBody) == new InventoryDiscardRequest(new(0, 9, 2), 4),
            "Discard request order differs");
        // Quantity policy belongs to the authoritative operation handler; the codec preserves the wire value.
        Require(InventoryRequests.ParseSplit(U16Body(2, 9, 7, 3, 0, 0)).Quantity == 0, "Zero quantity was rewritten");
        Require(InventoryRequests.ParseDiscard(U16Body(0, 2, 9, 0)).Quantity == 0, "Discard zero sentinel was rewritten");
        foreach (var parse in new Action<byte[]>[] { b => InventoryRequests.ParseMove(b), b => InventoryRequests.ParseSplit(b) })
        {
            Expect<InvalidDataException>(() => parse(moveBody[..^1]));
            Expect<InvalidDataException>(() => parse([.. moveBody, 0]));
        }
        Expect<InvalidDataException>(() => InventoryRequests.ParseDiscard(discardBody[..^1]));
        Expect<InvalidDataException>(() => InventoryRequests.ParseDiscard([.. discardBody, 0]));

        foreach (var success in new[] { false, true })
        {
            var ack = new Wire(InventoryPackets.MoveReply(move, success));
            Require(ack.U16() == 45251, "Move result ID differs");
            Require(ack.Raw(12).SequenceEqual(moveBody), "Move result addresses differ from request order");
            Require(ack.Byte() == (success ? 1 : 0), "Move result is not a boolean tail");
            ack.End();
        }
        var before = new InventorySnapshot(bag.Containers, [Item(10, 2)]);
        var after = new InventorySnapshot(bag.Containers, [Item(10, 7)]);
        var updates = InventoryPackets.Updates(before, after, Define);
        Require(updates.Select(p => BinaryPrimitives.ReadUInt16LittleEndian(p)).SequenceEqual(new ushort[] { 8831, 17962, 17962, 52719 }),
            "Bag mutations must preserve removal identity, slots and dependent quantity notifications without activation");
        var cleared = new Wire(updates[1]);
        Require(cleared.U16() == 17962 && cleared.U16() == 0 && cleared.U16() == 9 && cleared.U16() == 2
            && cleared.U32() == 0, "Source slot was not cleared");
        cleared.End();
        var moved = new Wire(updates[2]);
        Require(moved.U16() == 17962 && moved.U16() == 0 && moved.U16() == 9 && moved.U16() == 7,
            "Target slot update address differs");
        ReadLocalItem(moved, 10067, 9, 11, 0x18);
        moved.End();
        var responseSequence = new[] { InventoryPackets.MoveReply(move, true) }.Concat(updates).ToArray();
        Require(responseSequence.Select(p => BinaryPrimitives.ReadUInt16LittleEndian(p)).SequenceEqual(new ushort[] { 45251, 8831, 17962, 17962, 52719 }),
            "Local move confirmation must precede authoritative updates");
        Require(InventoryPackets.Updates(before, before, Define).Count == 0, "Unchanged snapshot caused an update");
        return Task.CompletedTask;
    }

    private static void ReadLocalItem(Wire reader, uint template, ushort rawCount, ushort field58, byte flags)
    {
        Require(reader.U32() == template && reader.U16() == rawCount && reader.U16() == field58,
            "Item template/count/field58 differ");
        Require(reader.U16() == 0 && reader.Byte() == flags, "Item string or mandatory flags differ");
        Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 }), "Optional field mask differs");
        Require(reader.U32() == uint.MaxValue && reader.U16() == 1, "Optional local defaults differ");
    }

    private static byte[] U16Body(params ushort[] fields)
    {
        var bytes = new byte[fields.Length * 2];
        for (var index = 0; index < fields.Length; index++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(index * 2), fields[index]);
        return bytes;
    }

    private sealed class Wire(byte[] bytes)
    {
        private int offset;
        internal byte Byte() => bytes[offset++];
        internal ushort U16() { var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2)); offset += 2; return value; }
        internal uint U32() { var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4)); offset += 4; return value; }
        internal byte[] Raw(int length) { var value = bytes.AsSpan(offset, length).ToArray(); offset += length; return value; }
        internal void End() => Require(offset == bytes.Length, "Unexpected trailing protocol bytes");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
