using System.Data.Common;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif
using Npgsql;
using NpgsqlTypes;

namespace Impact.Server.Persistence.Postgres;

public sealed record PostgresTableVerification(string Schema, string Table, long Rows, string Sha256);
public sealed record PostgresMigrationReport(string BusinessSchema, string MallSchema, string BusinessSourceSha256,
    string MallSourceSha256, IReadOnlyList<PostgresTableVerification> Tables);

// Explicit offline migration of a consistent source pair. No production dual writes or SQL dialect translation.
public static class PostgresRuntimeMigrator
{
#if HXSY_SQLITE_COMPATIBILITY
    private sealed record Column(string Name, string Type, bool Json);
    private sealed record Table(string Name, Column[] Columns, string[] Parents);
    private static readonly HashSet<string> JsonColumns = ["profile_json", "policy_json", "product_json", "value_json", "item_json", "before_json", "after_json"];

    public static async Task<PostgresMigrationReport> MigratePairAsync(PostgresDatabaseOptions options,
        string businessSchema, string mallSchema, string businessSource, string mallSource,
        CancellationToken cancellationToken = default)
    {
        if (businessSchema == mallSchema) throw new ArgumentException("Business and mall migration schemas must differ.");
        await using var target = BusinessDatabaseTarget.Postgres(options, businessSchema);
        var mall = target.WithSchema(mallSchema);
        using var business = Source(businessSource, BusinessDatabase.SchemaVersion);
        using var mallDb = Source(mallSource, 0);
        var businessTables = Tables(business);
        var mallTables = Tables(mallDb);
        if (!ReviewedInventory(businessTables, mall: false) || !ReviewedInventory(mallTables, mall: true))
            throw new InvalidDataException("Source business/mall table inventory differs from the reviewed native baseline.");
        // DDL uses distinct fresh schemas, then both imports and ready markers commit together.
        PostgresRuntimeSchema.InitializeEmpty(target);
        PostgresRuntimeSchema.InitializeEmpty(mall, mall: true);
        await using var lease = await target.Pool!.RentAsync(cancellationToken);
        var connection = lease.Connection;
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var reports = new List<PostgresTableVerification>();
        foreach (var pair in new[] { (Schema: businessSchema, Db: business, Tables: businessTables), (Schema: mallSchema, Db: mallDb, Tables: mallTables) })
        {
            foreach (var table in pair.Tables)
                await Execute(connection, transaction, $"ALTER TABLE {Q(pair.Schema)}.{Q(table.Name)} DISABLE TRIGGER USER;", cancellationToken);
            foreach (var table in pair.Tables)
            {
                var columns = string.Join(',', table.Columns.Select(c => Q(c.Name)));
                Type[] targetTypes;
                await using (var shape = new NpgsqlCommand($"SELECT {columns} FROM {Q(pair.Schema)}.{Q(table.Name)} LIMIT 0;", connection, transaction))
                await using (var shapeReader = await shape.ExecuteReaderAsync(cancellationToken))
                    targetTypes = Enumerable.Range(0, table.Columns.Length).Select(shapeReader.GetFieldType).ToArray();
                using var select = pair.Db.CreateCommand(); select.CommandText = $"SELECT {columns} FROM {Q(table.Name)};";
                await using (var copy = await connection.BeginBinaryImportAsync($"COPY {Q(pair.Schema)}.{Q(table.Name)}({columns}) FROM STDIN (FORMAT BINARY)", cancellationToken))
                using (var reader = select.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        await copy.StartRowAsync(cancellationToken);
                        for (var index = 0; index < table.Columns.Length; index++)
                        {
                            var column = table.Columns[index];
                            if (reader.IsDBNull(index)) { await copy.WriteNullAsync(cancellationToken); continue; }
                            if (column.Json) await copy.WriteAsync(reader.GetString(index), NpgsqlDbType.Jsonb, cancellationToken);
                            else if (column.Type == "INTEGER" && targetTypes[index] == typeof(int)) await copy.WriteAsync(checked((int)reader.GetInt64(index)), NpgsqlDbType.Integer, cancellationToken);
                            else if (column.Type == "INTEGER") await copy.WriteAsync(reader.GetInt64(index), NpgsqlDbType.Bigint, cancellationToken);
                            else if (column.Type == "REAL") await copy.WriteAsync(reader.GetDouble(index), NpgsqlDbType.Double, cancellationToken);
                            else if (column.Type == "BLOB") await copy.WriteAsync((byte[])reader.GetValue(index), NpgsqlDbType.Bytea, cancellationToken);
                            else if (column.Type == "TEXT") await copy.WriteAsync(reader.GetString(index), NpgsqlDbType.Text, cancellationToken);
                            else throw new InvalidDataException($"Unmapped source type: {table.Name}.{column.Name}/{column.Type}.");
                        }
                    }
                    await copy.CompleteAsync(cancellationToken);
                }
                var original = Digest(pair.Db, table);
                await using var check = new NpgsqlCommand($"SELECT {columns} FROM {Q(pair.Schema)}.{Q(table.Name)};", connection, transaction);
                await using (var reader = await check.ExecuteReaderAsync(cancellationToken))
                {
                    var copied = Digest(reader, table);
                    if (original != copied) throw new InvalidDataException($"Migration mismatch: {pair.Schema}.{table.Name}.");
                }
                reports.Add(new(pair.Schema, table.Name, original.Count, original.Hash));
                foreach (var column in table.Columns.Where(c => c.Type == "INTEGER" && c.Name is "id" or "instance_id"))
                {
                    await using var identity = new NpgsqlCommand("SELECT pg_get_serial_sequence($1,$2);", connection, transaction);
                    identity.Parameters.AddWithValue($"{Q(pair.Schema)}.{Q(table.Name)}"); identity.Parameters.AddWithValue(column.Name);
                    if (await identity.ExecuteScalarAsync(cancellationToken) is string sequence)
                    {
                        await using var reset = new NpgsqlCommand($"SELECT setval($1::regclass,COALESCE(MAX({Q(column.Name)}),1),COUNT(*)>0) FROM {Q(pair.Schema)}.{Q(table.Name)};", connection, transaction);
                        reset.Parameters.AddWithValue(sequence); await reset.ExecuteNonQueryAsync(cancellationToken);
                    }
                }
            }
            foreach (var table in pair.Tables)
                await Execute(connection, transaction, $"ALTER TABLE {Q(pair.Schema)}.{Q(table.Name)} ENABLE TRIGGER USER;", cancellationToken);
        }
        var businessHash = HashFile(businessSource); var mallHash = HashFile(mallSource);
        foreach (var pair in new[] { (businessSchema, businessHash), (mallSchema, mallHash) })
        {
            await using var ready = new NpgsqlCommand($"UPDATE {Q(pair.Item1)}.runtime_migration SET status='ready',source_sha256=$1,migrated_at=CURRENT_TIMESTAMP WHERE singleton=1 AND status='empty';", connection, transaction);
            ready.Parameters.AddWithValue(pair.Item2);
            if (await ready.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidDataException("Migration readiness marker changed unexpectedly.");
        }
        await transaction.CommitAsync(cancellationToken);
        PostgresRuntimeSchema.RequireReady(target);
        PostgresRuntimeSchema.RequireReady(mall, mall: true);
        return new(businessSchema, mallSchema, businessHash, mallHash, reports.AsReadOnly());
    }

