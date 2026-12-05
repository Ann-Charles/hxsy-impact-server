using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Microsoft.Data.Sqlite;

internal static class CharacterProfileTestSupport
{
    internal static void Write(BusinessConnection db, long character, CharacterInitialProfile profile,
        BusinessTransaction? transaction = null)
        => WriteJson(db, character, CharacterCurrencyStore.SerializeProfile(profile), transaction);

    internal static void WriteWithField(BusinessConnection db, long character, CharacterInitialProfile profile,
        string field, object value)
    {
        var json = JsonNode.Parse(CharacterCurrencyStore.SerializeProfile(profile))!.AsObject();
        json[field] = JsonSerializer.SerializeToNode(value);
        WriteJson(db, character, json.ToJsonString());
    }

    internal static void WriteJson(BusinessConnection db, long character, string json,
        BusinessTransaction? transaction = null)
    {
        var values = JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidDataException("Profile fixture must be a JSON object.");
        var patch = values.Where(pair => pair.Key is not nameof(CharacterInitialProfile.ExtendedProperties)
                and not nameof(CharacterInitialProfile.GuildMemberCurrency))
            .ToDictionary(pair => pair.Key, pair => (object?)pair.Value, StringComparer.Ordinal);
        Patch(db, character, patch, transaction);
    }

    internal static void Patch(BusinessConnection db, long character, IReadOnlyDictionary<string, object?> fields,
        BusinessTransaction? transaction = null)
    {
        if (transaction is not null)
        {
            CharacterProfilePersistence.Patch(db, transaction, character, fields);
            return;
        }
        using var tx = db.BeginTransaction();
        CharacterProfilePersistence.Patch(db, tx, character, fields);
        tx.Commit();
    }

    internal static string? ReadJson(BusinessConnection db, long character)
        => CharacterProfilePersistence.ReadJson(db, null, character);

    // Old-version migration fixtures must restore the old table itself before
    // lowering the version. Current typed columns are deliberately not retained.
    internal static void RestoreLegacyLayout(BusinessConnection db)
    {
        var profiles = new List<(long Character, string Json)>();
        string? currencySummaryDefinition = null;
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT character_id,profile_json FROM character_profile_snapshots ORDER BY character_id;";
            using var reader = command.ExecuteReader();
            while (reader.Read()) profiles.Add((reader.GetInt64(0), reader.GetString(1)));
        }
        if (db.IsPostgres)
        {
            using var command = db.CreateCommand();
            command.CommandText = "SELECT pg_get_viewdef(to_regclass('character_currency_summary'),true);";
            currencySummaryDefinition = command.ExecuteScalar() as string;
        }
        using var tx = db.BeginTransaction();
        using var ddl = db.CreateCommand(); ddl.Transaction = tx;
        ddl.CommandText = (db.IsPostgres ? "DROP VIEW IF EXISTS character_currency_summary;\n" : "") + """
            DROP VIEW character_profile_snapshots;
            DROP TABLE character_quest_revive_points;
            DROP TABLE character_quest_disabled_missions;
            DROP TABLE character_adventure_road_nodes;
            DROP TABLE character_stat_points;
            DROP TABLE character_vitals;
            DROP TABLE character_progress;
            """;
        ddl.ExecuteNonQuery();
        ddl.CommandText = db.IsPostgres ? """
            CREATE TABLE character_progress(character_id BIGINT PRIMARY KEY REFERENCES characters(id),profile_json JSONB NOT NULL);
            """ : """
            CREATE TABLE character_progress(character_id INTEGER PRIMARY KEY REFERENCES characters(id),profile_json TEXT NOT NULL);
            """;
        ddl.ExecuteNonQuery();
        foreach (var profile in profiles)
        {
            using var insert = db.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = "INSERT INTO character_progress(character_id,profile_json) VALUES(@id,@json);";
            insert.Parameters.AddWithValue("@id", profile.Character); insert.Parameters.AddJson("@json", profile.Json);
            insert.ExecuteNonQuery();
        }
        if (currencySummaryDefinition is not null)
        {
            ddl.CommandText = "CREATE VIEW character_currency_summary AS " + currencySummaryDefinition;
            ddl.ExecuteNonQuery();
        }
        tx.Commit();
    }
}

