using System.Runtime.CompilerServices;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record ServerConfigurationSnapshot(long Revision, ServerRuntimePolicy Runtime, StrengtheningPolicy Strengthening);
public sealed record ServerConfigurationEdit(long ExpectedRevision, ServerRuntimePolicy Runtime, string Reason);

// Host-owned immutable operating policy, replaced only by commit publication or explicit reload.
public sealed class ServerRuntimeConfiguration : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private readonly ConfigurationSnapshot<ServerConfigurationSnapshot> snapshot;
    private readonly ConditionalWeakTable<System.Data.Common.DbTransaction, ServerConfigurationSnapshot> transactions = new();
    private readonly BusinessDatabaseTarget? databasePath;
    public BusinessDatabaseTarget DatabasePath => databasePath
        ?? throw new InvalidOperationException("A remote snapshot reader has no local database target.");
    public ServerConfigurationSnapshot Current => snapshot.Current;

    public ServerRuntimeConfiguration(BusinessDatabaseTarget databasePath, bool startPolling = false, Action<string>? log = null)
    {
        this.databasePath = databasePath;
        snapshot = new(previous => Read(DatabasePath, previous?.Revision), startPolling, log);
    }

    // Map reads the same immutable Game/Archive snapshot through a typed port.
    // It owns no business PG connection or second policy source.
    public ServerRuntimeConfiguration(Func<ServerConfigurationSnapshot> read, Action<string>? log = null)
    {
        snapshot = new(previous =>
        {
            var next = read(); next.Runtime.Validate();
            if (previous is not null && next.Revision < previous.Revision)
                throw new InvalidDataException("Configuration revision regressed.");
            return next.Revision == previous?.Revision ? null : next;
        }, false, log);
    }

    public bool Reload() => snapshot.Reload();
    public static string ContentHash(ServerConfigurationSnapshot value)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            ArchiveJson.Canonicalize(Archive.ArchiveDomainJson.Encode(value)))).ToLowerInvariant();
    // No database query or new connection inside the business transaction.
    public ServerConfigurationSnapshot Capture(BusinessTransaction transaction) => transactions.GetValue(transaction.Native, _ => Current);
    public ValueTask DisposeAsync() => snapshot.DisposeAsync();

    public static ServerConfigurationSnapshot Read(BusinessDatabaseTarget databasePath) => Read(databasePath, null)!;

    private static ServerConfigurationSnapshot? Read(BusinessDatabaseTarget databasePath, long? previous)
    {
        if (databasePath.Archive is { } archive)
        {
            var remote = archive.Invoke<ServerConfigurationSnapshot>(ArchiveBusinessOperation.RuntimeConfigurationRead, new { });
            return remote.Revision == previous ? null : remote;
        }
        using var db = BusinessDatabase.Open(databasePath);
        using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT revision FROM server_config_revision WHERE id=1;";
        var revision = Convert.ToInt64(command.ExecuteScalar() ?? throw new InvalidDataException("Missing server configuration revision."));
        if (revision == previous) return null;
        command.CommandText = "SELECT policy_json FROM server_runtime_settings WHERE id=1;";
        var runtime = JsonSerializer.Deserialize<ServerRuntimePolicy>(command.ExecuteScalar() as string
            ?? throw new InvalidDataException("Missing runtime settings."), Json) ?? throw new InvalidDataException("Empty runtime settings.");
        runtime.Validate();
        var strengthening = StrengtheningConfiguration.Load(db, tx)!;
        tx.Commit();
        return new(revision, runtime, strengthening);
    }

    public ServerConfigurationSnapshot Update(ServerConfigurationEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit.Runtime);
        edit.Runtime.Validate();
        if (string.IsNullOrWhiteSpace(edit.Reason) || edit.Reason.Length > 200) throw new ArgumentException("Provide a change reason (1..200 characters).");
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<ServerConfigurationSnapshot>(ArchiveBusinessOperation.RuntimeConfigurationUpdate, new { edit });
            try { Reload(); }
            catch (Exception error) when (StorageFailure.IsDatabase(error) || error is IOException or JsonException)
            { Console.Error.WriteLine("Configuration committed; snapshot refresh deferred."); }
            return committed;
        }
        using (var db = BusinessDatabase.Open(DatabasePath))
        using (var tx = db.BeginTransaction(deferred: false))
        {
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "SELECT revision FROM server_config_revision WHERE id=1" + (db.IsPostgres ? " FOR UPDATE;" : ";");
            if (Convert.ToInt64(command.ExecuteScalar()) != edit.ExpectedRevision)
                throw new InvalidDataException("Configuration changed; refresh before saving.");
            // Refuse mutation of an invalid composite; the runtime and strengthening publish together.
            StrengtheningConfiguration.Load(db, tx);
            command.CommandText = "UPDATE server_runtime_settings SET policy_json=@json WHERE id=1;";
            var json = JsonSerializer.Serialize(edit.Runtime);
            command.Parameters.AddJson("@json", json);
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Runtime settings disappeared.");
            command.CommandText = "INSERT INTO server_config_audit(revision,reason,policy_json) SELECT revision,@reason,@json FROM server_config_revision WHERE id=1;";
            command.Parameters.AddWithValue("@reason", edit.Reason.Trim());
            command.ExecuteNonQuery();
            tx.Commit();
        }
        Reload();
        return Current;
    }

    // Import the former operating JSON exactly once; subsequent startup never overrides DB edits.
    public static void ImportLegacyMall(BusinessDatabaseTarget databasePath, string path)
    {
        // Only explicit tools call this compatibility importer. A file path is
        // never executable input to Archive; send the already parsed fixed value.
        ImportLegacyMall(databasePath, ItemMallLocalPolicy.Load(path));
    }

    internal static void ImportLegacyMall(BusinessDatabaseTarget databasePath, ItemMallLocalPolicy legacy)
    {
        if (legacy.UnitPrice is 0 or > int.MaxValue || legacy.RecommendedCount > 32767)
            throw new ArgumentException("Invalid legacy mall policy.");
        if (databasePath.Archive is { } archive)
        {
            archive.Invoke(ArchiveBusinessOperation.RuntimeLegacyMallImport, new { legacy });
            return;
        }
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: false);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT legacy_mall_imported FROM server_runtime_settings WHERE id=1;";
        if (Convert.ToInt64(command.ExecuteScalar()) != 0) return;
        command.CommandText = "SELECT policy_json FROM server_runtime_settings WHERE id=1;";
        var policy = JsonSerializer.Deserialize<ServerRuntimePolicy>((string)command.ExecuteScalar()!)!;
        // A GM edit before first game startup is already authoritative.
        command.CommandText = "SELECT count(*) FROM server_config_audit;";
        if (Convert.ToInt64(command.ExecuteScalar()) == 0 && policy == new ServerRuntimePolicy())
        {
            policy = policy with { MallUnitPrice = legacy.UnitPrice, MallNewArrivalCount = legacy.RecommendedCount };
        }
        policy.Validate();
        command.CommandText = "UPDATE server_runtime_settings SET policy_json=@json,legacy_mall_imported=1 WHERE id=1;";
        command.Parameters.AddJson("@json", JsonSerializer.Serialize(policy));
        command.ExecuteNonQuery(); tx.Commit();
    }

    internal static void CreateSchema(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE server_config_revision(id INTEGER PRIMARY KEY CHECK(id=1),revision INTEGER NOT NULL CHECK(revision>0));
            CREATE TABLE server_runtime_settings(id INTEGER PRIMARY KEY CHECK(id=1),policy_json TEXT NOT NULL CHECK(json_valid(policy_json)),legacy_mall_imported INTEGER NOT NULL DEFAULT 0 CHECK(legacy_mall_imported IN(0,1)));
            CREATE TABLE server_config_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,revision INTEGER NOT NULL,reason TEXT NOT NULL,policy_json TEXT NOT NULL CHECK(json_valid(policy_json)),created_utc TEXT NOT NULL DEFAULT(strftime('%Y-%m-%dT%H:%M:%fZ','now')));
            CREATE TABLE experience_reward_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,character_id INTEGER NOT NULL REFERENCES characters(id),source TEXT NOT NULL,base_amount TEXT NOT NULL,awarded_amount TEXT NOT NULL,config_revision INTEGER NOT NULL,created_utc TEXT NOT NULL DEFAULT(strftime('%Y-%m-%dT%H:%M:%fZ','now')));
            """;
        command.ExecuteNonQuery();
        InitializeDefaults(db, tx);
        foreach (var table in new[] { "server_runtime_settings", "strengthening_settings", "strengthening_levels" })
            foreach (var operation in new[] { "INSERT", "UPDATE", "DELETE" })
            {
                command.CommandText = $"CREATE TRIGGER server_config_{table}_{operation} AFTER {operation} ON {table} BEGIN UPDATE server_config_revision SET revision=revision+1 WHERE id=1; END;";
                command.ExecuteNonQuery();
            }
    }

    internal static void InitializeDefaults(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            INSERT INTO server_config_revision(id,revision) VALUES(1,1);
            INSERT INTO server_runtime_settings(id,policy_json) VALUES(1,@json);
            """;
        command.Parameters.AddJson("@json", JsonSerializer.Serialize(new ServerRuntimePolicy()));
        command.ExecuteNonQuery();
    }
}
