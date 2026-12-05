using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class GmItemGrantTests
{
    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("gm-item-grant-tests");
        var path = Path.Combine(directory.Path, "grant.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("gm-item-fixture");
        var character = characters.Create(account, 0, "发放事务测试", 4, []);
        var other = characters.Create(account, 1, "发放隔离测试", 4, []);
        var definition = new ItemDefinition(42, 10, 0, null, null, "测试材料");
        var inventory = new InventoryStore(path, id => id == definition.Id ? definition : null);
        inventory.EnsureInitial(account, character.Id, "gm-test", [new(0, 3)], [new(0, 0, 42, 4, Field58: 1)]);
        inventory.EnsureInitial(account, other.Id, "gm-test", [new(0, 3)], []);
        var calls = 0;
        var grants = new GmItemGrantStore(path, inventory, (_, _, _) =>
        { calls++; return new(definition, id => InventoryItemFactory.CreateBase(definition, id), false); });
        GmItemGrantRequest Order(int quantity) => new(Guid.NewGuid().ToString("D"), character.Id, "C_Item.ini", "42", 42, quantity, "定向验证");
        var order = Order(12);
        var receipt = grants.Grant(account, order);
        Require(receipt.After.Items.Select(i => i.Quantity).SequenceEqual(new[] { 10, 6 }), "GM did not merge/split by the common stack limit.");
        var replay = grants.Grant(account, order);
        Require(replay.Result.Replayed && calls == 1 && replay.After.Items.Sum(i => i.Quantity) == 16, "Replay re-ran creation or duplicated items.");
        Expect<InvalidDataException>(() => grants.Grant(account, order with { Quantity = 13 }));
        Expect<InventoryOperationException>(() => grants.Grant(account, Order(15)));
        Require(inventory.Get(account, character.Id).Items.Sum(i => i.Quantity) == 16 && grants.History().Count == 1,
            "Full-bag delivery committed partial items or an audit row.");
        Expect<InvalidDataException>(() => grants.Grant(account + 999, Order(1)));
        foreach (var bad in new[] { order with { Quantity = 0 }, order with { Quantity = 65536 }, order with { Reason = " " },
            order with { Reason = "a\nb" }, order with { RequestId = "invalid" }, order with { Source = "other.ini" }, order with { ClientKey = null! } })
            Expect<ArgumentException>(() => GmItemGrantStore.Validate(bad));
        var concurrent = Order(2);
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => grants.Grant(account, concurrent))));
        Require(results.Count(result => !result.Result.Replayed) == 1 && inventory.Get(account, character.Id).Items.Sum(i => i.Quantity) == 18
            && grants.History().Count == 2 && inventory.Get(account, other.Id).Items.Count == 0, "Concurrent delivery or target isolation failed.");
        var offline = new LocalGmCommands(() => [], grants);
        Require((await offline.GrantAsync(concurrent, default)).Replayed, "Offline receipt recovery required an online session.");
        try { await offline.GrantAsync(Order(1), default); throw new Exception("Offline fresh delivery succeeded."); }
        catch (LocalGmException error) { Require(error.StatusCode == 404, "Offline failure status changed."); }
        VerifyMigration(path, characters);
        VerifyCanonical();
        directory.Complete();
        Console.WriteLine("PASS GM item atomic stacks/rollback, audit, exactly-once concurrency, offline recovery and source qualification.");
    }

    private static void VerifyMigration(string path, CharacterStore characters)
    {
        using (var db = new SqliteConnection($"Data Source={path}"))
        {
            db.Open();
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            using var command = db.CreateCommand();
            // Restore the conditional modules present in actual schema15. Merely
            // lowering user_version leaves newer tables and masks a valid replay
            // with duplicate CREATE errors after the intended GM-table conflict.
            command.CommandText = MigrationTestSupport.DropRuntimeConfigurationSql + """
                DROP TABLE character_scene_transfers;
                DROP TABLE character_scene_buffs;
                DROP TABLE character_item_scene_events;
                DROP TABLE character_quest_scene_events;
                DROP TABLE gm_item_grants;
                PRAGMA user_version=15;
                CREATE TABLE gm_item_grants(marker TEXT);
                INSERT INTO gm_item_grants VALUES('preserved');
                """;
            command.ExecuteNonQuery();
        }
        Expect<SqliteException>(characters.Initialize);
        using (var db = new SqliteConnection($"Data Source={path}"))
        {
            db.Open(); using var command = db.CreateCommand(); command.CommandText = "PRAGMA user_version;";
            Require(Convert.ToInt32(command.ExecuteScalar()) == 15, "Failed GM migration advanced schema version.");
            command.CommandText = "SELECT marker FROM gm_item_grants;";
            Require((string)command.ExecuteScalar()! == "preserved", "Failed GM migration overwrote a conflicting table.");
            command.CommandText = "DROP TABLE gm_item_grants;"; command.ExecuteNonQuery();
        }
        characters.Initialize(); characters.Initialize();
        using var migrated = new SqliteConnection($"Data Source={path}"); migrated.Open();
        using var version = migrated.CreateCommand(); version.CommandText = "PRAGMA user_version;";
        Require(Convert.ToInt32(version.ExecuteScalar()) == CharacterStore.SchemaVersion, "Schema15 did not migrate to current.");
    }

    private static void VerifyCanonical()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var items = new ClientItemCatalog(new(path, game, index), resources);
        var catalog = new ClientGmItemGrantCatalog(items, resources);
        var box = catalog.Resolve("C_Item.ini", "21599", 21599);
        Require(box.Item.ItemType == 104 && box.Item.MaxStack == 1 && box.Create(3).BindFlags == 0 && !box.Individual,
            "The current box was not created as a template instance under the explicit GM policy.");
        Expect<InvalidDataException>(() => catalog.Resolve("C_Item.ini", "21599", 21600));
        Expect<InvalidDataException>(() => catalog.Resolve("C_Item.ini", "021599", 21599));
        var equipment = catalog.Resolve("C_Item.ini", "10067", 10067);
        Require(equipment.Individual && equipment.Create(3).AttributeQuality.HasValue, "GM equipment skipped qualified quality creation.");
        var mallRow = resources.GetAll("C_ItemMall.ini").First(row => row.ClientId > 0
            && string.IsNullOrWhiteSpace(row.Fields[24]) && string.IsNullOrWhiteSpace(row.Fields[25]) && row.Fields[8] == "57");
        Require(catalog.Resolve("C_ItemMall.ini", mallRow.ClientKey, mallRow.ClientId!.Value).Item.Id == mallRow.ClientId,
            "Mall source identity was replaced with an assumed ID.");
        var ordinary = resources.GetAll("C_Item.ini");
        var mall = resources.GetAll("C_ItemMall.ini").ToDictionary(row => row.ClientId!.Value);
        var collision = ordinary.FirstOrDefault(row => row.ClientId is { } id && mall.TryGetValue(id, out var shared)
            && !row.Fields.SequenceEqual(shared.Fields) && items.GetItem(id) is not null);
        if (collision is not null) Expect<InvalidDataException>(() => catalog.Resolve("C_Item.ini", collision.ClientKey, collision.ClientId!.Value));
        var timed = ordinary.First(row => row.Fields[24] is not ("" or "0") || row.Fields[25] is not ("" or "0"));
        Expect<InvalidDataException>(() => catalog.Resolve("C_Item.ini", timed.ClientKey, timed.ClientId!.Value));
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
