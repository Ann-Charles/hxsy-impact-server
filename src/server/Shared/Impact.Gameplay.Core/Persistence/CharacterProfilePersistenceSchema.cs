using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

internal static class CharacterProfilePersistenceSchema
{
    internal static void Migrate(BusinessConnection db, BusinessTransaction tx)
    {
        Postgres.PostgresCostumeSchema.Create(db, tx);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT p.character_id,c.class_id,p.profile_json FROM character_progress p LEFT JOIN characters c ON c.id=p.character_id ORDER BY p.character_id;";
        var profiles = new List<(long Id, CharacterInitialProfile Profile, JsonObject Raw)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                try
                {
                    var raw = JsonNode.Parse(reader.GetString(2)) as JsonObject
                        ?? throw new InvalidDataException("Profile JSON must be an object.");
                    if (reader.IsDBNull(1)) throw new InvalidDataException("Character row is missing.");
                    var classMask = checked((uint)reader.GetInt64(1));
                    var hydration = (JsonObject)raw.DeepClone();
                    if (!hydration.ContainsKey("ClassMask")) hydration["ClassMask"] = classMask;
                    var profile = hydration.Deserialize<CharacterInitialProfile>() ?? throw new InvalidDataException("Profile JSON is null.");
                    if (raw.ContainsKey("ClassMask") && profile.ClassMask != classMask)
                        throw new InvalidDataException("ClassMask differs from characters.class_id.");
                    CharacterProfilePersistence.Validate(id, profile);
                    profiles.Add((id, profile, raw));
                }
                catch (Exception error) when (error is JsonException or InvalidDataException or OverflowException)
                { throw new InvalidDataException($"Character {id} core profile migration failed: {error.Message}", error); }
            }
        if (db.IsPostgres)
        {
            using var stream = typeof(CharacterProfilePersistenceSchema).Assembly.GetManifestResourceStream(
                "Impact.Server.Persistence.Postgres.Schema.character-profile-v23.sql")
                ?? throw new InvalidDataException("PG character profile schema resource is missing.");
            using var text = new StreamReader(stream); command.CommandText = text.ReadToEnd();
        }
        else command.CommandText = SqliteStructure;
        command.ExecuteNonQuery();
        // Migration is administrative, never a gameplay save. Disable only during this transaction.
        if (db.IsPostgres) { command.CommandText = "ALTER TABLE character_progress DISABLE TRIGGER USER;"; command.ExecuteNonQuery(); }
        foreach (var (id, profile, raw) in profiles)
        {
            command.CommandText = "DELETE FROM character_progress WHERE character_id=@id;";
            command.Parameters.AddWithValue("@id", id); command.ExecuteNonQuery(); command.Parameters.Clear();
            CharacterProfilePersistence.Insert(db, tx, id, profile, raw);
        }
        if (db.IsPostgres)
        {
            command.CommandText = "ALTER TABLE character_progress ENABLE TRIGGER USER; ALTER TABLE character_progress ADD CONSTRAINT character_progress_residual_only CHECK(jsonb_typeof(profile_json)='object' AND NOT (profile_json ?| ARRAY[" +
                string.Join(',', CharacterProfilePersistence.CoreFields.Select(k => "'" + k + "'")) + "]));";
        }
        else
        {
            var condition = "json_type(NEW.profile_json)<>'object' OR " + string.Join(" OR ",
                CharacterProfilePersistence.CoreFields.Select(k => $"json_type(NEW.profile_json,'$.{k}') IS NOT NULL"));
            command.CommandText = $"""
                CREATE TRIGGER character_progress_residual_insert BEFORE INSERT ON character_progress WHEN {condition}
                BEGIN SELECT RAISE(ABORT,'character-profile-core-fields-require-typed-storage'); END;
                CREATE TRIGGER character_progress_residual_update BEFORE UPDATE OF profile_json ON character_progress WHEN {condition}
                BEGIN SELECT RAISE(ABORT,'character-profile-core-fields-require-typed-storage'); END;
                """;
        }
        command.ExecuteNonQuery();
        PostgresCostumeSchema.HydrateProfileView(db, tx);
        VerifyProfiles(db, tx, profiles.ToDictionary(row => row.Id, row => (row.Profile, Residual(row.Raw))));
    }

    // Only this module's rows are examined. Migration supplies pre-change values for
    // an exact semantic comparison before committing any DDL or the version marker.
    internal static int VerifyProfiles(BusinessConnection db, BusinessTransaction tx,
        IReadOnlyDictionary<long, (CharacterInitialProfile Profile, JsonObject Residual)>? expected = null)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT p.character_id,p.profile_json,s.profile_json FROM character_progress p
            LEFT JOIN character_profile_snapshots s ON s.character_id=p.character_id ORDER BY p.character_id;
            """;
        var count = 0;
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                try
                {
                    if (reader.IsDBNull(2)) throw new InvalidDataException("Normalized vitals/stat points/character row is missing.");
                    var residual = JsonNode.Parse(reader.GetString(1)) as JsonObject
                        ?? throw new InvalidDataException("Residual profile JSON must be an object.");
                    if (CharacterProfilePersistence.CoreFields.Any(residual.ContainsKey))
                        throw new InvalidDataException("Residual profile JSON contains a typed core field.");
                    var actual = JsonSerializer.Deserialize<CharacterInitialProfile>(reader.GetString(2))
                        ?? throw new InvalidDataException("Normalized profile projection is null.");
                    CharacterProfilePersistence.Validate(id, actual);
                    if (expected is not null)
                    {
                        if (!expected.TryGetValue(id, out var before)) throw new InvalidDataException("Unexpected normalized profile row.");
                        if (Canonical(Core(before.Profile)) != Canonical(Core(actual)))
                            throw new InvalidDataException("Normalized core fields differ from the original profile.");
                        if (Canonical(before.Residual) != Canonical(residual))
                            throw new InvalidDataException("Residual profile JSON differs from the original metadata.");
                    }
                    count = checked(count + 1);
                }
                catch (Exception error) when (error is JsonException or InvalidDataException or OverflowException)
                { throw new InvalidDataException($"Character {id} normalized profile verification failed: {error.Message}", error); }
            }
        if (expected is not null && count != expected.Count)
            throw new InvalidDataException("Normalized profile row count differs from the original migration input.");
        return count;
    }

    private static JsonObject Residual(JsonObject original)
    {
        var result = (JsonObject)original.DeepClone();
        foreach (var key in CharacterProfilePersistence.CoreFields) result.Remove(key);
        return result;
    }

    private static JsonObject Core(CharacterInitialProfile profile)
    {
        var wire = JsonSerializer.SerializeToNode(profile)!.AsObject(); var result = new JsonObject();
        foreach (var key in CharacterProfilePersistence.CoreFields.Where(key => key is not "ExtendedProperties" and not "GuildMemberCurrency"))
            result[key] = wire[key]?.DeepClone();
        return result;
    }

    private static string Canonical(JsonObject value)
    {
        using var document = JsonDocument.Parse(value.ToJsonString());
        return PostgresRuntimeMigrator.CanonicalJson(document.RootElement);
    }

    private const string SqliteStructure = """
        ALTER TABLE character_progress ADD COLUMN level INTEGER NOT NULL DEFAULT 1 CHECK(level BETWEEN 1 AND 65535);
        ALTER TABLE character_progress ADD COLUMN experience_low INTEGER NOT NULL DEFAULT 0 CHECK(experience_low BETWEEN 0 AND 4294967295);
        ALTER TABLE character_progress ADD COLUMN experience_high INTEGER NOT NULL DEFAULT 0 CHECK(experience_high BETWEEN 0 AND 4294967295);
        ALTER TABLE character_progress ADD COLUMN secondary_class_mask INTEGER NOT NULL DEFAULT 0 CHECK(secondary_class_mask=0 OR (secondary_class_mask BETWEEN 1 AND 1048576 AND (secondary_class_mask & (secondary_class_mask-1))=0));
        ALTER TABLE character_progress ADD COLUMN secondary_class_unlocked INTEGER NOT NULL DEFAULT 0 CHECK(secondary_class_unlocked IN(0,1));
        ALTER TABLE character_progress ADD COLUMN character_state_flags INTEGER CHECK(character_state_flags BETWEEN 0 AND 4294967295);
        ALTER TABLE character_progress ADD COLUMN weapon_class_change_ready_utc_ms INTEGER NOT NULL DEFAULT 0 CHECK(weapon_class_change_ready_utc_ms>=0);
        ALTER TABLE character_progress ADD COLUMN eudemon_stage INTEGER NOT NULL DEFAULT -1 CHECK(eudemon_stage BETWEEN -1 AND 4);
        ALTER TABLE character_progress ADD COLUMN hud_panel_id INTEGER NOT NULL DEFAULT 1 CHECK(hud_panel_id BETWEEN 0 AND 65535);
        CREATE TABLE character_vitals(
            character_id INTEGER PRIMARY KEY REFERENCES characters(id),
            current_hp INTEGER NOT NULL CHECK(current_hp BETWEEN 0 AND 4294967295),
            max_hp INTEGER NOT NULL CHECK(max_hp BETWEEN 0 AND 4294967295),
            actor_flags INTEGER NOT NULL CHECK(actor_flags BETWEEN 0 AND 4294967295),
            survival_ghost_mode INTEGER NOT NULL CHECK(survival_ghost_mode BETWEEN 0 AND 65535));
        CREATE TABLE character_stat_points(
            character_id INTEGER PRIMARY KEY REFERENCES characters(id),
            earned_attack INTEGER NOT NULL CHECK(earned_attack BETWEEN 0 AND 32767),
            earned_defence INTEGER NOT NULL CHECK(earned_defence BETWEEN 0 AND 32767),
            damage INTEGER NOT NULL CHECK(damage BETWEEN 0 AND 99),
            critical INTEGER NOT NULL CHECK(critical BETWEEN 0 AND 99),
            speed INTEGER NOT NULL CHECK(speed BETWEEN 0 AND 99),
            hp INTEGER NOT NULL CHECK(hp BETWEEN 0 AND 99),
            defence INTEGER NOT NULL CHECK(defence BETWEEN 0 AND 99),
            dodge INTEGER NOT NULL CHECK(dodge BETWEEN 0 AND 99),
            CHECK(damage+critical+speed<=earned_attack), CHECK(hp+defence+dodge<=earned_defence));
        CREATE TABLE character_adventure_road_nodes(
            character_id INTEGER NOT NULL REFERENCES characters(id),
            node_id INTEGER NOT NULL CHECK(node_id BETWEEN 0 AND 4294967295),
            ordinal INTEGER NOT NULL CHECK(ordinal>=0), PRIMARY KEY(character_id,node_id), UNIQUE(character_id,ordinal));
        CREATE TABLE character_quest_disabled_missions(
            character_id INTEGER NOT NULL REFERENCES characters(id),
            mission_id INTEGER NOT NULL CHECK(mission_id BETWEEN 0 AND 4294967295),
            ordinal INTEGER NOT NULL CHECK(ordinal>=0), PRIMARY KEY(character_id,mission_id), UNIQUE(character_id,ordinal));
        CREATE TABLE character_quest_revive_points(
            character_id INTEGER PRIMARY KEY REFERENCES characters(id),
            map_client_id INTEGER NOT NULL CHECK(map_client_id BETWEEN 0 AND 4294967295),
            node_id INTEGER NOT NULL CHECK(node_id BETWEEN 0 AND 4294967295));
        CREATE VIEW character_profile_snapshots AS
        SELECT p.character_id,json_set(p.profile_json,
            '$.ClassMask',c.class_id,'$.Level',p.level,
            '$.Experience',json(CASE WHEN p.experience_high=0 THEN CAST(p.experience_low AS TEXT)
                ELSE printf('%lld%09lld',p.experience_high*4+(p.experience_high*294967296+p.experience_low)/1000000000,
                    (p.experience_high*294967296+p.experience_low)%1000000000) END),
            '$.CurrentHp',v.current_hp,'$.MaxHp',v.max_hp,'$.ActorFlags',v.actor_flags,'$.SurvivalGhostMode',v.survival_ghost_mode,
            '$.SecondaryClassMask',p.secondary_class_mask,'$.SecondaryClassUnlocked',json(CASE WHEN p.secondary_class_unlocked=1 THEN 'true' ELSE 'false' END),
            '$.CharacterStateFlags',p.character_state_flags,'$.WeaponClassChangeReadyUtcMs',p.weapon_class_change_ready_utc_ms,
            '$.PacketField176',CASE WHEN p.eudemon_stage=-1 THEN 65535 ELSE p.eudemon_stage END,'$.HudPanelId',p.hud_panel_id,
            '$.StatPoints',json_object('EarnedAttack',s.earned_attack,'EarnedDefence',s.earned_defence,'Damage',s.damage,'Critical',s.critical,
                'Speed',s.speed,'Hp',s.hp,'Defence',s.defence,'Dodge',s.dodge),
            '$.AdventureRoadNodes',json(COALESCE((SELECT json_group_array(node_id) FROM
                (SELECT node_id FROM character_adventure_road_nodes WHERE character_id=p.character_id ORDER BY ordinal)),'[]')),
            '$.QuestDisabledMissions',json(COALESCE((SELECT json_group_array(mission_id) FROM
                (SELECT mission_id FROM character_quest_disabled_missions WHERE character_id=p.character_id ORDER BY ordinal)),'[]')),
            '$.QuestRevivePoint',json((SELECT json_object('MapClientId',r.map_client_id,'NodeId',r.node_id)
                FROM character_quest_revive_points r WHERE r.character_id=p.character_id))) AS profile_json
        FROM character_progress p JOIN characters c ON c.id=p.character_id
        JOIN character_vitals v ON v.character_id=p.character_id JOIN character_stat_points s ON s.character_id=p.character_id;
        """;
}
