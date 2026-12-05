using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientModelActionImportReport(int Models, int Actions, int InvalidModels, int AddedModels);

#if HXSY_SQLITE_COMPATIBILITY
public static class ClientModelActionImporter
{
    // Additive, bounded SQLite transaction; callers coordinate the canonical write window.
    public static ClientModelActionImportReport Materialize(string path, string gameSha256, string indexSha256)
    {
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        connection.DefaultTimeout = 1;
        using var transaction = connection.BeginTransaction(deferred: false);
        ClientDataImporter.ValidateIdentity(connection, gameSha256, indexSha256, transaction);
        using var version = connection.CreateCommand();
        version.Transaction = transaction;
        version.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(version.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("KFM actions require normalized reference schema5.");
        var archives = ClientKfmResourceStore.Read(connection, transaction);
        var report = ClientModelActionStore.Synchronize(connection, transaction, archives);
        ClientModelActionStore.Verify(connection, archives, transaction);
        transaction.Commit();
        return report;
    }
}

#endif
internal static class ClientModelActionStore
{
#if HXSY_SQLITE_COMPATIBILITY
    internal const string Evidence = "docs/history/implementation/scene/kfm-action-registry-b18-20261009.md; Impact 21b311448cd9: 0x1400459F0 action record+0/+8/+16 -> 0x140EC37F0 KF path and sequence index";
    private static readonly string[] Tables = ["model_action_metadata", "model_action_fields", "model_action_sources", "model_actions"];
    private static readonly (string Column, string Meaning)[] Fields =
    [
        ("model_resource_id", "Canonical model_resources.id; action IDs are scoped to this model"),
        ("action_id", "Original signed int32 action ID; not the SQL primary key or KF sequence index"),
        ("kf_path", "Original signed-length ASCII KF reference; no filename-derived replacement"),
        ("sequence_index", "Original nonnegative int32 KF object array index; not an action ID"),
        ("source_byte_offset", "Action record byte offset in the original KFM payload"),
        ("source_byte_length", "Action record byte length including its transition records")
    ];

    private static bool Exists(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('model_action_metadata','model_action_fields','model_action_sources','model_actions');";
        var count = Convert.ToInt32(command.ExecuteScalar());
        if (count is not (0 or 4)) throw new InvalidDataException("Incomplete model action extension.");
        return count == 4;
    }

    private static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        ClientResourceSchema.Execute(connection, transaction, """
            CREATE TABLE model_action_metadata(id INTEGER PRIMARY KEY AUTOINCREMENT,
                singleton INTEGER NOT NULL UNIQUE CHECK(singleton=1),extension_version INTEGER NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE model_action_fields(id INTEGER PRIMARY KEY AUTOINCREMENT,
                sql_column TEXT NOT NULL UNIQUE,meaning_status TEXT NOT NULL,meaning TEXT NOT NULL,evidence TEXT NOT NULL);
            CREATE TABLE model_action_sources(id INTEGER PRIMARY KEY AUTOINCREMENT,
                model_resource_id INTEGER NOT NULL UNIQUE REFERENCES model_resources(id),source_sha256 TEXT NOT NULL,
                parse_status TEXT NOT NULL CHECK(parse_status IN ('confirmed','invalid_payload')),
                root_name TEXT,parsed_byte_count INTEGER,action_count INTEGER NOT NULL CHECK(action_count>=0),
                actions_sha256 TEXT,error TEXT,
                CHECK((parse_status='confirmed' AND root_name IS NOT NULL AND parsed_byte_count IS NOT NULL AND actions_sha256 IS NOT NULL AND error IS NULL)
                   OR (parse_status='invalid_payload' AND root_name IS NULL AND parsed_byte_count IS NULL AND actions_sha256 IS NULL AND error IS NOT NULL AND action_count=0)));
            CREATE TABLE model_actions(id INTEGER PRIMARY KEY AUTOINCREMENT,
                model_resource_id INTEGER NOT NULL REFERENCES model_action_sources(model_resource_id),
                action_id INTEGER NOT NULL CHECK(action_id BETWEEN -2147483648 AND 2147483647),
                kf_path TEXT NOT NULL CHECK(length(kf_path)>0),sequence_index INTEGER NOT NULL CHECK(sequence_index BETWEEN 0 AND 2147483647),
                source_byte_offset INTEGER NOT NULL CHECK(source_byte_offset>=0),source_byte_length INTEGER NOT NULL CHECK(source_byte_length>0),
                UNIQUE(model_resource_id,action_id),UNIQUE(model_resource_id,source_byte_offset));
            CREATE INDEX ix_model_actions_action_id ON model_actions(action_id,model_resource_id);
            """);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO model_action_metadata(singleton,extension_version,evidence) VALUES(1,1,$evidence);";
        command.Parameters.AddWithValue("$evidence", Evidence);
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO model_action_fields(sql_column,meaning_status,meaning,evidence) VALUES($column,'confirmed',$meaning,$evidence);";
        command.Parameters.AddWithValue("$column", "");
        command.Parameters.AddWithValue("$meaning", "");
        foreach (var field in Fields)
        {
            command.Parameters["$column"].Value = field.Column;
            command.Parameters["$meaning"].Value = field.Meaning;
            command.ExecuteNonQuery();
        }
    }

