using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class CostumeInventoryTests
{
    // Synthetic slots exercise group isolation and transactions without asserting
    // native type-to-slot mappings. ClientItemDefinitionTests cover those separately.
    private static readonly InventoryContainer CostumeContainer = new(2, 32, InventoryContainerKind.Equipment, 1);

    internal static async Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "costume-inventory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "inventory.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("costume-inventory-owner");
        var stranger = characters.GetOrCreateLocalAccount("costume-inventory-stranger");
        var character = characters.Create(account, 0, "时装事务测试", 4, new byte[32]);
        var inventory = new InventoryStore(path, Define);
        InventoryContainer[] legacyContainers = [new(0, 4), new(1, 32, InventoryContainerKind.Equipment)];
        InitialInventoryItem[] initialItems = [new(0, 0, 4101, 1, 0x18, 11),
            new(0, 1, 4102, 1, 0x10, 12),
            new(0, 2, 4201, 1, 0x08, 13),
            new(0, 3, 4001, 1, 0x04, 14),
            new(1, 0, 4002, 1, 0x02, 15)];
        var initial = inventory.EnsureInitial(account, character.Id, "legacy-costume-fixture", legacyContainers, initialItems);
        var originalMark = InitializationMark(path, character.Id);
        var added = inventory.EnsureContainer(account, character.Id, CostumeContainer);
        Require(added.Containers.Count == 3 && added.Containers.Contains(CostumeContainer), "Existing character did not acquire costume group");
        Require(added.Items.SequenceEqual(initial.Items) && InitializationMark(path, character.Id) == originalMark,
            "Adding costume group changed items or the one-time starter mark");
        var repeated = inventory.EnsureContainer(account, character.Id, CostumeContainer);
        EqualSnapshot(added, repeated, "Repeated container registration changed inventory");

        // SQLite serialization must leave exactly one declaration even when callers race.
        var raced = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            new InventoryStore(path, Define).EnsureContainer(account, character.Id, CostumeContainer))));
        foreach (var result in raced) EqualSnapshot(added, result, "Concurrent declaration changed inventory");
        var concurrentCharacter = characters.Create(account, 2, "时装追加并发", 4, new byte[32]);
        var concurrentInitial = inventory.EnsureInitial(account, concurrentCharacter.Id, "concurrent-legacy-fixture",
            legacyContainers, initialItems);
        var newGroupRace = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            new InventoryStore(path, Define).EnsureContainer(account, concurrentCharacter.Id, CostumeContainer))));
        foreach (var result in newGroupRace)
            Require(result.Containers.Count == 3 && result.Containers.Contains(CostumeContainer) &&
                result.Items.SequenceEqual(concurrentInitial.Items), "Racing first declarations duplicated a group or changed items");
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.EnsureContainer(account, character.Id, CostumeContainer with { Id = 1 }), "Conflicting internal ID");
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.EnsureContainer(account, character.Id, CostumeContainer with { Id = 3 }), "Conflicting wire group");
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.EnsureContainer(account, character.Id, CostumeContainer with { Capacity = 31 }), "Conflicting capacity");
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.EnsureContainer(stranger, character.Id, new(3, 32, InventoryContainerKind.Equipment, 2)), "Foreign owner declaration");
        Require(InitializationMark(path, character.Id) == originalMark, "Rejected or concurrent declaration changed starter mark");

        var first = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 0), new(2, ushort.MaxValue));
        Require(first.Source == new InventorySlot(0, 0) && first.Target == new InventorySlot(2, 0),
            "Costume automatic target was not resolved to its actual group slot");
        AssertStatePreserved(initial.Items, first.Snapshot.Items);
        var acknowledgement = new Wire(InventoryPackets.MoveReply(
            new(new(0, 0, first.Source.Slot), new(1, 1, first.Target.Slot)), true));
        Require(acknowledgement.U16() == 45251 && acknowledgement.U16() == 0 && acknowledgement.U16() == 0 &&
            acknowledgement.U16() == 0 && acknowledgement.U16() == 1 && acknowledgement.U16() == 0 &&
            acknowledgement.U16() == 1 && acknowledgement.Byte() == 1, "Costume ACK retained automatic sentinel or lost group");
        acknowledgement.End();

        // Fill the gap left by dressing. A replacement must use its vacated source
        // slot, rather than require another free bag slot or discard the old costume.
        inventory.Move(account, character.Id, new(1, 0), new(0, 0));
        var beforeReplacement = inventory.Get(account, character.Id);
        Require(beforeReplacement.Items.Count(i => i.ContainerId == 0) == 4, "Replacement fixture bag was not full");
        var replacement = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(2, ushort.MaxValue));
        Require(replacement.Snapshot.Items.Single(i => i.TemplateId == 4101) is { ContainerId: 0, Slot: 1 } &&
            replacement.Snapshot.Items.Single(i => i.TemplateId == 4102) is { ContainerId: 2, Slot: 0 },
            "Full-bag replacement failed to return the previous costume to its source slot");
        AssertStatePreserved(initial.Items, replacement.Snapshot.Items);

        // Occupied bag target's body costume cannot be swapped back into a head slot.
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(2, 0), new(0, 2)), "Incompatible reverse equipment slot");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 1), new(1, 0)), "Costume into ordinary group same slot");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 0), new(2, 0)), "Ordinary equipment into costume group same slot");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 1), new(2, 2)), "Head costume into body slot");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(1, ushort.MaxValue)), "Automatic target wrong group");
        inventory.EnsureContainer(account, character.Id, new(3, 32, InventoryContainerKind.Equipment, 2));
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(3, ushort.MaxValue)), "Unconfirmed group2 automatic target");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 1), new(3, 0)), "Unconfirmed group2 explicit target");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveResolved(account, character.Id, new(0, 1), new(2, ushort.MaxValue), 1), "Partial automatic equipment");
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.Move(stranger, character.Id, new(2, 0), new(0, 1)), "Foreign owner move");

        var body = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 2), new(2, ushort.MaxValue));
        Require(body.Target == new InventorySlot(2, 2), "Body automatic equipment resolved a head slot");
        var twoGroupSnapshot = new InventorySnapshot(body.Snapshot.Containers.Where(c => c.Id != 3).ToArray(), body.Snapshot.Items);
        CheckEquipmentGroups(twoGroupSnapshot);
        var undressed = inventory.Move(account, character.Id, new(2, 0), new(0, 2));
        Require(undressed.Items.Single(i => i.TemplateId == 4102) is { ContainerId: 0, Slot: 2 }, "Explicit costume removal failed");
        CheckRemovedCostumeSlot(body.Snapshot, undressed);
        AssertStatePreserved(initial.Items, undressed.Items);

        var reopened = new InventoryStore(path, Define);
        EqualSnapshot(undressed, reopened.Get(account, character.Id), "Costume positions did not persist on reopen");
        var laterInitialization = reopened.EnsureInitial(account, character.Id, "later-profile", legacyContainers,
            [new(0, 2, 4101, 1)]);
        EqualSnapshot(undressed, laterInitialization, "Re-login initialization reissued or replaced costumes");
        Require(InitializationMark(path, character.Id) == originalMark, "Re-login rewrote starter mark");

        await TestQuantityGuard(path, characters, account);
        TestAutomaticUndress(path, characters, account, stranger);
    }

    private static Task TestQuantityGuard(string path, CharacterStore characters, long account)
    {
        var character = characters.Create(account, 1, "时装数量检查", 4, new byte[32]);
        var inventory = new InventoryStore(path, Define);
        inventory.EnsureInitial(account, character.Id, "costume-quantity-fixture",
            [new(0, 2), CostumeContainer], [new(0, 0, 4301, 2, 0x10, 19)]);
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 0), new(2, ushort.MaxValue)), "Multi-quantity automatic equipment");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 0), new(2, 0)), "Multi-quantity explicit equipment");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.Move(account, character.Id, new(0, 0), new(2, 0), 1), "Splitting an equip stack into equipment");
        return Task.CompletedTask;
    }

    private static void TestAutomaticUndress(string path, CharacterStore characters, long account, long stranger)
    {
        var character = characters.Create(account, 3, "时装自动脱下", 4, new byte[32]);
        var inventory = new InventoryStore(path, Define);
        // Internal IDs deliberately differ from wire group order. The first bag
        // group also contains a gap, so picking by ID or appending would fail.
        var initial = inventory.EnsureInitial(account, character.Id, "automatic-undress-fixture",
            [new(4, 2, GroupId: 1), new(8, 3), new(1, 32, InventoryContainerKind.Equipment), CostumeContainer],
            [new(8, 0, 4102, 1, 0x04, 21),
                new(8, 2, 4301, 2, 0x08, 22),
                new(2, 0, 4101, 1, 0x10, 23),
                new(2, 2, 4201, 1, 0x18, 24),
                new(1, 0, 4001, 1, 0x20, 25),
                new(1, 1, 4003, 1, 0x40, 26)]);
        Reject<InvalidDataException>(inventory, account, character.Id,
            () => inventory.MoveToAnyBag(stranger, character.Id, new(2, 0)), "Foreign owner automatic removal");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveToAnyBag(account, character.Id, new(8, 0)), "Bag source automatic removal");
        Reject<InventoryOperationException>(inventory, account, character.Id,
            () => inventory.MoveToAnyBag(account, character.Id, new(2, 31)), "Empty source automatic removal");
        var first = inventory.MoveToAnyBag(account, character.Id, new(2, 0));
        Require(first.Source == new InventorySlot(2, 0) && first.Target == new InventorySlot(8, 1),
            "Automatic removal did not pick the first free group0 slot");
        AssertStatePreserved(initial.Items, first.Snapshot.Items);
        var ack = new Wire(InventoryPackets.MoveReply(new(new(1, 1, first.Source.Slot), new(0, 0, first.Target.Slot)), true));
        Require(ack.U16() == 45251 && ack.U16() == 1 && ack.U16() == 0 && ack.U16() == 1 &&
            ack.U16() == 0 && ack.U16() == 1 && ack.U16() == 0 && ack.Byte() == 1,
            "Automatic removal ACK lost the resolved target slot/group");
        ack.End();
        CheckRemovedCostumeSlot(initial, first.Snapshot);
        var second = inventory.MoveToAnyBag(account, character.Id, new(2, 2));
        Require(second.Target == new InventorySlot(4, 0), "Full first bag group did not advance to next bag group");
        var third = inventory.MoveToAnyBag(account, character.Id, new(1, 0));
        Require(third.Target == new InventorySlot(4, 1), "Automatic ordinary removal did not pick next free slot");
        AssertStatePreserved(initial.Items, third.Snapshot.Items);
        var beforeFull = inventory.Get(account, character.Id);
        try
        {
            inventory.MoveToAnyBag(account, character.Id, new(1, 1));
            throw new InvalidOperationException("Full bags accepted automatic removal");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.StackFull)
        {
            EqualSnapshot(beforeFull, inventory.Get(account, character.Id), "Full bags lost or swapped equipped item");
        }
        EqualSnapshot(beforeFull, new InventoryStore(path, Define).Get(account, character.Id),
            "Automatic removal destinations did not persist");

        // This entry point has no requested quantity. A corrupt multi-item equipped
        // stack must still be rejected rather than moved as an ordinary bag stack.
        var invalidCharacter = characters.Create(account, 4, "时装脱下数量", 4, new byte[32]);
        inventory.EnsureInitial(account, invalidCharacter.Id, "invalid-undress-quantity-fixture",
            [new(0, 2), CostumeContainer], [new(2, 0, 4301, 2)]);
        Reject<InventoryOperationException>(inventory, account, invalidCharacter.Id,
            () => inventory.MoveToAnyBag(account, invalidCharacter.Id, new(2, 0)), "Multi-quantity equipped automatic removal");
    }

    private static ItemDefinition? Define(uint id) => id switch
    {
        4001 or 4002 => new(id, 1, 25, 0, null, "Synthetic ordinary equipment") { RequiredLevel = 1, ClassMask = 4 },
        4003 => new(id, 1, 27, 1, null, "Synthetic second ordinary slot") { RequiredLevel = 1, ClassMask = 4 },
        4101 or 4102 => new(id, 1, 38, 0, null, "Synthetic head costume") { EquipmentGroup = 1 },
        4201 => new(id, 1, 41, 2, null, "Synthetic body costume") { EquipmentGroup = 1 },
        4301 => new(id, 2, 47, 0, null, "Synthetic invalid multi-quantity equipment") { EquipmentGroup = 1 },
        _ => null
    };

    private static void AssertStatePreserved(IReadOnlyList<InventoryItem> expected, IReadOnlyList<InventoryItem> actual) =>
        Require(expected.OrderBy(i => i.InstanceId).Select(i => i with { ContainerId = 0, Slot = 0 })
            .SequenceEqual(actual.OrderBy(i => i.InstanceId).Select(i => i with { ContainerId = 0, Slot = 0 })),
            "Costume move lost template, quantity, instance, owner, durability, flags or opaque field");

    private static string InitializationMark(string path, long character)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT profile_key || '|' || initialized_utc FROM inventory_initialization WHERE character_id=$character;";
        command.Parameters.AddWithValue("$character", character);
        return (string)command.ExecuteScalar()!;
    }

    private static void CheckEquipmentGroups(InventorySnapshot snapshot)
    {
        var packet = new Wire(InventoryPackets.EquipmentState(snapshot, Define));
        Require(packet.U16() == 4480 && packet.Byte() == 4, "Equipment initialization lost a costume model dependency");
        Require(packet.Byte() == 0 && packet.U32() == 0, "Empty ordinary group bitmap was not preserved");
        Require(packet.Byte() == 1 && packet.U32() == 5, "Costume bitmap did not preserve distinct head/body slots");
        ReadItem(packet, snapshot.Items.Single(i => i.ContainerId == 2 && i.Slot == 0));
        ReadItem(packet, snapshot.Items.Single(i => i.ContainerId == 2 && i.Slot == 2));
        Require(packet.Byte() == 2 && packet.U32() == 0, "Equipment initialization omitted the fishing tooltip group.");
        Require(packet.Byte() == 7 && packet.U32() == 0, "Equipment initialization omitted the native empty model display group");
        Require(packet.U16() == 0 && packet.U16() == 6, "Equipment trailing vector boundaries changed");
        for (var i = 0; i < 6; i++) Require(packet.U16() == 0, "Equipment local fixed field changed");
        Require(packet.Byte() == 0 && packet.Byte() == 0, "Equipment trailing additional groups changed");
        packet.End();
    }

    private static void CheckRemovedCostumeSlot(InventorySnapshot before, InventorySnapshot after)
    {
        var updates = InventoryPackets.Updates(before, after, Define);
        Require(updates.Count == 2, "Removing a costume did not update exactly the bag and equipment addresses");
        var clear = updates.Single(bytes => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) == 1);
        var packet = new Wire(clear);
        Require(packet.U16() == 17962 && packet.U16() == 1 && packet.U16() == 1 && packet.U16() == 0 && packet.U32() == 0,
            "Removing costume cleared the wrong group, or omitted the complete empty item record");
        packet.End();
    }

    private static void ReadItem(Wire reader, InventoryItem item)
    {
        Require(reader.U32() == item.TemplateId && reader.U16() == item.Quantity && reader.U16() == item.Field58 &&
            reader.U16() == 0 && reader.Byte() == item.BindFlags, "Costume item fields changed on wire");
        Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 }) &&
            reader.U32() == uint.MaxValue && reader.U16() == 1, "Costume optional instance fields changed");
    }

    private static void EqualSnapshot(InventorySnapshot expected, InventorySnapshot actual, string message) =>
        Require(expected.Containers.SequenceEqual(actual.Containers) && expected.Items.SequenceEqual(actual.Items), message);

    private static void Reject<T>(InventoryStore inventory, long account, long character, Action operation, string reason)
        where T : Exception
    {
        var before = inventory.Get(account, character);
        try { operation(); }
        catch (T)
        {
            EqualSnapshot(before, inventory.Get(account, character), reason + " changed persisted inventory");
            return;
        }
        throw new InvalidOperationException(reason + " was accepted");
    }

    private sealed class Wire(byte[] bytes)
    {
        private int offset;
        internal byte Byte() => bytes[offset++];
        internal ushort U16() { var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2)); offset += 2; return value; }
        internal uint U32() { var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4)); offset += 4; return value; }
        internal byte[] Raw(int count) { var value = bytes.AsSpan(offset, count).ToArray(); offset += count; return value; }
        internal void End() => Require(offset == bytes.Length, "Unexpected trailing costume protocol bytes");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
