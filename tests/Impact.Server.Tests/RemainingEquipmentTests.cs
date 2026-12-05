using System.Text.Json;
using System.Buffers.Binary;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class RemainingEquipmentTests
{
    internal static Task Run()
    {
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var database = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(database)) throw new InvalidOperationException("Remaining equipment requires the current canonical catalog.");
        var resources = new ClientResourceCatalog(database, game, index);
        var catalog = new ClientItemCatalog(new ClientDataCatalog(database, game, index), resources);
        using var directory = new SqliteTestDirectory("remaining-equipment");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("remaining-equipment");
        var character = characters.Create(account, 0, "完整装备", 4, new byte[32]);
        var profile = new CharacterProgressStore(path).GetOrCreate(character);
        using (var connection = new SqliteConnection("Data Source=" + path))
        {
            connection.Open();
            CharacterProfileTestSupport.WriteJson(connection, character.Id, JsonSerializer.Serialize(profile with { Level = 100, SecondaryClassMask = 1 }));
        }
        var rows = resources.GetAll("C_Item.ini");
        uint Select(int type) => rows.Where(row => row.ClientId is not null && row.Fields[8] == type.ToString())
            .Select(row => row.ClientId!.Value).Where(id => catalog.GetItem(id) is { EquipmentSlot: not null } definition &&
                definition.RequiredLevel <= 100 && (definition.MaximumLevel == 0 || definition.MaximumLevel >= 100) &&
                definition.BodyTypeMask == ushort.MaxValue && (definition.ClassMask == 0 || (definition.ClassMask & 5) != 0))
            .Order().First();
        var specifications = new (int Type, ushort Group, ushort Slot)[]
        {
            (1, 0, 1), (2, 0, 2), (3, 0, 3), (4, 0, 7), (5, 0, 8), (6, 0, 4),
            (37, 0, 9), (38, 0, 10), (39, 0, 11),
            (7001, 2, 5), (7002, 2, 6), (7003, 2, 1), (7004, 2, 2),
            (7005, 2, 4), (7006, 2, 3), (7007, 2, 11), (7008, 2, 12), (7, 0, 6)
        };
        var ids = specifications.Select(spec => Select(spec.Type)).ToArray();
        var inventory = new InventoryStore(path, catalog.GetItem);
        var seeded = inventory.EnsureInitial(account, character.Id, "remaining-equipment-fixture",
            [new(0, 30), new(1, 32, InventoryContainerKind.Equipment),
                new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)],
            [.. ids.Select((id, i) => new InitialInventoryItem(0, checked((ushort)i), id, specifications[i].Type == 7002 ? 30 : 1)),
                new(0, 18, ids[8], 1)]);
        for (var i = 0; i < specifications.Length; i++)
        {
            var spec = specifications[i];
            var container = spec.Group == 2 ? (ushort)3 : (ushort)1;
            var moved = inventory.MoveResolved(account, character.Id, new InventorySlot(0, checked((ushort)i)), new(container, ushort.MaxValue));
            var original = seeded.Items.Single(item => item.Slot == i);
            Require(moved.Target == new InventorySlot(container, spec.Slot) &&
                moved.Snapshot.Items.Contains(original with { ContainerId = container, Slot = spec.Slot }),
                $"Current type{spec.Type} did not preserve its native group/slot and instance.");
        }
        // Two legal trophy slots must remain distinct. Automatic placement fills the free slot.
        inventory.MoveResolved(account, character.Id, new InventorySlot(1, 11), new(0, 0));
        inventory.MoveResolved(account, character.Id, new InventorySlot(0, 0), new(1, 12));
        var trophy = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 18), new(1, ushort.MaxValue));
        Require(trophy.Target == new InventorySlot(1, 11) && trophy.Snapshot.Items.Count(item => item.TemplateId == ids[8]) == 2,
            "Trophy automatic placement replaced an occupied alternate slot.");
        var before = inventory.Get(account, character.Id);
        var progress = new CharacterProgressStore(path);
        Reject(() => progress.SetSecondaryClass(character, 2, inventory), InventoryError.RequirementNotMet);
        Require(progress.ReadSecondaryClass(character) == 1, "A class change left an incompatible secondary weapon equipped.");
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(3, 5), new(1, 5)), InventoryError.EquipmentUnverified);
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(1, 6), new(1, 5)), InventoryError.RequirementNotMet);
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(3, 11), new(3, 12)), InventoryError.EquipmentUnverified);
        Require(inventory.Get(account, character.Id).Items.SequenceEqual(before.Items), "Rejected equipment moves mutated inventory.");
        foreach (var item in before.Items.Where(item => item.ContainerId != 0))
        {
            var removed = inventory.MoveToAnyBag(account, character.Id, new(item.ContainerId, item.Slot));
            Require(removed.Snapshot.Items.Contains(item with { ContainerId = removed.Target.ContainerId, Slot = removed.Target.Slot }),
                "Automatic unequip lost bait quantity or instance metadata.");
        }
        var final = inventory.Get(account, character.Id);
        Require(final.Items.All(item => item.ContainerId == 0) && final.Items.Single(item => item.TemplateId == ids[10]).Quantity == 30,
            "Fishing bait stack was split, consumed or lost on unequip.");
        Require(new InventoryStore(path, catalog.GetItem).Get(account, character.Id).Items.SequenceEqual(final.Items),
            "Remaining equipment state was not durable across reopening the store.");
        Require(progress.SetSecondaryClass(character, 2, inventory).SecondaryClassMask == 2 &&
            new CharacterProgressStore(path).GetOrCreate(character).SecondaryClassMask == 2,
            "Secondary class did not persist after the dependent equipment was removed.");
        var saved = new CharacterProgressStore(path).GetOrCreate(character);
        var state = ZoneCharacterPackets.State(character, saved);
        var emptySecondary = ZoneCharacterPackets.State(character, saved with { SecondaryClassMask = 0 });
        // Independently count the .58 reader's empty maps, six fixed 35-byte records
        // and both UTF8 string regions; packet-object +744 is not a wire offset.
        var secondaryOffset = 397 + Encoding.UTF8.GetByteCount(character.Name);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(state.AsSpan(secondaryOffset - 6)) == 2 &&
            BinaryPrimitives.ReadUInt32LittleEndian(state.AsSpan(secondaryOffset - 4)) == 4 &&
            BinaryPrimitives.ReadUInt32LittleEndian(state.AsSpan(secondaryOffset)) == 2 &&
            state.AsSpan(0, secondaryOffset).SequenceEqual(emptySecondary.AsSpan(0, secondaryOffset)) &&
            state.AsSpan(secondaryOffset + 4).SequenceEqual(emptySecondary.AsSpan(secondaryOffset + 4)),
            "Reentry S4038 omitted or misplaced the persisted secondary class or changed adjacent state.");
        var list = new PacketReader(CharacterPackets.List([character], progress: progress.ReadListProgress));
        Require(list.U16() == 60647 && list.Byte() == 0 && list.Byte() == 1 && list.U32() == character.Id &&
            list.String() == character.Name && list.U16() == 1 && list.U16() == saved.Level && list.U32() == 0 && list.U32() == 0 &&
            list.Byte() == 0 && list.Byte() == 0 && list.Byte() == 2 && list.U32() == 4 && list.U32() == 2 &&
            list.Raw(32).SequenceEqual(character.Appearance) && list.Byte() == 0 && list.Byte() == 0 &&
            list.U16() == ushort.MaxValue && list.U16() == 0 && list.U16() == 8,
            "Selection S60647 lost the second class or shifted the appearance/preview boundaries.");
        list.End();
        directory.Complete();
        return Task.CompletedTask;
    }

    private static void Reject(Action action, InventoryError expected)
    {
        try { action(); throw new InvalidOperationException("Invalid equipment placement succeeded."); }
        catch (InventoryOperationException error) when (error.Error == expected) { }
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