    internal static ClientModelActionImportReport Synchronize(SqliteConnection connection, SqliteTransaction transaction,
        IReadOnlyList<ClientKfmResourceStore.Archive> archives)
    {
        if (!Exists(connection, transaction)) Create(connection, transaction);
        var existing = Read(connection, archives, requireCoverage: false, transaction: transaction);
        var added = 0;
        foreach (var archive in archives)
        {
            if (existing.ContainsKey(archive.Resource.VirtualPath)) continue;
            var lookup = Parse(archive);
            Insert(connection, transaction, archive.Resource, lookup);
            added++;
        }
        var models = Read(connection, archives, transaction: transaction);
        return new(models.Count, models.Values.Sum(item => item.Definition?.Actions.Count ?? 0),
            models.Values.Count(item => item.IssueKind == ModelActionIssueKind.InvalidPayload), added);
    }

    internal static Dictionary<string, ModelActionLookup> Read(SqliteConnection connection,
        IReadOnlyList<ClientKfmResourceStore.Archive> archives, bool requireCoverage = true, SqliteTransaction? transaction = null,
        long? modelResourceId = null)
    {
        if (!Exists(connection, transaction))
        {
            if (archives.Count != 0) throw new InvalidDataException("Model actions have not been materialized; run model-actions-import.");
            return new(StringComparer.Ordinal);
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT singleton,extension_version,evidence FROM model_action_metadata;";
        using (var reader = command.ExecuteReader())
            if (!reader.Read() || reader.GetInt32(0) != 1 || reader.GetInt32(1) != 1 || reader.GetString(2) != Evidence || reader.Read())
                throw new InvalidDataException("Model action metadata differs.");
        command.CommandText = "SELECT sql_column,meaning_status,meaning,evidence FROM model_action_fields ORDER BY id;";
        using (var reader = command.ExecuteReader())
        {
            foreach (var field in Fields)
                if (!reader.Read() || reader.GetString(0) != field.Column || reader.GetString(1) != "confirmed"
                    || reader.GetString(2) != field.Meaning || reader.GetString(3) != Evidence)
                    throw new InvalidDataException("Model action field dictionary differs.");
            if (reader.Read()) throw new InvalidDataException("Unexpected model action field dictionary.");
        }
        var sources = archives.ToDictionary(item => item.Resource.Id, item => item.Resource);
        var actions = new Dictionary<long, List<KfmActionDefinition>>();
        command.CommandText = "SELECT model_resource_id,action_id,kf_path,sequence_index,source_byte_offset,source_byte_length FROM model_actions ORDER BY model_resource_id,source_byte_offset;";
        if (modelResourceId is { } selected)
        {
            command.CommandText = command.CommandText.Replace(" ORDER BY", " WHERE model_resource_id=$model ORDER BY", StringComparison.Ordinal);
            command.Parameters.AddWithValue("$model", selected);
        }
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var model = reader.GetInt64(0);
                if (!sources.TryGetValue(model, out var source)) throw new InvalidDataException("Orphan model action.");
                var action = new KfmActionDefinition(reader.GetInt32(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5));
                if (action.SequenceId < 0 || !action.KfPath.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)
                    || action.KfPath.Any(c => c is < ' ' or > '~') || action.SourceByteOffset < 0 || action.SourceByteLength <= 0
                    || (long)action.SourceByteOffset + action.SourceByteLength > source.UncompressedSize)
                    throw new InvalidDataException("Stored model action fields exceed the evidenced layout.");
                if (!actions.TryGetValue(model, out var list)) actions.Add(model, list = []);
                list.Add(action);
            }
        var result = new Dictionary<string, ModelActionLookup>(StringComparer.Ordinal);
        command.CommandText = "SELECT model_resource_id,source_sha256,parse_status,root_name,parsed_byte_count,action_count,actions_sha256,error FROM model_action_sources ORDER BY id;";
        if (modelResourceId is not null)
            command.CommandText = command.CommandText.Replace(" ORDER BY", " WHERE model_resource_id=$model ORDER BY", StringComparison.Ordinal);
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var model = reader.GetInt64(0);
                if (!sources.TryGetValue(model, out var source) || reader.GetString(1) != source.Sha256)
                    throw new InvalidDataException("Model action source identity differs.");
                var list = actions.GetValueOrDefault(model) ?? [];
                if (list.Count != reader.GetInt32(5) || list.Select(item => item.ActionId).Distinct().Count() != list.Count)
                    throw new InvalidDataException("Model action count or uniqueness differs.");
                ModelActionLookup lookup;
                if (reader.GetString(2) == "confirmed")
                {
                    var definition = new ModelActionDefinition(source, reader.GetString(3), list.AsReadOnly(), reader.GetInt32(4));
                    if (definition.ParsedByteCount != source.UncompressedSize || Digest(definition) != reader.GetString(6) || !reader.IsDBNull(7))
                        throw new InvalidDataException("Model action derived digest differs.");
                    lookup = new(definition, ModelActionIssueKind.None, null);
                }
                else if (reader.GetString(2) == "invalid_payload" && list.Count == 0 && !reader.IsDBNull(7)
                    && reader.IsDBNull(3) && reader.IsDBNull(4) && reader.IsDBNull(6))
                    lookup = new(null, ModelActionIssueKind.InvalidPayload, reader.GetString(7));
                else throw new InvalidDataException("Model action parse status differs.");
                if (!result.TryAdd(source.VirtualPath, lookup)) throw new InvalidDataException("Duplicate model action source.");
            }
        if (actions.Keys.Any(id => !result.ContainsKey(sources[id].VirtualPath)) || requireCoverage && result.Count != archives.Count)
            throw new InvalidDataException("Incomplete model action source coverage.");
        return result;
    }

    internal static void Verify(SqliteConnection connection, IReadOnlyList<ClientKfmResourceStore.Archive> archives, SqliteTransaction? transaction = null)
    {
        var stored = Read(connection, archives, transaction: transaction);
        foreach (var archive in archives)
        {
            var expected = Parse(archive);
            var actual = stored[archive.Resource.VirtualPath];
            if (expected.IssueKind != actual.IssueKind || expected.Detail != actual.Detail
                || expected.Definition is { } definition && (actual.Definition is null || Digest(definition) != Digest(actual.Definition)))
                throw new InvalidDataException("Materialized actions differ from original KFM bytes.");
        }
    }

    internal static void VerifyIfPresent(SqliteConnection connection)
    {
        if (Exists(connection)) Verify(connection, ClientKfmResourceStore.Read(connection));
    }

    internal static void Copy(SqliteConnection destination, SqliteTransaction transaction, SqliteConnection original,
        IReadOnlyList<ClientKfmResourceStore.Archive> archives)
    {
        if (!Exists(original)) { Synchronize(destination, transaction, archives); return; }
        Verify(original, archives);
        Create(destination, transaction);
        ClientResourceSchema.Execute(destination, transaction, "DELETE FROM model_action_fields; DELETE FROM model_action_metadata;");
        foreach (var table in Tables)
        {
            using var read = original.CreateCommand();
            read.CommandText = $"SELECT * FROM {table} ORDER BY id;";
            using var reader = read.ExecuteReader();
            using var insert = destination.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = $"INSERT INTO {table} VALUES({string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => "$p" + i))});";
            for (var i = 0; i < reader.FieldCount; i++) insert.Parameters.AddWithValue("$p" + i, DBNull.Value);
            while (reader.Read())
            {
                for (var i = 0; i < reader.FieldCount; i++) insert.Parameters[i].Value = reader.GetValue(i);
                insert.ExecuteNonQuery();
            }
            reader.Close();
            read.CommandText = "SELECT seq FROM sqlite_sequence WHERE name=$table;";
            read.Parameters.AddWithValue("$table", table);
            var sequence = read.ExecuteScalar();
            using var reserve = destination.CreateCommand();
            reserve.Transaction = transaction;
            reserve.CommandText = """
                INSERT INTO sqlite_sequence(name,seq) SELECT $table,$seq WHERE NOT EXISTS(SELECT 1 FROM sqlite_sequence WHERE name=$table);
                UPDATE sqlite_sequence SET seq=max(seq,$seq) WHERE name=$table;
                """;
            reserve.Parameters.AddWithValue("$seq", sequence ?? 0L);
            reserve.Parameters.AddWithValue("$table", table);
            reserve.ExecuteNonQuery();
        }
    }