internal static class CharacterProfilePersistenceTests
{
    internal static Task SqliteMigration()
    {
        using var directory = new SqliteTestDirectory("profile-persistence");
        var path = Path.Combine(directory.Path, "legacy22.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("normalized-profile"));
        var first = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("核心迁移一"), 4, []);
        var second = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("核心迁移二"), 8, []);
        var expected = CompleteProfile(4);
        new CharacterProgressStore(path).GetOrCreate(first);
        new CharacterProgressStore(path).GetOrCreate(second);
        using (var db = BusinessDatabase.Open(path))
        {
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            SetLegacy(db, first.Id, Json(expected, marker: true));
            var old = JsonNode.Parse(CharacterCurrencyStore.SerializeProfile(CharacterInitialProfile.Create(8)))!.AsObject();
            old.Remove(nameof(CharacterInitialProfile.CharacterStateFlags));
            old.Remove(nameof(CharacterInitialProfile.SecondaryClassMask));
            old.Remove(nameof(CharacterInitialProfile.StatPoints));
            old.Remove(nameof(CharacterInitialProfile.AdventureRoadNodes));
            old.Remove(nameof(CharacterInitialProfile.QuestRevivePoint));
            old.Remove(nameof(CharacterInitialProfile.HudPanelId));
            SetLegacy(db, second.Id, old.ToJsonString());
            Execute(db, "PRAGMA user_version=22;");
        }
        characters.Initialize(); characters.Initialize();
        var actual = new CharacterProgressStore(path).GetOrCreate(first);
        EqualCore(expected, actual);
        var defaults = new CharacterProgressStore(path).GetOrCreate(second);
        Require(defaults.CharacterStateFlags is null && defaults.QuestRevivePoint is null
            && defaults.SecondaryClassMask == 0 && defaults.StatPoints == new PlayerStatPoints()
            && defaults.AdventureRoadNodes.Count == 0 && defaults.HudPanelId == 1,
            "Legacy missing optional values changed their default/null semantics.");
        using (var db = BusinessDatabase.Open(path)) VerifyPhysical(db, first.Id, expected);
        using (var db = BusinessDatabase.Open(path))
            Expect<SqliteException>(() => SetLegacy(db, first.Id, "{\"CurrentHp\":17}"));
        using (var db = BusinessDatabase.Open(path))
        using (var tx = db.BeginTransaction())
        {
            CharacterProfilePersistence.Patch(db, tx, first.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.Experience)] = 0x80000000ffffffffUL,
                    [nameof(CharacterInitialProfile.CurrentHp)] = 17u, [nameof(CharacterInitialProfile.QuestRevivePoint)] = null });
            tx.Rollback();
        }
        EqualCore(expected, new CharacterProgressStore(path).GetOrCreate(first));
        VerifyMalformedRollback(Path.Combine(directory.Path, "malformed.db"));
        directory.Complete();
        return Task.CompletedTask;
    }

    internal static Task PostgresStores(BusinessDatabaseTarget target)
    {
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("normalized-pg-profile"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("PgCoreProfile"), 4, []);
        var progress = new CharacterProgressStore(target); progress.GetOrCreate(character);
        var expected = CompleteProfile(4);
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        using (var db = BusinessDatabase.Open(target))
        {
            Execute(db, $"INSERT INTO character_asset_state(character_id,asset_version) VALUES({character.Id},17) ON CONFLICT(character_id) DO NOTHING;");
            CharacterProfileTestSupport.WriteWithField(db, character.Id, expected,
                "FutureProfileField", new { status = "preserve" });
        }
        // Legacy layout replacement/DDL rollback is covered by the SQLite migration
        // fixture. Shared PG validates the installed typed layout without reverting it.
        EqualCore(expected, progress.GetOrCreate(character));
        using (var db = BusinessDatabase.Open(target)) VerifyPhysical(db, character.Id, expected);
        using (var db = BusinessDatabase.Open(target))
        {
            var version = Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};");
            Expect<PostgresDatabaseException>(() => SetLegacy(db, character.Id, "{\"CurrentHp\":17}"));
            CharacterProfileTestSupport.Patch(db, character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = 73u });
            Require(Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};") == version,
                "HP-only typed persistence invalidated the durable asset version.");
            Require(progress.GetOrCreate(character).CurrentHp == 73 && progress.GetOrCreate(character).Experience == expected.Experience,
                "Typed HP write overwrote growth or was not restored.");
            CharacterProfileTestSupport.Patch(db, character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.Experience)] = 123UL });
            Require(Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};") > version,
                "Typed growth mutation did not invalidate the asset snapshot.");
            using var tx = db.BeginTransaction();
            CharacterProfilePersistence.Patch(db, tx, character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = 0u,
                    [nameof(CharacterInitialProfile.StatPoints)] = new PlayerStatPoints(99, 99),
                    [nameof(CharacterInitialProfile.AdventureRoadNodes)] = new uint[] { 1, 2 } });
            tx.Rollback();
        }
        var reentry = new CharacterProgressStore(target).GetOrCreate(character);
        Require(reentry.CurrentHp == 73 && reentry.Experience == 123 && reentry.StatPoints == expected.StatPoints
            && reentry.AdventureRoadNodes.SequenceEqual(expected.AdventureRoadNodes), "PG rollback split normalized profile tables.");
        using (var db = BusinessDatabase.Open(target))
        {
            using var command = db.CreateCommand();
            command.CommandText = "SELECT profile_json->'FutureProfileField'->>'status' FROM character_progress WHERE character_id=@id;";
            command.Parameters.AddWithValue("@id", character.Id);
            Require((string?)command.ExecuteScalar() == "preserve", "PG normalized writes replaced unknown residual JSON.");
        }
        VerifyOwnerFencing(target, character, expected);
        return Task.CompletedTask;
    }

    private static void VerifyOwnerFencing(BusinessDatabaseTarget target, Character character, CharacterInitialProfile expected)
    {
        const string token = "normalized-profile-test-owner";
        using var db = BusinessDatabase.Open(target);
        Execute(db, $"UPDATE character_asset_state SET owner_token='{token}',owner_lease_until_utc_ms={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60000} WHERE character_id={character.Id};");
        var before = Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};");
        Expect<PostgresDatabaseException>(() => Execute(db, $"UPDATE characters SET class_id=8 WHERE id={character.Id};"));
        Expect<PostgresDatabaseException>(() => Execute(db, $"INSERT INTO character_adventure_road_nodes(character_id,node_id,ordinal) VALUES({character.Id},39,3);"));
        Require(Number(db, $"SELECT class_id FROM characters WHERE id={character.Id};") == 4
            && Number(db, $"SELECT count(*) FROM character_adventure_road_nodes WHERE character_id={character.Id};") == expected.AdventureRoadNodes.Count
            && Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};") == before,
            "Unauthorized class or collection writes escaped the durable owner lease.");
        using (var tx = db.BeginTransaction())
        {
            PostgresCharacterAssetPersistence.Authorize(db, tx, character.Id, token);
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "UPDATE characters SET class_id=8 WHERE id=@id;"; command.Parameters.AddWithValue("@id", character.Id);
            command.ExecuteNonQuery();
            CharacterProfilePersistence.Patch(db, tx, character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.SecondaryClassMask)] = 4u,
                    [nameof(CharacterInitialProfile.AdventureRoadNodes)] = new uint[] { 40, 31, 41, 39 } });
            tx.Commit();
        }
        Execute(db, $"UPDATE character_asset_state SET owner_token=NULL,owner_lease_until_utc_ms=0 WHERE character_id={character.Id};");
        var profile = new CharacterProgressStore(target).GetOrCreate(character with { ClassId = 8 });
        Require(profile.ClassMask == 8 && profile.SecondaryClassMask == 4 && profile.AdventureRoadNodes.SequenceEqual(new uint[] { 40, 31, 41, 39 })
            && Number(db, $"SELECT asset_version FROM character_asset_state WHERE character_id={character.Id};") > before,
            "Authorized class/collection transaction did not restore from normalized state or advance its version.");
    }

    internal static CharacterInitialProfile CompleteProfile(uint classMask)
        => CharacterInitialProfile.Create(classMask) with
        {
            Level = 123, Experience = ulong.MaxValue, CurrentHp = uint.MaxValue - 1, MaxHp = uint.MaxValue,
            SecondaryClassMask = 8, SecondaryClassUnlocked = true, CharacterStateFlags = uint.MaxValue,
            WeaponClassChangeReadyUtcMs = 9999999999999, PacketField176 = 3, HudPanelId = ushort.MaxValue,
            ActorFlags = uint.MaxValue, SurvivalGhostMode = ushort.MaxValue,
            StatPoints = new(17, 9, Damage: 3, Critical: 4, Speed: 5, Hp: 1, Defence: 2, Dodge: 3),
            AdventureRoadNodes = [40, 31, 41], QuestDisabledMissions = [3242, 1070, 3227],
            QuestRevivePoint = new(2, 11), DerivedField72 = 98765
        };

    internal static string Json(CharacterInitialProfile profile, bool marker)
    {
        var json = JsonNode.Parse(CharacterCurrencyStore.SerializeProfile(profile))!.AsObject();
        if (marker) json["FutureProfileField"] = new JsonObject { ["status"] = "preserve", ["nested"] = new JsonArray(1, 2, 3) };
        return json.ToJsonString();
    }

    internal static void EqualCore(CharacterInitialProfile expected, CharacterInitialProfile actual)
    {
        Require(actual.ClassMask == expected.ClassMask && actual.Level == expected.Level
            && actual.Experience == expected.Experience && actual.CurrentHp == expected.CurrentHp && actual.MaxHp == expected.MaxHp
            && actual.SecondaryClassMask == expected.SecondaryClassMask && actual.SecondaryClassUnlocked == expected.SecondaryClassUnlocked
            && actual.CharacterStateFlags == expected.CharacterStateFlags && actual.WeaponClassChangeReadyUtcMs == expected.WeaponClassChangeReadyUtcMs
            && actual.PacketField176 == expected.PacketField176 && actual.HudPanelId == expected.HudPanelId
            && actual.ActorFlags == expected.ActorFlags && actual.SurvivalGhostMode == expected.SurvivalGhostMode
            && actual.StatPoints == expected.StatPoints && actual.QuestRevivePoint == expected.QuestRevivePoint
            && actual.AdventureRoadNodes.SequenceEqual(expected.AdventureRoadNodes)
            && actual.QuestDisabledMissions.SequenceEqual(expected.QuestDisabledMissions) && actual.DerivedField72 == expected.DerivedField72,
            "Migration changed normalized core values, UInt64 width, collection order or residual snapshot values.");
    }

    private static void VerifyPhysical(BusinessConnection db, long character, CharacterInitialProfile expected)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT level,experience_low,experience_high,secondary_class_mask,character_state_flags,eudemon_stage,hud_panel_id,profile_json FROM character_progress WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", character);
        using (var reader = command.ExecuteReader())
        {
            Require(reader.Read() && reader.GetInt64(0) == expected.Level && reader.GetInt64(1) == uint.MaxValue
                && reader.GetInt64(2) == uint.MaxValue && reader.GetInt64(3) == expected.SecondaryClassMask
                && reader.GetInt64(4) == uint.MaxValue && reader.GetInt64(5) == 3 && reader.GetInt64(6) == ushort.MaxValue,
                "Core values were not stored as typed columns with complete unsigned widths.");
            var residual = JsonNode.Parse(reader.GetString(7))!.AsObject();
            string[] removed = ["ClassMask", "Level", "Experience", "CurrentHp", "MaxHp", "SecondaryClassMask",
                "SecondaryClassUnlocked", "CharacterStateFlags", "WeaponClassChangeReadyUtcMs", "PacketField176", "HudPanelId",
                "ActorFlags", "SurvivalGhostMode", "StatPoints", "AdventureRoadNodes", "QuestDisabledMissions", "QuestRevivePoint"];
            Require(removed.All(key => !residual.ContainsKey(key))
                && residual["FutureProfileField"]?["status"]?.GetValue<string>() == "preserve"
                && residual[nameof(CharacterInitialProfile.DerivedField72)]?.GetValue<uint>() == expected.DerivedField72,
                "Residual JSON retained a second core authority or discarded required snapshots/unknown extensions.");
        }
        Require(Number(db, $"SELECT current_hp FROM character_vitals WHERE character_id={character};") == expected.CurrentHp
            && Number(db, $"SELECT damage FROM character_stat_points WHERE character_id={character};") == 3,
            "Vitals or stat allocations did not move to their owned tables.");
    }

    private static void VerifyMalformedRollback(string path)
    {
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("invalid-profile"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("迁移拒绝"), 4, []);
        new CharacterProgressStore(path).GetOrCreate(character);
        var malformed = JsonNode.Parse(Json(CharacterInitialProfile.Create(4), marker: true))!.AsObject();
        malformed[nameof(CharacterInitialProfile.Experience)] = -1;
        using (var db = BusinessDatabase.Open(path))
        {
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            SetLegacy(db, character.Id, malformed.ToJsonString());
            Execute(db, "PRAGMA user_version=22;");
        }
        Expect<InvalidDataException>(characters.Initialize);
        using var check = BusinessDatabase.Open(path);
        Require(Number(check, "PRAGMA user_version;") == 22
            && Number(check, "SELECT count(*) FROM sqlite_master WHERE name='character_vitals';") == 0
            && Number(check, "SELECT count(*) FROM pragma_table_info('character_progress') WHERE name='level';") == 0,
            "Malformed legacy profile committed partial normalized DDL or a version bump.");
        using var read = check.CreateCommand(); read.CommandText = "SELECT profile_json FROM character_progress;";
        Require(JsonNode.DeepEquals(JsonNode.Parse((string)read.ExecuteScalar()!), malformed), "Rejected migration modified its legacy JSON.");
        SetLegacy(check, character.Id, Json(CharacterInitialProfile.Create(4), marker: true));
        characters.Initialize();
        Require(Number(check, "PRAGMA user_version;") == CharacterStore.SchemaVersion, "Corrected migration did not recover.");
    }

    private static void SetLegacy(BusinessConnection db, long character, string json)
    {
        using var command = db.CreateCommand();
        command.CommandText = "UPDATE character_progress SET profile_json=@json WHERE character_id=@id;";
        command.Parameters.AddJson("@json", json); command.Parameters.AddWithValue("@id", character); command.ExecuteNonQuery();
    }
    private static void Execute(BusinessConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static long Number(BusinessConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; return Convert.ToInt64(command.ExecuteScalar()); }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
