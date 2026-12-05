using System.Text.Json;

namespace Impact.Server.Persistence.Postgres;

public static partial class PostgresRuntimeSchema
{
    public const int Version = 1;
    public static void InitializeEmpty(BusinessDatabaseTarget target, bool mall = false)
    {
        if (!target.IsPostgres) throw new ArgumentException("Native PG schema requires a PG target.");
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        CreateEmptySchema(db, tx, target.Schema!, mall);
        tx.Commit();
    }

    private static void CreateEmptySchema(BusinessConnection db, BusinessTransaction tx, string schema, bool mall)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        // Exact new schema only: no IF NOT EXISTS, DROP, truncation or startup auto-upgrade.
        command.CommandText = $"CREATE SCHEMA \"{schema}\"; SET LOCAL search_path TO \"{schema}\",pg_catalog;";
        command.ExecuteNonQuery();
        using var stream = typeof(PostgresRuntimeSchema).Assembly.GetManifestResourceStream(
            $"Impact.Server.Persistence.Postgres.Schema.{(mall ? "mall" : "business")}-v1.sql")
            ?? throw new InvalidDataException("Native PG schema resource is missing.");
        using var reader = new StreamReader(stream);
        command.CommandText = reader.ReadToEnd(); command.ExecuteNonQuery();
        PostgresMallLimitSchema.InstallCompatibility(db, tx, mall);
        if (!mall)
        {
            CharacterProfilePersistenceSchema.Migrate(db, tx);
            PostgresHealthCheckpointSchema.Create(db, tx);
            PostgresCostumeSchema.Create(db, tx);
            PostgresItemLifetimeSchema.Create(db, tx);
        }
        command.CommandText = """
            CREATE TABLE runtime_migration(singleton bigint PRIMARY KEY CHECK(singleton=1),
                schema_version bigint NOT NULL, source_schema_version bigint NOT NULL,
                status text NOT NULL CHECK(status IN('empty','ready')), source_sha256 text,
                migrated_at timestamptz);
            INSERT INTO runtime_migration(singleton,schema_version,source_schema_version,status) VALUES(1,1,@source,'empty');
            """;
        command.Parameters.AddWithValue("@source", mall ? 0 : BusinessDatabase.SchemaVersion);
        command.ExecuteNonQuery();
        PostgresSchemaComments.Install(db, tx, schema, mall);
    }

    public static void RequireReady(BusinessDatabaseTarget target, bool mall = false)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = "SELECT schema_version,source_schema_version,status FROM runtime_migration WHERE singleton=1;";
        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.GetInt32(0) != Version || reader.GetInt32(1) != (mall ? 0 : BusinessDatabase.SchemaVersion) || reader.GetString(2) != "ready")
            throw new InvalidDataException("PG runtime schema is not a verified, ready migration target.");
    }

    // Explicit stopped-writer upgrade; never called by game startup. DDL, data and marker commit together.
    public static void UpgradeCharacterProfiles(BusinessDatabaseTarget target, string? backupPath = null)
    {
        if (!target.IsPostgres) throw new ArgumentException("Character profile PG upgrade requires a PG target.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':character-profiles:' || current_schema(),0));";
        command.ExecuteNonQuery();
        command.CommandText = "SELECT schema_version,source_schema_version,status FROM runtime_migration WHERE singleton=1 FOR UPDATE;";
        var sourceVersion = 0;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() || reader.GetInt32(0) != Version || reader.GetString(2) != "ready")
                throw new InvalidDataException("PG character profile upgrade requires a ready schema1 target.");
            sourceVersion = reader.GetInt32(1);
            if (sourceVersion != BusinessDatabase.SchemaVersion && sourceVersion is not (22 or 23 or 24))
                throw new InvalidDataException($"PG runtime upgrade has no explicit migration from source schema{sourceVersion}.");
        }
        if (sourceVersion == BusinessDatabase.SchemaVersion) { tx.Commit(); return; }
        command.CommandText = "LOCK TABLE characters,character_progress IN ACCESS EXCLUSIVE MODE;"; command.ExecuteNonQuery();
        command.CommandText = "SELECT CASE WHEN to_regclass('character_asset_state') IS NULL THEN 0 ELSE 1 END;";
        var hasAssets = Convert.ToInt64(command.ExecuteScalar()) == 1;
        if (hasAssets)
        {
            command.CommandText = "LOCK TABLE character_asset_state IN SHARE ROW EXCLUSIVE MODE;"; command.ExecuteNonQuery();
            command.CommandText = "SELECT character_id FROM character_asset_state WHERE owner_token IS NOT NULL AND owner_lease_until_utc_ms>(extract(epoch FROM clock_timestamp())*1000)::bigint LIMIT 1;";
            if (command.ExecuteScalar() is { } active)
                throw new InvalidDataException($"Character {active} has an active game owner; stop writers before upgrading profiles.");
        }
        if (sourceVersion == 22)
        {
            if (backupPath is not null) BackupLegacyProfiles(db, tx, target.Schema!, backupPath);
            CharacterProfilePersistenceSchema.Migrate(db, tx);
        }
        else if (backupPath is not null)
            throw new InvalidDataException("Legacy profile export only applies to the explicit schema22 normalization.");
        if (hasAssets) PostgresCharacterAssetSchema.Install(db, tx, target.Schema!);
        command.CommandText = "UPDATE runtime_migration SET source_schema_version=@version,migrated_at=CURRENT_TIMESTAMP WHERE singleton=1 AND source_schema_version=@previous;";
        command.Parameters.AddWithValue("@version", BusinessDatabase.SchemaVersion);
        command.Parameters.AddWithValue("@previous", sourceVersion);
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("PG profile schema marker changed unexpectedly.");
        PostgresSchemaComments.Install(db, tx, target.Schema!);
        tx.Commit();
    }

    // Permanent narrow verification for the selected development/runtime target.
    // It creates no schema, fixtures or files and examines only normalized character profiles.
    public static int VerifyCharacterProfiles(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Character profile verification requires a PG target.");
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(readOnly: true);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT schema_version,source_schema_version,status FROM runtime_migration WHERE singleton=1;";
        using (var reader = command.ExecuteReader())
            if (!reader.Read() || reader.GetInt32(0) != Version || reader.GetInt32(1) != BusinessDatabase.SchemaVersion || reader.GetString(2) != "ready")
                throw new InvalidDataException("PG character profile verification requires a ready source schema23 target.");
        VerifyProfileShape(db, tx);
        command.CommandText = """
            SELECT (SELECT count(*) FROM character_progress),(SELECT count(*) FROM character_vitals),
                (SELECT count(*) FROM character_stat_points),(SELECT count(*) FROM character_profile_snapshots),
                (SELECT count(*) FROM character_adventure_road_nodes n LEFT JOIN character_progress p ON p.character_id=n.character_id WHERE p.character_id IS NULL),
                (SELECT count(*) FROM character_quest_disabled_missions n LEFT JOIN character_progress p ON p.character_id=n.character_id WHERE p.character_id IS NULL),
                (SELECT count(*) FROM character_quest_revive_points n LEFT JOIN character_progress p ON p.character_id=n.character_id WHERE p.character_id IS NULL);
            """;
        long profiles;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidDataException("PG normalized profile row counts are unavailable.");
            profiles = reader.GetInt64(0);
            if (reader.GetInt64(1) != profiles || reader.GetInt64(2) != profiles || reader.GetInt64(3) != profiles
                || reader.GetInt64(4) != 0 || reader.GetInt64(5) != 0 || reader.GetInt64(6) != 0)
                throw new InvalidDataException("PG normalized profile tables have missing or orphaned rows.");
        }
        var validated = CharacterProfilePersistenceSchema.VerifyProfiles(db, tx);
        if (validated != profiles) throw new InvalidDataException("PG normalized profile verification count changed within its snapshot.");
        tx.Commit(); return validated;
    }

    private static void VerifyProfileShape(BusinessConnection db, BusinessTransaction tx)
    {
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["character_progress"] = ["character_id",
                "profile_json",
                "level",
                "experience_low",
                "experience_high",
                "secondary_class_mask",
                "secondary_class_unlocked",
                "character_state_flags",
                "weapon_class_change_ready_utc_ms",
                "eudemon_stage",
                "hud_panel_id"],
            ["character_vitals"] = ["character_id", "current_hp", "max_hp", "actor_flags", "survival_ghost_mode"],
            ["character_stat_points"] = ["character_id", "earned_attack", "earned_defence", "damage", "critical", "speed", "hp", "defence", "dodge"],
            ["character_adventure_road_nodes"] = ["character_id", "node_id", "ordinal"],
            ["character_quest_disabled_missions"] = ["character_id", "mission_id", "ordinal"],
            ["character_quest_revive_points"] = ["character_id", "map_client_id", "node_id"],
            ["character_profile_snapshots"] = ["character_id", "profile_json"]
        };
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT table_name,column_name,data_type,is_nullable FROM information_schema.columns WHERE table_schema=current_schema() AND table_name IN(" +
            string.Join(',', expected.Keys.Select(name => "'" + name + "'")) + ");";
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var table = reader.GetString(0); var column = reader.GetString(1);
                if (!expected[table].Contains(column) || reader.GetString(2) != (column == "profile_json" ? "jsonb" : "bigint")
                    || table != "character_profile_snapshots" && reader.GetString(3) != (column == "character_state_flags" ? "YES" : "NO"))
                    throw new InvalidDataException($"PG normalized profile column differs: {table}.{column}.");
                if (!found.TryGetValue(table, out var columns)) found.Add(table, columns = new(StringComparer.Ordinal));
                columns.Add(column);
            }
        foreach (var (table, columns) in expected)
            if (!found.TryGetValue(table, out var actual) || !actual.SetEquals(columns))
                throw new InvalidDataException($"PG normalized profile structure is incomplete: {table}.");
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid=to_regclass('character_progress')
                AND conname='character_progress_residual_only' AND convalidated)
                AND EXISTS(SELECT 1 FROM information_schema.views WHERE table_schema=current_schema()
                    AND table_name='character_profile_snapshots' AND is_updatable='NO');
            """;
        if (Convert.ToInt64(command.ExecuteScalar()) != 1)
            throw new InvalidDataException("PG normalized profiles require a validated residual-only constraint and read-only hydration view.");
    }

    private static void BackupLegacyProfiles(BusinessConnection db, BusinessTransaction tx, string schema, string backupPath)
    {
        var absolute = Path.GetFullPath(backupPath); var work = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "work"));
        if (!absolute.StartsWith(work + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Raw character profile backups must be saved within this workspace's ignored work directory.", nameof(backupPath));
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        using var file = new FileStream(absolute, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject(); writer.WriteString("schema", schema); writer.WriteNumber("sourceSchemaVersion", 22);
            writer.WriteString("createdUtc", DateTimeOffset.UtcNow); writer.WriteStartArray("profiles");
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "SELECT p.character_id,c.class_id,p.profile_json FROM character_progress p JOIN characters c ON c.id=p.character_id ORDER BY p.character_id;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                writer.WriteStartObject(); writer.WriteNumber("character_id", reader.GetInt64(0)); writer.WriteNumber("class_id", reader.GetInt64(1));
                writer.WritePropertyName("profile_json"); writer.WriteRawValue(reader.GetString(2)); writer.WriteEndObject();
            }
            writer.WriteEndArray(); writer.WriteEndObject(); writer.Flush();
        }
        file.Flush(flushToDisk: true);
    }
}
