using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class BusinessDatabaseMigrationTests
{
    public static void Run()
    {
        using var directory = new SqliteTestDirectory("business-migration-tests");
        VerifyUpgrade(Path.Combine(directory.Path, "schema11.db"));
        VerifyRollback(Path.Combine(directory.Path, "rollback.db"));
        VerifySceneBuffUpgrade(Path.Combine(directory.Path, "schema18.db"));
        VerifyItemEffectUpgrade(Path.Combine(directory.Path, "schema19.db"));
        directory.Complete();
    }

    private static void VerifyItemEffectUpgrade(string path)
    {
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("item-effect-migration");
        var character = characters.Create(account, 0, "效果迁移", 4, [1]);
        using (var db = Open(path))
        {
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            Execute(db, MigrationTestSupport.DropRuntimeConfigurationSql + $"DROP TABLE character_scene_transfers; ALTER TABLE character_scene_buffs DROP COLUMN stack; ALTER TABLE character_scene_buffs DROP COLUMN restore_without_once; INSERT INTO character_scene_buffs VALUES({character.Id},45134,2,9999999999999); PRAGMA user_version=19;");
        }
        SqliteConnection.ClearAllPools(); // Discard cached current-schema connections after the synthetic downgrade.
        characters.Initialize(); characters.Initialize();
        using var upgraded = Open(path);
        Require(Number(upgraded, "SELECT stack FROM character_scene_buffs;") == 1
            && Number(upgraded, "SELECT restore_without_once FROM character_scene_buffs;") == 0
            && Number(upgraded, "SELECT expires_utc_ms FROM character_scene_buffs;") == 9999999999999,
            "Schema19 effect migration lost the deadline or confused historical scene buffs with item Once restoration.");
    }

    private static void VerifySceneBuffUpgrade(string path)
    {
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("scene-migration");
        var character = characters.Create(account, 0, "迁移事件", 4, [1]);
        using (var db = Open(path))
        {
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            Execute(db, MigrationTestSupport.DropRuntimeConfigurationSql + $"DROP TABLE character_scene_transfers; DROP TABLE character_scene_buffs; INSERT INTO character_item_scene_events(character_id,item_id,map_id,event_id) VALUES({character.Id},30300,2,1); PRAGMA user_version=18;");
        }
        characters.Initialize(); characters.Initialize();
        using var upgraded = Open(path);
        Require(Number(upgraded, "SELECT count(*) FROM character_item_scene_events WHERE completed=0;") == 1
            && Number(upgraded, "SELECT count(*) FROM character_scene_buffs;") == 0
            && Number(upgraded, "PRAGMA user_version;") == CharacterStore.SchemaVersion,
            "Schema18 migration lost a consumed item's pending event or was not idempotent.");
    }

    private static void VerifyUpgrade(string path)
    {
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("schema11-owner");
        var character = characters.Create(account, 0, "迁移保留", 4, [1, 7, 3]);
        using (var connection = Open(path))
        {
            MigrationTestSupport.RemoveModulesAfterVersion11(connection);
            Execute(connection, $$"""
                INSERT INTO character_progress(character_id,profile_json) VALUES({{character.Id}},'{{LegacyProfile()}}');
                INSERT INTO character_quests(character_id,mission_id,status,revision) VALUES({{character.Id}},3234,3,7);
                PRAGMA user_version=11;
                """);
        }
        characters.Initialize();
        characters.Initialize();
        var restored = characters.List(account).Single();
        Require(restored.Id == character.Id && restored.Name == character.Name
            && restored.ClassId == character.ClassId && restored.AccountId == account
            && restored.Appearance.AsSpan().SequenceEqual(character.Appearance), "Schema12 changed the character.");
        using var upgraded = Open(path);
        Require(Number(upgraded, "PRAGMA user_version;") == CharacterStore.SchemaVersion,
            "Module migrations did not reach the current schema.");
        Require(Number(upgraded, $"SELECT json_extract(profile_json,'$.hp') FROM character_progress WHERE character_id={character.Id};") == 37
            && Number(upgraded, $"SELECT revision FROM character_quests WHERE character_id={character.Id} AND mission_id=3234;") == 7
            && Number(upgraded, $"SELECT status FROM character_quests WHERE character_id={character.Id} AND mission_id=3234;") == 3,
            "Schema12 changed existing profile or quest state.");
        Execute(upgraded, $"INSERT INTO character_quest_objectives VALUES({character.Id},3234,0,2);");
        Expect<SqliteException>(() => Execute(upgraded, $"INSERT INTO character_quest_objectives VALUES({character.Id},9999,0,1);"));
        Expect<SqliteException>(() => Execute(upgraded, $"INSERT INTO character_quest_objectives VALUES({character.Id},3234,1,-1);"));
        var receipt = $"INSERT INTO character_quest_event_receipts VALUES({character.Id},0,'0123456789abcdef0123456789abcdef',40325);";
        Execute(upgraded, receipt);
        Expect<SqliteException>(() => Execute(upgraded, receipt));
        Execute(upgraded, $"DELETE FROM character_quests WHERE character_id={character.Id} AND mission_id=3234;");
        Require(Number(upgraded, "SELECT count(*) FROM character_quest_objectives;") == 0
            && Number(upgraded, "SELECT count(*) FROM character_quest_event_receipts;") == 1,
            "Quest removal did not cascade objectives or incorrectly removed the event receipt.");
        using var check = upgraded.CreateCommand();
        check.CommandText = "PRAGMA foreign_key_check;";
        using var reader = check.ExecuteReader();
        Require(!reader.Read(), "Migrated business database has broken foreign keys.");
    }

    private static void VerifyRollback(string path)
    {
        var characters = new CharacterStore(path);
        characters.Initialize();
        using (var connection = Open(path))
        {
            MigrationTestSupport.RemoveModulesAfterVersion11(connection);
            Execute(connection, """
                PRAGMA user_version=11;
                CREATE TABLE character_quest_event_receipts(marker TEXT);
                INSERT INTO character_quest_event_receipts VALUES('preserved');
                """);
        }
        Expect<SqliteException>(characters.Initialize);
        using (var connection = Open(path))
        {
            Require(Number(connection, "PRAGMA user_version;") == 11
                && Number(connection, "SELECT count(*) FROM sqlite_master WHERE name='character_quest_objectives';") == 0
                && Text(connection, "SELECT marker FROM character_quest_event_receipts;") == "preserved",
                "Failed schema12 migration committed partial DDL, version or changed the conflicting table.");
            Execute(connection, "DROP TABLE character_quest_event_receipts;");
        }
        characters.Initialize();
        using var recovered = Open(path);
        Require(Number(recovered, "PRAGMA user_version;") == CharacterStore.SchemaVersion, "Corrected migration could not recover.");
        Execute(recovered, $"PRAGMA user_version={CharacterStore.SchemaVersion + 1};");
        Expect<InvalidDataException>(characters.Initialize);
        Require(Number(recovered, "PRAGMA user_version;") == CharacterStore.SchemaVersion + 1, "Future schema rejection downgraded the database.");
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    private static string LegacyProfile()
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(CharacterInitialProfile.Create(4)))!.AsObject();
        json["hp"] = 37;
        return json.ToJsonString();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Number(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static string? Text(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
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
