using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class CharacterCurrencyTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var catalog = new ClientCurrencyCatalog(resources);
        Require(catalog.GetAll().Count == 30 && catalog.GetByKey(0) is null && catalog.GetByKey(65535) is null,
            "Currency alias or unknown ID became a definition.");
        Require(catalog.GetByKey(12)!.DisplayName == "钓鱼货币" && catalog.GetByKey(26)!.DisplayName == "幻彩币"
            && catalog.GetByKey(2)!.UiMaximum == 200000, "Current currency resource identity differs.");
        var uses = new ClientItemUseCatalog(resources);
        Require(uses.GetBatchByClientId(16049)!.CurrencyAwards.Single() == new ItemCurrencyAward(7, 10, 9999)
            && uses.GetBatchByClientId(31299)!.CurrencyAwards.Single() == new ItemCurrencyAward(14, 100, 99999),
            "Shared mapping changed the personal award boundary.");
        using var directory = new SqliteTestDirectory("currency-tests");
        foreach (var legacyVersion in new[] { 13, 14 }) VerifyMigration(Path.Combine(directory.Path, $"legacy-{legacyVersion}.db"), legacyVersion);
        var path = Path.Combine(directory.Path, "transactions.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("currency-owner");
        var stranger = characters.GetOrCreateLocalAccount("currency-stranger");
        var character = characters.Create(account, 0, "货币事务", 4, new byte[32]);
        var other = characters.Create(account, 1, "货币隔离", 8, new byte[32]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character); progress.GetOrCreate(other);
        var currencies = new CharacterCurrencyStore(path);
        var fresh = characters.Create(account, 2, "先存余额", 4, new byte[32]);
        currencies.SetBalance(account, fresh.Id, 12, 77);
        Require(progress.GetOrCreate(fresh).ExtendedProperties[12] == 77,
            "First profile initialization overwrote an already-established ledger balance.");
        currencies.SetBalance(account, character.Id, 12, 456);
        currencies.SetBalance(account, character.Id, 26, ulong.MaxValue);
        currencies.SetBalance(account, character.Id, 60000, 42);
        currencies.SetGuildMemberSnapshot(account, character.Id, 123);
        Require(currencies.GetBalance(account, other.Id, 12) == 0
            && progress.GetOrCreate(character).ExtendedProperties[26] == ulong.MaxValue
            && progress.GetOrCreate(character).GuildMemberCurrency == 123, "Balance isolation or ulong reload differs.");
        Expect<InvalidDataException>(() => currencies.SetBalance(stranger, character.Id, 12, 0));
        using (var db = Open(path))
        {
            Require(Scalar(db, "SELECT json_type(profile_json,'$.ExtendedProperties') IS NULL AND json_type(profile_json,'$.GuildMemberCurrency') IS NULL FROM character_progress WHERE character_id=$id;", character.Id) == "1",
                "New profiles still persist JSON currency copies.");
            Require(Scalar(db, "SELECT currency_fishing FROM character_currency_summary WHERE character_id=$id;", character.Id) == "456",
                "Named view did not query the independent ledger.");
            using (var tx = db.BeginTransaction())
            {
                CharacterCurrencyStore.Debit(db, tx, character.Id, 12, 100);
                CharacterCurrencyStore.Credit(db, tx, character.Id, 14, 5, 99999);
                // Dispose without commit models a later inventory/profile failure.
            }
            Require(currencies.GetBalance(account, character.Id, 12) == 456 && currencies.GetBalance(account, character.Id, 14) == 0,
                "Currency writes escaped the caller's failed transaction.");
            Expect<SqliteException>(() => Execute(db, $"INSERT INTO character_currency_balances VALUES({character.Id},0,500,-1,0);"));
        }
        currencies.SetBalance(account, character.Id, 12, 1);
        async Task<bool> SpendLast() => await Task.Run(() =>
        {
            using var db = Open(path); using var tx = db.BeginTransaction(deferred: false);
            try { CharacterCurrencyStore.Debit(db, tx, character.Id, 12, 1); tx.Commit(); return true; }
            catch (InvalidDataException) { return false; }
        });
        Require((await Task.WhenAll(SpendLast(), SpendLast())).Count(ok => ok) == 1
            && currencies.GetBalance(account, character.Id, 12) == 0, "Concurrent debits spent one balance twice.");
        currencies.SetGuildMemberSnapshot(account, character.Id, null);
        Require(progress.GetOrCreate(character).GuildMemberCurrency is null, "Absent guild snapshot became zero.");
        VerifyBatchUse(path, account, fresh, currencies);
        directory.Complete();
    }

    private static void VerifyBatchUse(string path, long account, Character character, CharacterCurrencyStore currencies)
    {
        const uint template = 900001;
        var item = new ItemDefinition(template, 5, 0, null, true, "Synthetic currency voucher") { ItemType = 57 };
        var inventory = new InventoryStore(path, id => id == template ? item : null);
        inventory.EnsureInitial(account, character.Id, "currency-ledger-batch", [new(0, 1)], [new(0, 0, template, 2, Field58: 1)]);
        var definition = new ItemBatchUseDefinition(template, 0, 0, 5, [new(7, 10, 9999), new(14, 1, 99999)]);
        var use = new ItemUseStore(path, inventory, _ => null, id => id == template ? definition : null);
        var receipt = use.UseBatch(account, character.Id, new(0, 0), template, 1, 1);
        Require(receipt.After.Items.Single().Quantity == 1 && receipt.Profile.ExtendedProperties[7] == 10
            && currencies.GetBalance(account, character.Id, 14) == 1,
            "Batch use did not atomically consume the item and persist both ledger awards.");
        currencies.SetBalance(account, character.Id, 14, 99999);
        // The complete currency list must be preflighted before even attempting
        // consumption, not merely restored by rollback after a later award fails.
        using (var db = Open(path)) Execute(db, "CREATE TRIGGER reject_premature_consumption BEFORE DELETE ON inventory_items BEGIN SELECT RAISE(ABORT,'consumption before currency preflight'); END;");
        Expect<ItemUseOperationException>(() => use.UseBatch(account, character.Id, new(0, 0), template, 1, 2));
        Require(inventory.Get(account, character.Id).Items.Single().Quantity == 1
            && currencies.GetBalance(account, character.Id, 7) == 10,
            "A second-currency limit allowed partial consumption or the first award.");
        using (var db = Open(path)) Execute(db, "DROP TRIGGER reject_premature_consumption;");
        currencies.SetBalance(account, character.Id, 14, 1);
        using (var db = Open(path)) Execute(db, "CREATE TRIGGER reject_test_currency BEFORE UPDATE ON character_currency_balances WHEN NEW.currency_key=14 BEGIN SELECT RAISE(ABORT,'test currency failure'); END;");
        Expect<SqliteException>(() => use.UseBatch(account, character.Id, new(0, 0), template, 1, 3));
        Require(inventory.Get(account, character.Id).Items.Single().Quantity == 1
            && currencies.GetBalance(account, character.Id, 7) == 10 && currencies.GetBalance(account, character.Id, 14) == 1,
            "A ledger persistence failure escaped the inventory/award transaction rollback.");
        using (var db = Open(path)) Execute(db, "DROP TRIGGER reject_test_currency;");
    }

    private static void VerifyMigration(string path, int legacyVersion)
    {
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("migration-owner");
        var character = characters.Create(account, 0, "货币迁移", 4, new byte[32]);
        var profile = new CharacterProgressStore(path).GetOrCreate(character);
        var node = JsonSerializer.SerializeToNode(profile)!.AsObject();
        node["FutureCurrencyTest"] = 73;
        node["Experience"] = ulong.MaxValue;
        var balances = node[nameof(CharacterInitialProfile.ExtendedProperties)]!.AsObject();
        balances["5"] = 999; balances["12"] = 456; balances["26"] = ulong.MaxValue; balances["60000"] = 42;
        node[nameof(CharacterInitialProfile.GuildMemberCurrency)] = 123;
        using (var db = Open(path))
        {
            // A current fixture must shed later migrations before replaying them.
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            Execute(db, MigrationTestSupport.DropRuntimeConfigurationSql);
            Execute(db, "DROP TABLE character_scene_transfers;");
            Execute(db, "DROP TABLE character_scene_buffs; DROP TABLE character_item_scene_events; DROP TABLE character_quest_scene_events; DROP TABLE gm_item_grants;");
            Execute(db, "DROP VIEW character_currency_summary; DROP TABLE character_currency_balances;");
            Execute(db, "UPDATE character_progress SET profile_json=$json WHERE character_id=$id;", node.ToJsonString(), character.Id);
            if (legacyVersion == 14)
                foreach (var mapping in CurrentCurrencies.Definitions.Where(item => item.JsonPath is not null))
                    Execute(db, $"ALTER TABLE character_progress ADD COLUMN {mapping.FieldName} TEXT GENERATED ALWAYS AS (profile_json -> '{mapping.JsonPath}') VIRTUAL;");
            Execute(db, $"PRAGMA user_version={legacyVersion};");
        }
        SqliteConnection.ClearAllPools();
        var legacyJson = node.ToJsonString();
        balances["12"] = -1;
        using (var db = Open(path)) Execute(db, "UPDATE character_progress SET profile_json=$json WHERE character_id=$id;", node.ToJsonString(), character.Id);
        Expect<InvalidDataException>(() => characters.Initialize());
        using (var db = Open(path))
        {
            Require(Scalar(db, "PRAGMA user_version;") == legacyVersion.ToString(CultureInfo.InvariantCulture)
                && Scalar(db, "SELECT count(*) FROM sqlite_master WHERE name='character_currency_balances';") == "0",
                "An invalid old balance committed partial migration DDL or version changes.");
            Execute(db, "UPDATE character_progress SET profile_json=$json WHERE character_id=$id;", legacyJson, character.Id);
        }
        characters.Initialize(); characters.Initialize();
        var migrated = new CharacterProgressStore(path).GetOrCreate(character);
        Require(migrated.ExtendedProperties[12] == 456 && migrated.ExtendedProperties[26] == ulong.MaxValue
            && migrated.ExtendedProperties[60000] == 42 && migrated.ExtendedProperties[5] == 999
            && migrated.GuildMemberCurrency == 123 && migrated.Experience == ulong.MaxValue && migrated.CurrentHp == profile.CurrentHp,
            "Migration lost legacy amounts, guild separation, XP or HP.");
        using var check = Open(path);
        Require(Scalar(check, "PRAGMA user_version;") == CharacterStore.SchemaVersion.ToString(CultureInfo.InvariantCulture)
            && Scalar(check, "SELECT json_extract(profile_json,'$.FutureCurrencyTest') FROM character_progress;") == "73"
            && Scalar(check, "SELECT json_type(profile_json,'$.ExtendedProperties') IS NULL AND json_type(profile_json,'$.GuildMemberCurrency') IS NULL FROM character_progress;") == "1",
            "Migration retained a competing JSON ledger or lost unknown progress.");
        Require(Scalar(check, "SELECT balance FROM character_currency_balances WHERE character_id=$id AND ledger_kind=0 AND currency_key=12;", character.Id) == "456",
            "Currency migration did not establish a numeric balance row.");
    }

    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString());
        db.Open(); return db;
    }
    private static void Execute(SqliteConnection db, string sql, string? json = null, long id = 0)
    {
        using var command = db.CreateCommand(); command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        if (json is not null) command.Parameters.AddWithValue("$json", json);
        command.ExecuteNonQuery();
    }
    private static string Scalar(SqliteConnection db, string sql, long id = 0)
    {
        using var command = db.CreateCommand(); command.CommandText = sql; command.Parameters.AddWithValue("$id", id);
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
