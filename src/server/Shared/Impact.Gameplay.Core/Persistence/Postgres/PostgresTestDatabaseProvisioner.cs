using System.Text;
using Npgsql;

namespace Impact.Server.Persistence.Postgres;

// Only an explicitly invoked administrative tool uses this. No database drop or production migration.
public static class PostgresTestDatabaseProvisioner
{
    public static async Task CreateIfMissingAsync(PostgresDatabaseOptions options, CancellationToken cancellationToken = default)
    {
        var builder = options.Build();
        if (!options.AllowTestSchemaCreationAndCleanup || options.Database is "postgres" or "template0" or "template1" ||
            Encoding.UTF8.GetByteCount(options.Database) > 63 || options.Database.Contains('\0'))
            throw new InvalidDataException("PG setup requires an explicit independent test database name and test schema permission.");
        builder.Database = "postgres";
        builder.MaxPoolSize = 1;
        await using var source = NpgsqlDataSource.Create(builder);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM pg_database WHERE datname=$1);";
        command.Parameters.AddWithValue(options.Database);
        if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!) return;
        // PostgreSQL does not allow parameters for identifiers or CREATE DATABASE in a transaction.
        var quoted = "\"" + options.Database.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        command.Parameters.Clear();
        command.CommandText = $"CREATE DATABASE {quoted};";
        try { await command.ExecuteNonQueryAsync(cancellationToken); }
        catch (PostgresException error) when (error.SqlState == "42P04") { } // Another explicit setup won the creation race.
    }
}