#endif
    internal static ModelActionLookup Parse(ClientKfmResourceStore.Archive archive)
    {
        try { return new(ClientKfmActionReader.Read(archive.Resource, archive.Payload), ModelActionIssueKind.None, null); }
        catch (InvalidDataException error) { return new(null, ModelActionIssueKind.InvalidPayload, error.Message); }
    }

#if HXSY_SQLITE_COMPATIBILITY
    private static void Insert(SqliteConnection connection, SqliteTransaction transaction, ClientKfmResource source, ModelActionLookup lookup)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO model_action_sources(model_resource_id,source_sha256,parse_status,root_name,parsed_byte_count,action_count,actions_sha256,error)
            VALUES($model,$sha,$status,$root,$bytes,$count,$digest,$error);
            """;
        var definition = lookup.Definition;
        command.Parameters.AddWithValue("$model", source.Id);
        command.Parameters.AddWithValue("$sha", source.Sha256);
        command.Parameters.AddWithValue("$status", definition is null ? "invalid_payload" : "confirmed");
        command.Parameters.AddWithValue("$root", (object?)definition?.RootName ?? DBNull.Value);
        command.Parameters.AddWithValue("$bytes", (object?)definition?.ParsedByteCount ?? DBNull.Value);
        command.Parameters.AddWithValue("$count", definition?.Actions.Count ?? 0);
        command.Parameters.AddWithValue("$digest", definition is null ? DBNull.Value : Digest(definition));
        command.Parameters.AddWithValue("$error", (object?)lookup.Detail ?? DBNull.Value);
        command.ExecuteNonQuery();
        if (definition is null) return;
        command.Parameters.Clear();
        command.CommandText = "INSERT INTO model_actions(model_resource_id,action_id,kf_path,sequence_index,source_byte_offset,source_byte_length) VALUES($model,$action,$path,$sequence,$offset,$length);";
        foreach (var action in definition.Actions)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$model", source.Id);
            command.Parameters.AddWithValue("$action", action.ActionId);
            command.Parameters.AddWithValue("$path", action.KfPath);
            command.Parameters.AddWithValue("$sequence", action.SequenceId);
            command.Parameters.AddWithValue("$offset", action.SourceByteOffset);
            command.Parameters.AddWithValue("$length", action.SourceByteLength);
            command.ExecuteNonQuery();
        }
    }

    private static string Digest(ModelActionDefinition definition)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(definition.Source.Sha256);
            writer.Write(definition.RootName);
            writer.Write(definition.ParsedByteCount);
            writer.Write(definition.Actions.Count);
            foreach (var action in definition.Actions)
            {
                writer.Write(action.ActionId); writer.Write(action.KfPath); writer.Write(action.SequenceId);
                writer.Write(action.SourceByteOffset); writer.Write(action.SourceByteLength);
            }
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
#endif
}
