using System.Collections.Frozen;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

// Operator policy lives in the business database, independently of immutable client resources.
public sealed class StrengtheningConfiguration : IAsyncDisposable
{
    private readonly BusinessDatabaseTarget databasePath;
    private readonly ConfigurationSnapshot<StrengtheningPolicy>? snapshot;
    private readonly ServerRuntimeConfiguration? shared;
    public StrengtheningPolicy Current => shared?.Current.Strengthening ?? snapshot!.Current;

    public StrengtheningConfiguration(ServerRuntimeConfiguration shared)
    {
        this.shared = shared;
        databasePath = shared.DatabasePath;
    }

    public StrengtheningConfiguration(BusinessDatabaseTarget databasePath, bool startPolling = false, Action<string>? log = null)
    {
        this.databasePath = databasePath;
        snapshot = new(previous => Load(previous?.Revision), startPolling, log);
    }

    public bool Reload()
    {
        return shared?.Reload() ?? snapshot!.Reload();
    }

    private StrengtheningPolicy? Load(long? previous)
    {
        if (databasePath.Archive is { } archive)
        {
            var policy = archive.Invoke<ServerConfigurationSnapshot>(ArchiveBusinessOperation.RuntimeConfigurationRead, new { }).Strengthening;
            return policy.Revision == previous ? null : policy;
        }
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        var result = Load(connection, transaction, previous);
        transaction.Commit();
        return result;
    }

