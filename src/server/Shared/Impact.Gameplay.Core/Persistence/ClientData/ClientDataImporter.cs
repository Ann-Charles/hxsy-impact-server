using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientTableVerification(string Table, int Records, string IdSetSha256);
public sealed record ClientImportReport(string Database, string Sample, string GameSha256,
    IReadOnlyList<ClientTableVerification> Tables, int ItemsWithoutTranslation,
    int BiologyWithoutTranslation, int ItemTranslationsWithoutBase, int BiologyTranslationsWithoutBase);

public static class ClientDataImporter
{
    public static ClientImportReport Publish(string databasePath, ClientDataset dataset)
    {
        var path = Path.GetFullPath(databasePath);
        if (!File.Exists(path)) return Create(path, dataset);
        EnsureOffline(path);
        var originalHash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        using (var connection = Connect(path, SqliteOpenMode.ReadOnly))
        {
            ValidateIdentity(connection, dataset.GameSha256, dataset.PackageIndexSha256);
            using var sources = connection.CreateCommand();
            sources.CommandText = "SELECT table_name,table_version,column_count,table_sha256 FROM source_tables;";
            using var reader = sources.ExecuteReader();
            while (reader.Read())
            {
                var source = dataset.Tables.SingleOrDefault(table => table.Name == reader.GetString(0));
                if (source is null || source.Version != reader.GetString(1) || source.Columns != reader.GetInt32(2) ||
                    !string.Equals(source.Sha256, reader.GetString(3), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Replacement must retain every existing source table with identical source bytes.");
            }
        }
        var candidate = path + "." + Guid.NewGuid().ToString("N") + ".replacement";
        try
        {
            var report = Create(candidate, dataset) with { Database = path };
            EnsureOffline(path);
            if (originalHash != ClientDatasetLoader.Hash(File.ReadAllBytes(path)))
                throw new IOException("Database changed while its replacement was being built.");
            File.Replace(candidate, path, destinationBackupFileName: null);
            return report;
        }
        finally
        {
            if (File.Exists(candidate)) File.Delete(candidate);
        }
    }

    private static void EnsureOffline(string path)
    {
        // Consumers must be stopped by the operator; sidecar absence alone does not prove quiescence.
        foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
            if (File.Exists(path + suffix))
                throw new IOException("Close database consumers and checkpoint/remove active SQLite sidecars before replacement.");
        ClearReadOnlyPool(path);
    }

    public static ClientImportReport Create(string databasePath, ClientDataset dataset)
    {
        var path = Path.GetFullPath(databasePath);
        if (File.Exists(path)) throw new IOException("Existing databases are never overwritten or imported into.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // This builder creates a new file only. It cannot migrate or modify a business database.
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".building";
        using (new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write)) { }
        try
        {
            using (var connection = Connect(temporaryPath, SqliteOpenMode.ReadWrite))
            {
                Execute(connection, null, "PRAGMA journal_mode=DELETE; PRAGMA synchronous=FULL;");
                using var transaction = connection.BeginTransaction();
                ClientRelationalSchema.Create(connection, transaction);
                using var metadata = connection.CreateCommand();
                metadata.Transaction = transaction;
                metadata.CommandText = "INSERT INTO dataset VALUES(1,$sample,$game,$index,$summary,$utc);";
                metadata.Parameters.AddWithValue("$sample", dataset.Sample);
                metadata.Parameters.AddWithValue("$game", dataset.GameSha256);
                metadata.Parameters.AddWithValue("$index", dataset.PackageIndexSha256);
                metadata.Parameters.AddWithValue("$summary", dataset.SourceSummaryJson);
                metadata.Parameters.AddWithValue("$utc", DateTimeOffset.UtcNow.ToString("O"));
                metadata.ExecuteNonQuery();
                foreach (var table in dataset.Tables) Insert(connection, transaction, table);
                VerifyRecords(connection, transaction, dataset);
                transaction.Commit();
            }
            var report = Verify(temporaryPath, dataset) with { Database = path };
            File.Move(temporaryPath, path, overwrite: false);
            return report;
        }
        finally
        {
            // Only files reserved by this invocation are removed after a failed build.
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            if (File.Exists(temporaryPath + "-journal")) File.Delete(temporaryPath + "-journal");
        }
    }

    public static ClientImportReport Verify(string databasePath, ClientDataset dataset)
    {
        using var connection = Connect(databasePath, SqliteOpenMode.ReadOnly);
        ValidateIdentity(connection, dataset.GameSha256, dataset.PackageIndexSha256);
        using var identity = connection.CreateCommand();
        identity.CommandText = "SELECT sample,packageindex_sha256,source_summary_json FROM dataset WHERE singleton=1;";
        using (var reader = identity.ExecuteReader())
        {
            if (!reader.Read() || reader.GetString(0) != dataset.Sample ||
                reader.GetString(1) != dataset.PackageIndexSha256 || reader.GetString(2) != dataset.SourceSummaryJson)
                throw new InvalidDataException("Database provenance differs from source dataset.");
        }
        using var integrity = connection.CreateCommand();
        integrity.CommandText = "PRAGMA integrity_check;";
        if ((string?)integrity.ExecuteScalar() != "ok")
            throw new InvalidDataException("SQLite integrity check failed.");
        using var foreignKeys = connection.CreateCommand();
        foreignKeys.CommandText = "PRAGMA foreign_key_check;";
        using (var reader = foreignKeys.ExecuteReader())
            if (reader.Read()) throw new InvalidDataException("Source-table foreign key check failed.");
        var tables = VerifyRecords(connection, null, dataset);
        return new ClientImportReport(Path.GetFullPath(databasePath), dataset.Sample, dataset.GameSha256,
            tables, Count(connection, "SELECT count(*) FROM items WHERE name_cn IS NULL;"),
            Count(connection, "SELECT count(*) FROM biology WHERE name_cn IS NULL;"),
            Count(connection, "SELECT count(*) FROM item_text_cn AS t WHERE NOT EXISTS(SELECT 1 FROM items AS b WHERE b.id=t.id);"),
            Count(connection, "SELECT count(*) FROM biology_text_cn AS t WHERE NOT EXISTS(SELECT 1 FROM biology AS b WHERE b.id=t.id);"));
    }

    // Runtime catalogs release each logical connection after reading, while
    // retaining the native read-only handle/schema in the provider's pool.
    // Import/verification connections remain unpooled by default, so offline
    // publication does not retain a candidate database handle.
    internal static SqliteConnection Connect(string path, SqliteOpenMode mode, bool pooling = false)
    {
        if (pooling && mode != SqliteOpenMode.ReadOnly)
            throw new ArgumentException("Reference pooling is restricted to read-only catalog connections.", nameof(pooling));
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = mode,
            ForeignKeys = true,
            Pooling = pooling
        }.ToString());
        connection.Open();
        return connection;
    }

