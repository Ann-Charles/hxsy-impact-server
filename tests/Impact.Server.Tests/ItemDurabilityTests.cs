using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ItemDurabilityTests
{
    internal static Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "durability.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("durability-owner");
        var stranger = characters.GetOrCreateLocalAccount("durability-stranger");
        var character = characters.Create(account, 0, "耐久修复", 4, new byte[32]);
        ItemDefinition? Define(uint id) => id switch
        {
            1001 => new(id, 1, 100, null, null, "Synthetic durable") { WireUsesDurability = true },
            1002 => new(id, 1, 0, null, null, "Synthetic zero template") { WireUsesDurability = true },
            1003 => new(id, 999, 0, null, null, "Synthetic stack"),
            _ => null
        };
        var inventory = new InventoryStore(path, Define);
        InventoryContainer[] containers = [new(0, 16)];
        InitialInventoryItem[] seed = [
            new(0, 0, 1001, 1),
            new(0, 1, 1001, 1),
            new(0, 2, 1001, 1),
            new(0, 3, 1001, 1),
            new(0, 4, 1001, 1),
            new(0, 5, 1002, 1),
            new(0, 6, 1003, 7, Field58: 37)
        ];
        var initial = inventory.EnsureInitial(account, character.Id, "durability-test", containers, seed);
        Require(initial.Items.Where(i => i.TemplateId == 1001).All(i => i.Durability == 100 && i.Field58 == 100),
            "Initial durable items did not receive a current/template maximum pair");
        Require(initial.Items.Single(i => i.Slot == 5) is { Durability: 0, Field58: 1 },
            "Zero template maximum did not use the current native fallback of one");
        Require(initial.Items.Single(i => i.Slot == 6) is { Quantity: 7, Durability: 0, Field58: 37 },
            "Durability initialization changed opaque stackable Field58");

        using var db = new SqliteConnection($"Data Source={path}");
        db.Open();
        using (var corrupt = db.CreateCommand())
        {
            // Earlier creators saved 100/0 or 50/1. Other rows deliberately retain
            // valid wear, a custom positive maximum, or a current value beyond the template.
            corrupt.CommandText = """
                UPDATE inventory_items SET durability=100,field58=0,bind_flags=24,
                    strength_level=3,strength_potential=77,strength_multiplier=1.2,
                    quality_code=4,attribute_quality=$quality,
                    quality_combo0=2165,quality_combo1=472446403313,quality_combo2=511101108602,quality_combo3=0
                    WHERE character_id=$character AND slot=0;
                UPDATE inventory_items SET durability=50,field58=1 WHERE character_id=$character AND slot=1;
                UPDATE inventory_items SET durability=99,field58=100 WHERE character_id=$character AND slot=2;
                UPDATE inventory_items SET durability=99,field58=150 WHERE character_id=$character AND slot=3;
                UPDATE inventory_items SET durability=101,field58=0 WHERE character_id=$character AND slot=4;
                UPDATE inventory_items SET durability=0,field58=0 WHERE character_id=$character AND slot=5;
                """;
            corrupt.Parameters.AddWithValue("$character", character.Id);
            corrupt.Parameters.AddWithValue("$quality", (long)new ItemAttributeQuality(117, 120, 117, 114, 113, 113).Packed);
            corrupt.ExecuteNonQuery();
        }
        var before = ReadRows(db);
        Expect<InvalidDataException>(() => inventory.RepairDurabilityMaxima(stranger, character.Id));
        RequireSameRows(before, ReadRows(db), "An unrelated account changed inventory during repair");
        Require(inventory.RepairDurabilityMaxima(account, character.Id) == 3,
            "Repair must change exactly the two malformed durable maxima and the zero-template fallback");
        var after = ReadRows(db);
        var fieldIndex = ColumnIndex(db, "field58");
        var slotIndex = ColumnIndex(db, "slot");
        for (var index = 0; index < before.Count; index++)
        {
            var expected = before[index].ToArray();
            var slot = (long)expected[slotIndex]!;
            if (slot is 0 or 1) expected[fieldIndex] = 100L;
            if (slot == 5) expected[fieldIndex] = 1L;
            Require(expected.SequenceEqual(after[index]),
                $"Repair changed an inventory field other than the qualified maximum at slot {slot}");
        }
        Require(inventory.RepairDurabilityMaxima(account, character.Id) == 0, "Repair was not idempotent");
        RequireSameRows(after, ReadRows(db), "An idempotent repair rewrote inventory data");
        var repaired = inventory.Get(account, character.Id);
        Require(repaired.Items.Single(i => i.Slot == 2) is { Durability: 99, Field58: 100 }, "Repair healed existing wear");
        Require(repaired.Items.Single(i => i.Slot == 3) is { Durability: 99, Field58: 150 }, "Repair replaced a valid custom maximum");
        Require(repaired.Items.Single(i => i.Slot == 4) is { Durability: 101, Field58: 0 },
            "Repair guessed a maximum for current durability beyond the canonical template");

        var safeWear = repaired.Items.Single(i => i.Slot == 2);
        var packet = InventoryPackets.SlotUpdate(new(0, 0, 2), safeWear, Define);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) == 99
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) == 100,
            "The native item record did not preserve separate worn/current and maximum values");
        Expect<InvalidDataException>(() => InventoryPackets.SlotUpdate(new(0, 0, 2),
            safeWear with { Durability = 100, Field58 = 0 }, Define));
        Expect<InvalidDataException>(() => InventoryPackets.SlotUpdate(new(0, 0, 2),
            safeWear with { Durability = 50, Field58 = 1 }, Define));
        Expect<InvalidDataException>(() => InventoryPackets.SlotUpdate(new(0, 0, 2),
            safeWear with { Durability = 32768, Field58 = 32768 }, Define));

        using (var legacy = db.CreateCommand())
        {
            legacy.CommandText = "UPDATE inventory_items SET field58=0 WHERE character_id=$character AND slot=0;";
            legacy.Parameters.AddWithValue("$character", character.Id);
            legacy.ExecuteNonQuery();
        }
        var relogged = inventory.EnsureInitial(account, character.Id, "later-profile", containers, seed);
        Require(relogged.Items.Single(i => i.Slot == 0).Field58 == 100
            && relogged.Items.Select(i => i.InstanceId).SequenceEqual(initial.Items.Select(i => i.InstanceId)),
            "Re-login did not repair legacy maxima without reissuing starter instances");
        RequireSameRows(after, ReadRows(db), "Re-login repair changed unrelated durable or quality state");
        return Task.CompletedTask;
    }

    private static List<object?[]> ReadRows(SqliteConnection db)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT * FROM inventory_items ORDER BY instance_id;";
        using var reader = command.ExecuteReader();
        var rows = new List<object?[]>();
        while (reader.Read())
        {
            var row = new object?[reader.FieldCount];
            for (var index = 0; index < row.Length; index++) row[index] = reader.IsDBNull(index) ? null : reader.GetValue(index);
            rows.Add(row);
        }
        return rows;
    }

    private static int ColumnIndex(SqliteConnection db, string column)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT * FROM inventory_items LIMIT 0;";
        using var reader = command.ExecuteReader();
        return reader.GetOrdinal(column);
    }

    private static void RequireSameRows(IReadOnlyList<object?[]> expected, IReadOnlyList<object?[]> actual, string message) =>
        Require(expected.Count == actual.Count && expected.Zip(actual).All(pair => pair.First.SequenceEqual(pair.Second)), message);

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