    public static async Task<IReadOnlyList<PostgresTableVerification>> VerifyAsync(PostgresDatabaseOptions options,
        string schema, string sourcePath, bool mall, CancellationToken cancellationToken = default)
    {
        await using var target = BusinessDatabaseTarget.Postgres(options, schema);
        PostgresRuntimeSchema.RequireReady(target, mall);
        using var source = Source(sourcePath, mall ? 0 : BusinessDatabase.SchemaVersion);
        await using var lease = await target.Pool!.RentAsync(cancellationToken);
        await using var tx = await lease.Connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        await Execute(lease.Connection, tx, "SET TRANSACTION READ ONLY;", cancellationToken);
        var results = new List<PostgresTableVerification>();
        foreach (var table in Tables(source))
        {
            var expected = Digest(source, table);
            var columns = string.Join(',', table.Columns.Select(c => Q(c.Name)));
            await using var command = new NpgsqlCommand($"SELECT {columns} FROM {Q(schema)}.{Q(table.Name)};", lease.Connection, tx);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (Digest(reader, table) != expected) throw new InvalidDataException($"Verification mismatch: {schema}.{table.Name}.");
            results.Add(new(schema, table.Name, expected.Count, expected.Hash));
        }
        await tx.CommitAsync(cancellationToken);
        return results;
    }

