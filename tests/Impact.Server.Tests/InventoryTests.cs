using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class InventoryTests
{
    internal static async Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "inventory.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("inventory-test");
        var stranger = characters.GetOrCreateLocalAccount("unrelated");
        var character = characters.Create(account, 0, "背包测试", 4, new byte[32]);
        ItemDefinition? Define(uint id) => id switch
        {
            1001 => new(id, 999, 0, null, null, "Synthetic stack"),
            1002 => new(id, 1, 100, null, null, "Synthetic equipment"),
            _ => null
        };
        var inventory = new InventoryStore(path, Define);
        InventoryContainer[] containers = [new(0, 8), new(1, 32, InventoryContainerKind.Equipment)];
        InitialInventoryItem[] seed = [new(0, 0, 1001, 100), new(0, 2, 1001, 998), new(0, 3, 1002, 1)];
        var initialized = inventory.EnsureInitial(account, character.Id, "test-1", containers, seed);
        Require(initialized.Items.Select(i => i.InstanceId).Distinct().Count() == 3, "Instances not unique");
        Require(initialized.Items.All(i => i.InstanceId != i.TemplateId), "Template ID was used as instance ID");
        var original = initialized.Items.Single(i => i.Slot == 0).InstanceId;
        var split = inventory.Move(account, character.Id, new(0, 0), new(0, 1), 20);
        Require(split.Items.Single(i => i.Slot == 0).Quantity == 80, "Split source incorrect");
        Require(split.Items.Single(i => i.Slot == 1).Quantity == 20 && split.Items.Single(i => i.Slot == 1).InstanceId != original,
            "Split must create a distinct instance");
        var merged = inventory.Move(account, character.Id, new(0, 1), new(0, 0));
        Require(merged.Items.Single(i => i.Slot == 0).Quantity == 100 && merged.Items.All(i => i.Slot != 1), "Merge duplicated items");
        Require(merged.Items.Single(i => i.Slot == 0).InstanceId == original, "Merge target identity changed");
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 0), new(0, 2), 2));
        Require(inventory.Get(account, character.Id).Items.SequenceEqual(merged.Items), "Failed merge committed partial changes");
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 0), new(0, 8)));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 0), new(99, 0)));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 0), new(0, 1), -1));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 0), new(0, 3), 10));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 3), new(1, 0)));
        Expect<InvalidDataException>(() => inventory.Get(stranger, character.Id));
        Expect<InvalidDataException>(() => inventory.Move(stranger, character.Id, new(0, 0), new(0, 1)));
        var swapped = inventory.Move(account, character.Id, new(0, 0), new(0, 3));
        Require(swapped.Items.Single(i => i.Slot == 3).InstanceId == original && swapped.Items.Single(i => i.Slot == 0).TemplateId == 1002,
            "Swap lost instance identity");
        var afterDiscard = inventory.Discard(account, character.Id, new(0, 3), 5);
        Require(afterDiscard.Items.Single(i => i.Slot == 3).Quantity == 95, "Discard quantity incorrect");
        characters.Initialize();
        var reopened = new InventoryStore(path, Define);
        Require(reopened.EnsureInitial(account, character.Id, "later-profile", containers, seed).Items.SequenceEqual(afterDiscard.Items),
            "Re-login reissued starter items or lost changes");
        var concurrent = await Task.WhenAll(new ushort[] { 4, 5 }.Select(slot => Task.Run(() =>
            reopened.Move(account, character.Id, new(0, 3), new(0, slot), 10))));
        var final = reopened.Get(account, character.Id);
        Require(final.Items.Where(i => i.TemplateId == 1001).Sum(i => i.Quantity) == 1093, "Concurrent split changed total quantity");
        Require(final.Items.Select(i => (i.ContainerId, i.Slot)).Distinct().Count() == final.Items.Count, "Duplicate occupied slots");
        var ids = final.Items.Select(i => i.InstanceId).Order().ToArray();
        Require(reopened.EnsureInitial(account, character.Id, "test-1", containers, seed).Items.Select(i => i.InstanceId).Order().SequenceEqual(ids),
            "Repeated initialization changed instance IDs");

        var failedCharacter = characters.Create(account, 1, "初始化回滚", 4, new byte[32]);
        Expect<InvalidDataException>(() => inventory.EnsureInitial(account, failedCharacter.Id, "bad", containers, [new(0, 0, 9999, 1)]));
        Require(inventory.Get(account, failedCharacter.Id).Containers.Count == 0, "Invalid initialization left containers behind");
        Require(inventory.EnsureInitial(account, failedCharacter.Id, "good", containers, seed).Items.Count == 3, "Retry after rollback failed");
        var capped = inventory.Move(account, failedCharacter.Id, new(0, 0), new(0, 2));
        Require(capped.Items.Single(i => i.Slot == 2).Quantity == 999 && capped.Items.Single(i => i.Slot == 0).Quantity == 99,
            "Dragging a whole stack must fill available capacity and preserve the remainder");
        Expect<InventoryOperationException>(() => inventory.Move(account, failedCharacter.Id, new(0, 0), new(0, 2)));
        Require(inventory.Discard(account, failedCharacter.Id, new(0, 0), 0).Items.All(i => i.Slot != 0),
            "Zero discard policy did not remove the entire authoritative stack");

        using var db = new SqliteConnection($"Data Source={path}");
        db.Open();
        using var version = db.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        Require((long)version.ExecuteScalar()! == CharacterStore.SchemaVersion, "Reinitialization reset the schema version");

        // Upgrade an actual old schema containing a character, preserving its IDs and appearance.
        var legacyPath = Path.Combine(directory, "legacy.db");
        using (var legacy = new SqliteConnection($"Data Source={legacyPath}"))
        {
            legacy.Open();
            using var setup = legacy.CreateCommand();
            setup.CommandText = """
                CREATE TABLE accounts(id INTEGER PRIMARY KEY, login TEXT UNIQUE, created_utc TEXT);
                CREATE TABLE characters(id INTEGER PRIMARY KEY, account_id INTEGER REFERENCES accounts(id),
                    slot INTEGER, name TEXT UNIQUE, class_id INTEGER, appearance BLOB, UNIQUE(account_id,slot));
                INSERT INTO accounts VALUES(7,'legacy','2026-10-07');
                INSERT INTO characters VALUES(23,7,0,'既有角色',4,zeroblob(32));
                PRAGMA user_version=1;
                """;
            setup.ExecuteNonQuery();
        }
        var upgraded = new CharacterStore(legacyPath);
        upgraded.Initialize();
        upgraded.Initialize();
        Require(upgraded.List(7).Single() is { Id: 23, ClassId: 4 } legacyCharacter && legacyCharacter.Appearance.Length == 32,
            "Migration altered an existing character");
        Require(new InventoryStore(legacyPath, Define).EnsureInitial(7, 23, "legacy-starter", containers, seed).Items.Count == 3,
            "Migrated inventory schema was not usable");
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