    internal static StrengtheningPolicy? Load(BusinessConnection connection, BusinessTransaction transaction, long? previous = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT revision FROM strengthening_config_revision WHERE id=1;";
        var revision = Convert.ToInt64(command.ExecuteScalar() ?? throw new InvalidDataException("Missing strengthening revision."));
        if (revision == previous) return null;
        command.CommandText = "SELECT enabled,maximum_level,maximum_batch,initial_gold,bind_flag FROM strengthening_settings WHERE id=1;";
        bool enabled;
        int maximum, batch;
        long initial;
        byte bind;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidDataException("Missing strengthening settings.");
            enabled = reader.GetInt32(0) == 1;
            maximum = reader.GetInt32(1);
            batch = reader.GetInt32(2);
            initial = reader.GetInt64(3);
            bind = checked((byte)reader.GetInt32(4));
        }
        command.CommandText = "SELECT target_level,success_basis_points,potential_gain,potential_threshold,gold_cost,multiplier_basis_points FROM strengthening_levels ORDER BY target_level;";
        var levels = new Dictionary<int, StrengthLevelRule>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var rule = new StrengthLevelRule(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2),
                    reader.GetInt32(3), reader.GetInt64(4), reader.GetInt32(5));
                if (rule.TargetLevel is < 1 or > 30 || rule.SuccessBasisPoints is < 0 or > 10000 ||
                    rule.PotentialThreshold is < 1 or > 32767 || rule.PotentialGain < 1 ||
                    rule.PotentialGain > rule.PotentialThreshold || rule.GoldCost is < 0 or > int.MaxValue ||
                    rule.MultiplierBasisPoints is < 10000 or > 25500 || rule.MultiplierBasisPoints % 100 != 0 || !levels.TryAdd(rule.TargetLevel, rule))
                    throw new InvalidDataException("Invalid strengthening level row.");
            }
        if (maximum is < 1 or > 30 || batch is < 1 or > 1000 || initial is < 0 or > int.MaxValue || bind != 0x10 ||
            Enumerable.Range(1, maximum).Any(level => !levels.ContainsKey(level)))
            throw new InvalidDataException("Strengthening settings or level coverage is invalid.");
        return new(revision, enabled, maximum, batch, initial, bind, levels.ToFrozenDictionary());
    }

    public async ValueTask DisposeAsync()
    {
        if (snapshot is not null) await snapshot.DisposeAsync();
    }

    private const string DefaultRevisionSql = "INSERT INTO strengthening_config_revision(id,revision) VALUES(1,1);";
    private const string DefaultSettingsSql = "INSERT INTO strengthening_settings VALUES(1,1,30,100,10000000,16);";
    private const string DefaultLevelsSql = """
        WITH RECURSIVE levels(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM levels WHERE n<30)
        INSERT INTO strengthening_levels SELECT n,CASE WHEN n<=10 THEN 1000 WHEN n<=20 THEN 500 ELSE 100 END,
            50,1000,n*100,10000+n*200 FROM levels;
        """;

    internal static void InitializeDefaults(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = DefaultRevisionSql + DefaultSettingsSql + DefaultLevelsSql;
        command.ExecuteNonQuery();
    }

    internal const string Schema = $$"""
        ALTER TABLE inventory_items ADD COLUMN strength_level INTEGER NOT NULL DEFAULT 0 CHECK(strength_level BETWEEN 0 AND 30);
        ALTER TABLE inventory_items ADD COLUMN strength_potential INTEGER NOT NULL DEFAULT 0 CHECK(strength_potential BETWEEN 0 AND 32767);
        ALTER TABLE inventory_items ADD COLUMN strength_multiplier REAL NOT NULL DEFAULT 1 CHECK(strength_multiplier BETWEEN 1 AND 2.55);
        CREATE TABLE strengthening_config_revision(id INTEGER PRIMARY KEY CHECK(id=1),revision INTEGER NOT NULL CHECK(revision>0));
        {{DefaultRevisionSql}}
        CREATE TABLE strengthening_settings(
            id INTEGER PRIMARY KEY CHECK(id=1),enabled INTEGER NOT NULL CHECK(enabled IN (0,1)),
            maximum_level INTEGER NOT NULL CHECK(maximum_level BETWEEN 1 AND 30),
            maximum_batch INTEGER NOT NULL CHECK(maximum_batch BETWEEN 1 AND 1000),
            initial_gold INTEGER NOT NULL CHECK(initial_gold BETWEEN 0 AND 2147483647),
            bind_flag INTEGER NOT NULL CHECK(bind_flag=16));
        {{DefaultSettingsSql}}
        CREATE TABLE strengthening_levels(
            target_level INTEGER PRIMARY KEY CHECK(target_level BETWEEN 1 AND 30),
            success_basis_points INTEGER NOT NULL CHECK(success_basis_points BETWEEN 0 AND 10000),
            potential_gain INTEGER NOT NULL CHECK(potential_gain BETWEEN 1 AND 32767),
            potential_threshold INTEGER NOT NULL CHECK(potential_threshold BETWEEN potential_gain AND 32767),
            gold_cost INTEGER NOT NULL CHECK(gold_cost BETWEEN 0 AND 2147483647),
            multiplier_basis_points INTEGER NOT NULL CHECK(multiplier_basis_points BETWEEN 10000 AND 25500 AND multiplier_basis_points%100=0));
        {{DefaultLevelsSql}}
        CREATE TRIGGER strengthening_settings_insert AFTER INSERT ON strengthening_settings BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TRIGGER strengthening_settings_update AFTER UPDATE ON strengthening_settings BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TRIGGER strengthening_settings_delete AFTER DELETE ON strengthening_settings BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TRIGGER strengthening_levels_insert AFTER INSERT ON strengthening_levels BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TRIGGER strengthening_levels_update AFTER UPDATE ON strengthening_levels BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TRIGGER strengthening_levels_delete AFTER DELETE ON strengthening_levels BEGIN
            UPDATE strengthening_config_revision SET revision=revision+1 WHERE id=1; END;
        CREATE TABLE character_strengthening_initialization(
            character_id INTEGER PRIMARY KEY REFERENCES characters(id),initial_gold INTEGER NOT NULL CHECK(initial_gold>=0));
        CREATE TABLE strengthening_operations(
            id INTEGER PRIMARY KEY AUTOINCREMENT,character_id INTEGER NOT NULL REFERENCES characters(id),
            equipment_instance_id INTEGER NOT NULL,material_template_id INTEGER NOT NULL,config_revision INTEGER NOT NULL,
            before_level INTEGER NOT NULL,after_level INTEGER NOT NULL,after_potential INTEGER NOT NULL,
            attempts INTEGER NOT NULL,promotions INTEGER NOT NULL,gold_spent INTEGER NOT NULL,
            created_utc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')));
        PRAGMA user_version=8;
        """;
}