    // Offline rollback export. Both output databases describe one PG snapshot; partial output is never marked ready.
    // The caller must stop game/GM writers before exporting and activation is a separate explicit operation.
    public static async Task<IReadOnlyList<PostgresTableVerification>> ExportPairAsync(PostgresDatabaseOptions options,
        string businessSchema, string mallSchema, string baselineDirectory, string destinationDirectory,
        CancellationToken token = default)
    {
        if (Directory.Exists(destinationDirectory)) throw new InvalidDataException("Rollback export destination must be new.");
        Directory.CreateDirectory(destinationDirectory);
        await using var target = BusinessDatabaseTarget.Postgres(options, businessSchema);
        PostgresRuntimeSchema.RequireReady(target); PostgresRuntimeSchema.RequireReady(target.WithSchema(mallSchema), mall: true);
        await using var lease = await target.Pool!.RentAsync(token);
        await using var snapshot = await lease.Connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, token);
        await Execute(lease.Connection, snapshot, "SET TRANSACTION READ ONLY;", token);
        var reports = new List<PostgresTableVerification>();
        foreach (var pair in new[] { (Schema: businessSchema, File: "impact.db", Version: BusinessDatabase.SchemaVersion), (Schema: mallSchema, File: "mall.db", Version: 0) })
        {
            using var baseline = Source(Path.Combine(baselineDirectory, pair.File), pair.Version);
            using var output = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(destinationDirectory, pair.File), ForeignKeys = true, Pooling = false }.ToString());
            output.Open(); baseline.BackupDatabase(output);
            using var transaction = output.BeginTransaction();
            // An old rollback baseline must not silently omit current quota history.
            var isMall = pair.File == "mall.db";
            await using (var quotaShape = new NpgsqlCommand("SELECT to_regclass($1);", lease.Connection, snapshot))
            {
                quotaShape.Parameters.AddWithValue($"{Q(pair.Schema)}.{Q(isMall ? "mall_purchase_limit_rules" : "item_mall_purchase_limit_usage")}");
                if (await quotaShape.ExecuteScalarAsync(token) is not null and not DBNull)
                    PostgresMallLimitSchema.InstallCompatibility(output, transaction, isMall);
            }
            if (!isMall)
            {
                await using var healthShape = new NpgsqlCommand("SELECT to_regclass($1);", lease.Connection, snapshot);
                healthShape.Parameters.AddWithValue($"{Q(pair.Schema)}.character_health_checkpoint_receipts");
                if (await healthShape.ExecuteScalarAsync(token) is not null and not DBNull)
                    PostgresHealthCheckpointSchema.Create(output, transaction);
            }
            var tables = Tables(output, transaction);
            using var sql = output.CreateCommand(); sql.Transaction = transaction;
            sql.CommandText = "SELECT name,sql FROM sqlite_master WHERE type='trigger';";
            var triggers = new List<(string Name, string Sql)>();
            using (var reader = sql.ExecuteReader()) while (reader.Read()) triggers.Add((reader.GetString(0), reader.GetString(1)));
            foreach (var trigger in triggers) { sql.CommandText = $"DROP TRIGGER {Q(trigger.Name)};"; sql.ExecuteNonQuery(); }
            foreach (var table in tables.Reverse()) { sql.CommandText = $"DELETE FROM {Q(table.Name)};"; sql.ExecuteNonQuery(); }
            foreach (var table in tables)
            {
                var columns = string.Join(',', table.Columns.Select(c => Q(c.Name)));
                await using var read = new NpgsqlCommand($"SELECT {columns} FROM {Q(pair.Schema)}.{Q(table.Name)};", lease.Connection, snapshot);
                await using (var rows = await read.ExecuteReaderAsync(token))
                {
                    sql.CommandText = $"INSERT INTO {Q(table.Name)}({columns}) VALUES({string.Join(',', table.Columns.Select((_, index) => "@p" + index))});";
                    sql.Parameters.Clear();
                    for (var index = 0; index < table.Columns.Length; index++) sql.Parameters.AddWithValue("@p" + index, DBNull.Value);
                    while (await rows.ReadAsync(token))
                    {
                        for (var index = 0; index < table.Columns.Length; index++) sql.Parameters[index].Value = rows.IsDBNull(index) ? DBNull.Value : rows.GetValue(index);
                        sql.ExecuteNonQuery();
                    }
                }
                var exported = Digest(output, table, transaction);
                await using (var rows = await read.ExecuteReaderAsync(token))
                    if (Digest(rows, table) != exported) throw new InvalidDataException($"Rollback export mismatch: {pair.Schema}.{table.Name}.");
                reports.Add(new(pair.Schema, table.Name, exported.Count, exported.Hash));
                sql.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name=@table;";
                sql.Parameters.Clear(); sql.Parameters.AddWithValue("@table", table.Name);
                if (((string)sql.ExecuteScalar()!).Contains("AUTOINCREMENT", StringComparison.OrdinalIgnoreCase))
                {
                    sql.CommandText = "SELECT name FROM pragma_table_info(@table) WHERE pk=1;";
                    var identityColumn = (string)sql.ExecuteScalar()!;
                    await using var sequence = new NpgsqlCommand("SELECT pg_sequence_last_value(pg_get_serial_sequence($1,$2)::regclass);", lease.Connection, snapshot);
                    sequence.Parameters.AddWithValue($"{Q(pair.Schema)}.{Q(table.Name)}"); sequence.Parameters.AddWithValue(identityColumn);
                    var last = await sequence.ExecuteScalarAsync(token);
                    if (last is long value)
                    {
                        sql.CommandText = "UPDATE sqlite_sequence SET seq=max(seq,@seq) WHERE name=@table;";
                        sql.Parameters.AddWithValue("@seq", value); sql.ExecuteNonQuery();
                    }
                }
            }
            foreach (var trigger in triggers) { sql.CommandText = trigger.Sql; sql.ExecuteNonQuery(); }
            sql.CommandText = "PRAGMA foreign_key_check;";
            using (var reader = sql.ExecuteReader()) if (reader.Read()) throw new InvalidDataException("Rollback export has a foreign key violation.");
            transaction.Commit();
        }
        await snapshot.CommitAsync(token);
        await File.WriteAllTextAsync(Path.Combine(destinationDirectory, "verified-export.json"), JsonSerializer.Serialize(reports), token);
        return reports.AsReadOnly();
    }

    private static SqliteConnection Source(string path, int version)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(path), Mode = SqliteOpenMode.ReadOnly }.ToString());
        db.Open();
        try
        {
            using var command = db.CreateCommand(); command.CommandText = "PRAGMA user_version;";
            var sourceVersion = Convert.ToInt32(command.ExecuteScalar());
            var normalizeLegacy = sourceVersion == 22 && version == BusinessDatabase.SchemaVersion;
            if (sourceVersion != version && !normalizeLegacy) throw new InvalidDataException("Migration source schema version differs.");
            command.CommandText = "PRAGMA integrity_check;";
            if ((string?)command.ExecuteScalar() != "ok") throw new InvalidDataException("Migration source integrity check failed.");
            command.CommandText = "PRAGMA foreign_key_check;";
            using (var reader = command.ExecuteReader())
                if (reader.Read()) throw new InvalidDataException("Migration source foreign key check failed.");
            if (normalizeLegacy)
            {
                // Historical input stays immutable. Normalize only an isolated in-memory backup.
                var normalized = new SqliteConnection("Data Source=:memory:;Foreign Keys=True;Pooling=False");
                normalized.Open();
                try
                {
                    db.BackupDatabase(normalized);
                    using var tx = normalized.BeginTransaction();
                    CharacterProfilePersistenceSchema.Migrate(normalized, tx);
                    using var marker = normalized.CreateCommand(); marker.Transaction = tx;
                    marker.CommandText = "PRAGMA user_version=23;"; marker.ExecuteNonQuery(); tx.Commit();
                    db.Dispose(); return normalized;
                }
                catch { normalized.Dispose(); throw; }
            }
            return db;
        }
        catch { db.Dispose(); throw; }
    }
    private static bool ReviewedInventory(Table[] tables, bool mall)
    {
        string[] additions = mall ? ["mall_purchase_limit_rules", "mall_product_limit_bindings"]
            : ["item_mall_purchase_limit_usage", "item_mall_order_limits"];
        var present = tables.Count(t => additions.Contains(t.Name, StringComparer.Ordinal));
        var healthReceipts = mall ? 0 : tables.Count(t => t.Name == "character_health_checkpoint_receipts");
        return present is 0 or 2 && tables.Length - present - healthReceipts == (mall ? 5 : 43);
    }

    private static Table[] Tables(SqliteConnection db, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
        var names = new List<string>();
        using (var reader = command.ExecuteReader()) while (reader.Read()) names.Add(reader.GetString(0));
        var remaining = new List<Table>();
        foreach (var name in names)
        {
            command.CommandText = $"PRAGMA table_xinfo({Q(name)});";
            var columns = new List<Column>();
            using (var reader = command.ExecuteReader())
                while (reader.Read())
                {
                    if (reader.GetInt32(6) != 0) throw new InvalidDataException("Generated source columns require an explicit migration mapping.");
                    var column = reader.GetString(1);
                    columns.Add(new(column, reader.GetString(2).ToUpperInvariant(), JsonColumns.Contains(column)));
                }
            command.CommandText = $"PRAGMA foreign_key_list({Q(name)});";
            var parents = new HashSet<string>();
            using (var reader = command.ExecuteReader()) while (reader.Read()) parents.Add(reader.GetString(2));
            remaining.Add(new(name, columns.ToArray(), parents.ToArray()));
        }
        var ordered = new List<Table>();
        while (remaining.Count != 0)
        {
            var ready = remaining.Where(t => t.Parents.All(p => p == t.Name || ordered.Any(o => o.Name == p))).ToArray();
            if (ready.Length == 0) throw new InvalidDataException("Source foreign keys require an explicit cyclic mapping.");
            ordered.AddRange(ready); foreach (var table in ready) remaining.Remove(table);
        }
        return ordered.ToArray();
    }
    private static (long Count, string Hash) Digest(SqliteConnection db, Table table, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand(); command.CommandText = $"SELECT {string.Join(',', table.Columns.Select(c => Q(c.Name)))} FROM {Q(table.Name)};";
        command.Transaction = transaction;
        using var reader = command.ExecuteReader(); return Digest(reader, table);
    }
    private static (long Count, string Hash) Digest(DbDataReader reader, Table table)
    {
        var hashes = new List<string>();
        while (reader.Read())
        {
            using var row = new MemoryStream();
            using var writer = new BinaryWriter(row, Encoding.UTF8, true);
            for (var index = 0; index < table.Columns.Length; index++)
            {
                if (reader.IsDBNull(index)) { writer.Write((byte)0); continue; }
                writer.Write((byte)1); var column = table.Columns[index];
                if (column.Json) { using var json = JsonDocument.Parse(reader.GetString(index)); writer.Write(CanonicalJson(json.RootElement)); }
                else if (column.Type == "INTEGER") writer.Write(Convert.ToInt64(reader.GetValue(index), CultureInfo.InvariantCulture));
                else if (column.Type == "REAL") writer.Write(Convert.ToDouble(reader.GetValue(index), CultureInfo.InvariantCulture));
                else if (column.Type == "BLOB") { var bytes = (byte[])reader.GetValue(index); writer.Write(bytes.Length); writer.Write(bytes); }
                else writer.Write(reader.GetString(index));
            }
            hashes.Add(Convert.ToHexString(SHA256.HashData(row.ToArray())));
        }
        hashes.Sort(StringComparer.Ordinal);
        return (hashes.Count, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', hashes)))));
    }
#endif
    internal static string CanonicalJson(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(',', value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => JsonSerializer.Serialize(p.Name) + ":" + CanonicalJson(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(CanonicalJson)) + "]",
        JsonValueKind.Number => Number(value.GetRawText()),
        JsonValueKind.String => JsonSerializer.Serialize(value.GetString()),
        _ => value.GetRawText()
    };
    private static string Number(string raw)
    {
        var parts = raw.ToLowerInvariant().Split('e'); var coefficient = parts[0];
        var exponent = parts.Length == 2 ? BigInteger.Parse(parts[1], CultureInfo.InvariantCulture) : BigInteger.Zero;
        var point = coefficient.IndexOf('.');
        if (point >= 0) { exponent -= coefficient.Length - point - 1; coefficient = coefficient.Remove(point, 1); }
        var number = BigInteger.Parse(coefficient, CultureInfo.InvariantCulture);
        if (number.IsZero) return "0";
        while (number % 10 == 0) { number /= 10; exponent++; }
        return number.ToString(CultureInfo.InvariantCulture) + "e" + exponent.ToString(CultureInfo.InvariantCulture);
    }
#if HXSY_SQLITE_COMPATIBILITY
    private static Task<int> Execute(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, CancellationToken token)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        // The async caller must own command until completion.
        return ExecuteOwned(command, token);
    }
    private static async Task<int> ExecuteOwned(NpgsqlCommand command, CancellationToken token)
    { using (command) return await command.ExecuteNonQueryAsync(token); }
    private static string Q(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    private static string HashFile(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
#endif
}