    internal static void ClearReadOnlyPool(string path)
    {
        // Release idle runtime handles in this process before an explicit
        // offline replacement. Active readers and other processes still must
        // be stopped by the operator; this is not an online publication path.
        using var pool = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path), Mode = SqliteOpenMode.ReadOnly,
            ForeignKeys = true, Pooling = true
        }.ToString());
        SqliteConnection.ClearPool(pool);
    }

    internal static void ValidateIdentity(SqliteConnection connection, string gameSha256, string packageIndexSha256,
        SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA application_id;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientDataSchema.ApplicationId)
            throw new InvalidDataException("Not an Impact client-data database.");
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) is not (1 or 2 or 3 or ClientDataSchema.Version or ClientResourceSchema.Version))
            throw new InvalidDataException("Unsupported client-data schema version.");
        command.CommandText = "SELECT game_sha256 FROM dataset WHERE singleton=1;";
        if (!string.Equals((string?)command.ExecuteScalar(), gameSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Client sample hash differs from the selected database.");
        command.CommandText = "SELECT packageindex_sha256 FROM dataset WHERE singleton=1;";
        if (!string.Equals((string?)command.ExecuteScalar(), packageIndexSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Client resource index hash differs from the selected database.");
    }

    private static void Insert(SqliteConnection connection, SqliteTransaction transaction, ClientTable table)
    {
        using var source = connection.CreateCommand();
        source.Transaction = transaction;
        source.CommandText = "INSERT INTO source_tables VALUES($name,$version,$columns,$count,$hash);";
        source.Parameters.AddWithValue("$name", table.Name);
        source.Parameters.AddWithValue("$version", table.Version);
        source.Parameters.AddWithValue("$columns", table.Columns);
        source.Parameters.AddWithValue("$count", table.Records.Count);
        source.Parameters.AddWithValue("$hash", table.Sha256);
        source.ExecuteNonQuery();
        using var layout = connection.CreateCommand();
        layout.Transaction = transaction;
        layout.CommandText = "INSERT INTO source_layouts VALUES($table,$encoding,$layout);";
        layout.Parameters.AddWithValue("$table", table.Name);
        layout.Parameters.AddWithValue("$encoding", table.Encoding);
        layout.Parameters.AddWithValue("$layout", table.TranslationLayout is null ? DBNull.Value : JsonSerializer.Serialize(table.TranslationLayout));
        layout.ExecuteNonQuery();
        var relational = ClientRelationalSchema.Get(table.Name);
        using var dictionary = connection.CreateCommand();
        dictionary.Transaction = transaction;
        dictionary.CommandText = "INSERT INTO field_dictionary VALUES($source,$ordinal,$table,$column,$status,$evidence);";
        dictionary.Parameters.AddWithValue("$source", table.Name);
        dictionary.Parameters.AddWithValue("$table", relational.Table);
        var ordinal = dictionary.Parameters.Add("$ordinal", SqliteType.Integer);
        var column = dictionary.Parameters.Add("$column", SqliteType.Text);
        var status = dictionary.Parameters.Add("$status", SqliteType.Text);
        var evidence = dictionary.Parameters.Add("$evidence", SqliteType.Text);
        for (var i = 0; i < relational.Fields.Length; i++)
        {
            ordinal.Value = i + 1;
            column.Value = relational.Fields[i];
            status.Value = MeaningStatus(relational, i);
            evidence.Value = relational.KnownFields.ContainsKey(i) ? relational.Evidence : "Source ordinal only; meaning unverified";
            dictionary.ExecuteNonQuery();
        }
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = $"INSERT INTO {ClientRelationalSchema.Quote(relational.Table)} (id,source_row,{relational.Projection}) " +
            $"VALUES($id,$row,{string.Join(',', Enumerable.Range(0, table.Columns).Select(i => "$f" + i))});";
        var id = insert.Parameters.Add("$id", SqliteType.Integer);
        var row = insert.Parameters.Add("$row", SqliteType.Integer);
        var fieldParameters = Enumerable.Range(0, table.Columns).Select(i => insert.Parameters.Add("$f" + i, SqliteType.Text)).ToArray();
        insert.Prepare();
        for (var i = 0; i < table.Records.Count; i++)
        {
            var record = table.Records[i];
            if (record.Fields.Length != table.Columns ||
                !uint.TryParse(record.Fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rawId) ||
                rawId != record.Id)
                throw new InvalidDataException("Record ID or column count differs from raw fields.");
            id.Value = (long)record.Id;
            row.Value = i;
            for (var field = 0; field < table.Columns; field++) fieldParameters[field].Value = record.Fields[field];
            insert.ExecuteNonQuery();
        }
    }

    private static IReadOnlyList<ClientTableVerification> VerifyRecords(SqliteConnection connection,
        SqliteTransaction? transaction, ClientDataset dataset)
    {
        using var count = connection.CreateCommand();
        count.Transaction = transaction;
        count.CommandText = "SELECT count(*) FROM source_tables;";
        if (Convert.ToInt32(count.ExecuteScalar()) != dataset.Tables.Count)
            throw new InvalidDataException("Source table count differs.");
        var result = new List<ClientTableVerification>();
        count.CommandText = "PRAGMA user_version;";
        var schemaVersion = Convert.ToInt32(count.ExecuteScalar());
        if (schemaVersion >= 3)
        {
            count.CommandText = "SELECT count(*) FROM field_dictionary;";
            if (Convert.ToInt32(count.ExecuteScalar()) != dataset.Tables.Sum(table => table.Columns))
                throw new InvalidDataException("Field dictionary count differs.");
            foreach (var name in ClientDatasetLoader.SupportedTables.Keys.Except(dataset.Tables.Select(table => table.Name)))
            {
                var layout = ClientRelationalSchema.Get(name);
                if (layout.MinimumSchemaVersion > schemaVersion) continue;
                count.CommandText = $"SELECT count(*) FROM {ClientRelationalSchema.Quote(layout.Table)};";
                if (Convert.ToInt32(count.ExecuteScalar()) != 0) throw new InvalidDataException("Unexpected unsourced table data.");
            }
        }
        foreach (var table in dataset.Tables)
        {
            if (schemaVersion >= 2)
            {
                using var layout = connection.CreateCommand();
                layout.Transaction = transaction;
                layout.CommandText = "SELECT encoding,translation_layout_json FROM source_layouts WHERE table_name=$table;";
                layout.Parameters.AddWithValue("$table", table.Name);
                using var layoutReader = layout.ExecuteReader();
                if (!layoutReader.Read() || layoutReader.GetString(0) != table.Encoding ||
                    (layoutReader.IsDBNull(1) ? null : layoutReader.GetString(1)) !=
                    (table.TranslationLayout is null ? null : JsonSerializer.Serialize(table.TranslationLayout)))
                    throw new InvalidDataException($"Source encoding or translation layout differs in {table.Name}.");
            }
            else if (table.Encoding != "utf-8-sig" || table.TranslationLayout is not null)
                throw new InvalidDataException("Schema 1 cannot represent the selected source layout.");
            using var metadata = connection.CreateCommand();
            metadata.Transaction = transaction;
            metadata.CommandText = "SELECT table_version,column_count,record_count,table_sha256 FROM source_tables WHERE table_name=$table;";
            metadata.Parameters.AddWithValue("$table", table.Name);
            using (var source = metadata.ExecuteReader())
            {
                if (!source.Read() || source.GetString(0) != table.Version || source.GetInt32(1) != table.Columns ||
                    source.GetInt32(2) != table.Records.Count || source.GetString(3) != table.Sha256)
                    throw new InvalidDataException($"Source metadata differs in {table.Name}.");
            }
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            if (schemaVersion >= 3)
            {
                var relational = ClientRelationalSchema.Get(table.Name);
                VerifyDictionary(connection, transaction, relational);
                command.CommandText = $"SELECT id,source_row,{relational.Projection} FROM {ClientRelationalSchema.Quote(relational.Table)} ORDER BY source_row;";
            }
            else
            {
                command.CommandText = "SELECT client_id,source_row,fields_json FROM records WHERE table_name=$table ORDER BY source_row;";
                command.Parameters.AddWithValue("$table", table.Name);
            }
            using var reader = command.ExecuteReader();
            var index = 0;
            while (reader.Read())
            {
                if (index >= table.Records.Count || reader.GetInt64(0) != table.Records[index].Id ||
                    reader.GetInt32(1) != index ||
                    !(schemaVersion >= 3 ? Enumerable.Range(0, table.Columns).Select(i => reader.GetString(i + 2)) :
                        JsonSerializer.Deserialize<string[]>(reader.GetString(2))!).SequenceEqual(table.Records[index].Fields))
                    throw new InvalidDataException($"ID/field round-trip differs in {table.Name} at source row {index}.");
                index++;
            }
            if (index != table.Records.Count) throw new InvalidDataException($"Missing records in {table.Name}.");
            var ids = string.Join('\n', table.Records.Select(record => record.Id).Order()
                .Select(id => id.ToString(CultureInfo.InvariantCulture))) + "\n";
            result.Add(new ClientTableVerification(table.Name, index, ClientDatasetLoader.Hash(Encoding.UTF8.GetBytes(ids))));
        }
        return result;
    }

    private static string MeaningStatus(ClientTableLayout layout, int index) =>
        layout.Fields[index] == "category_raw" ? "raw_marker" : layout.KnownFields.ContainsKey(index) ? "confirmed" : "unverified";

    private static void VerifyDictionary(SqliteConnection connection, SqliteTransaction? transaction, ClientTableLayout layout)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT source_column,sql_table,sql_column,meaning_status,evidence FROM field_dictionary WHERE source_table=$source ORDER BY source_column;";
        command.Parameters.AddWithValue("$source", layout.Source);
        using var reader = command.ExecuteReader();
        var index = 0;
        while (reader.Read())
        {
            if (index >= layout.Fields.Length || reader.GetInt32(0) != index + 1 || reader.GetString(1) != layout.Table ||
                reader.GetString(2) != layout.Fields[index] || reader.GetString(3) != MeaningStatus(layout, index) ||
                reader.GetString(4) != (layout.KnownFields.ContainsKey(index) ? layout.Evidence : "Source ordinal only; meaning unverified"))
                throw new InvalidDataException($"Field mapping differs in {layout.Source}.");
            index++;
        }
        if (index != layout.Fields.Length) throw new InvalidDataException("Incomplete field mapping.");
    }

    private static int Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
