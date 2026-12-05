using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class CharacterLocationTests
{
    internal static Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "location.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("location-owner");
        var stranger = characters.GetOrCreateLocalAccount("location-stranger");
        var first = characters.Create(account, 0, "位置保存", 4, new byte[32]);
        var second = characters.Create(account, 1, "独立位置", 4, new byte[32]);
        var store = new CharacterLocationStore(path);
        Require(store.Get(account, first.Id) is null, "New character must not have a fabricated persisted spawn.");
        var location = new CharacterLocation(2, "S002", 0, new(351.875f, 489.3125f), 1000);
        Require(store.Save(account, first.Id, location), "Initial checkpoint was not committed.");
        Require(new CharacterLocationStore(path).Get(account, first.Id) == location,
            "Reconnect did not preserve exact float32 XY, map and scene identity.");
        Require(store.Get(account, second.Id) is null, "Two characters shared a location.");
        Expect<InvalidDataException>(() => store.Get(stranger, first.Id));
        Expect<InvalidDataException>(() => store.Save(stranger, first.Id, location));
        Require(location.BelongsTo(2, new("S002")) && !location.BelongsTo(3, new("S002"))
            && !location.BelongsTo(2, new("S003")) && !location.BelongsTo(2, new("S002", 1)),
            "Restore accepted a different current map, scene resource or instance.");
        var final = location with { Position = new(353.9375f, 492.75f), UpdatedUtcMs = 2000 };
        Require(store.Save(account, first.Id, final), "Final logout checkpoint did not replace its earlier position.");
        Require(!store.Save(account, first.Id, location) && store.Get(account, first.Id) == final,
            "A delayed older checkpoint overwrote a later authoritative position.");
        foreach (var invalid in new[]
        {
            final with { MapClientId = 0 }, final with { SceneKey = " " }, final with { SceneKey = " S002" },
            final with { InstanceId = -1 }, final with { UpdatedUtcMs = -1 },
            final with { Position = new(float.NaN, 1) }, final with { Position = new(1, float.PositiveInfinity) }
        })
            Expect<InvalidDataException>(() => store.Save(account, first.Id, invalid));
        Require(store.Get(account, first.Id) == final, "Invalid coordinates or ownership changed the saved position.");
        VerifySchemaNineMigration(directory);
        return Task.CompletedTask;
    }

    private static void VerifySchemaNineMigration(string directory)
    {
        var path = Path.Combine(directory, "location-schema9.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("location-schema9");
        var character = characters.Create(account, 0, "升级位置", 4, new byte[32]);
        var inventory = new InventoryStore(path, id => id == 1001 ? new(id, 1, 100, null, null, "Synthetic durable equipment") : null);
        var original = inventory.EnsureInitial(account, character.Id, "schema9-preservation",
            [new(0, 30)], [new(0, 0, 1001, 1)]);
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            MigrationTestSupport.RemoveModulesAfterVersion11(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE character_hotbar_slots; DROP TABLE character_locations; PRAGMA user_version=9;";
            command.ExecuteNonQuery();
        }
        characters.Initialize();
        var restored = characters.List(account).Single();
        Require(restored.Id == character.Id && restored.AccountId == account && restored.Name == character.Name
            && restored.ClassId == character.ClassId && restored.Slot == character.Slot
            && restored.Appearance.AsSpan().SequenceEqual(character.Appearance),
            "Schema9 location migration changed the character identity or appearance.");
        Require(inventory.Get(account, character.Id).Items.SequenceEqual(original.Items)
            && new CharacterLocationStore(path).Get(account, character.Id) is null,
            "Schema9 migration changed an existing inventory or fabricated a saved position.");
        using var migrated = new SqliteConnection($"Data Source={path}");
        migrated.Open();
        using var version = migrated.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        Require((long)version.ExecuteScalar()! == CharacterStore.SchemaVersion,
            "Current business schema migration was not applied.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
