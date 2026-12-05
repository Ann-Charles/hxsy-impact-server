using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace Impact.Server.Persistence.Postgres;

// One explicitly owned data source per database target. Never log this configuration or its connection string.
public sealed class PostgresDatabaseOptions
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 5432;
    public string Database { get; init; } = "";
    public string Username { get; init; } = "";
    public string Password { get; init; } = "";
    public string SslMode { get; init; } = "Prefer";
    public int MaximumPoolSize { get; init; } = 16;
    public int MaximumQueuedOperations { get; init; } = 32;
    // -1 derives reservations from MaximumPoolSize; 0 disables a lane.
    public int BackgroundPoolSize { get; init; } = -1;
    public int LeasePoolSize { get; init; } = -1;
    // Foreground keeps this minimum; the rest of its former reservation is
    // shared with background work. -1 derives a bounded minimum from the pool.
    public int MinimumForegroundPoolSize { get; init; } = -1;
    public int ConnectionTimeoutSeconds { get; init; } = 10;
    // Scheduled work returns a failed connection handshake to its fair queue;
    // it must not consume the whole role observation window in one Open.
    public int ScheduledOpenTimeoutMilliseconds { get; init; } = 1000;
    public int CommandTimeoutSeconds { get; init; } = 15;
    public int AdmissionTimeoutSeconds { get; init; } = 10;
    public int OperationTimeoutSeconds { get; init; } = 30;
    public int LockTimeoutMilliseconds { get; init; } = 5000;
    public bool AllowTestSchemaCreationAndCleanup { get; init; }

    public static PostgresDatabaseOptions Load(string path)
        => JsonSerializer.Deserialize<PostgresDatabaseOptions>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("PG configuration is empty.");

    internal NpgsqlConnectionStringBuilder Build(string? schema = null)
    {
        if (string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(Database) || string.IsNullOrWhiteSpace(Username))
            throw new InvalidDataException("PG host, database and username are required.");
        if (Port is < 1 or > 65535 || MaximumPoolSize is < 1 or > 1024 || MaximumQueuedOperations is < 0 or > 4096 ||
            BackgroundPoolSize is < -1 or > 1024 || LeasePoolSize is < -1 or > 1024 ||
            MinimumForegroundPoolSize is < -1 or 0 or > 1024 ||
            ConnectionTimeoutSeconds is < 1 or > 300 || CommandTimeoutSeconds is < 1 or > 300 ||
            ScheduledOpenTimeoutMilliseconds is < 10 or > 300000 ||
            AdmissionTimeoutSeconds is < 1 or > 300 || OperationTimeoutSeconds is < 1 or > 600 ||
            LockTimeoutMilliseconds is < 1 or > 300000)
            throw new InvalidDataException("PG pool or timeout configuration is outside its supported range.");
        _ = CapacityAllocation();
        if (!Enum.TryParse<Npgsql.SslMode>(SslMode, true, out var ssl) || !Enum.IsDefined(ssl))
            throw new InvalidDataException("PG SSL mode is invalid.");
        if (schema is not null) ValidateSchema(schema);
        return new NpgsqlConnectionStringBuilder
        {
            Host = Host, Port = Port, Database = Database, Username = Username, Password = Password,
            SslMode = ssl, Pooling = true, MaxPoolSize = MaximumPoolSize, MinPoolSize = 0,
            Timeout = ConnectionTimeoutSeconds, CommandTimeout = CommandTimeoutSeconds,
            SearchPath = schema is null ? "pg_catalog" : $"{schema},pg_catalog",
            ApplicationName = "hxsy-pg-foundation", IncludeErrorDetail = false
        };
    }

    internal (int Foreground, int Background, int Lease, int Shared) CapacityAllocation()
    {
        var background = BackgroundPoolSize < 0 ? (MaximumPoolSize >= 2 ? Math.Max(1, MaximumPoolSize / 4) : 0) : BackgroundPoolSize;
        var lease = LeasePoolSize < 0 ? (MaximumPoolSize >= 3 ? Math.Max(1, MaximumPoolSize / 8) : 0) : LeasePoolSize;
        if (background + lease >= MaximumPoolSize)
            throw new InvalidDataException("PG lane reservations must leave at least one foreground connection.");
        var availableForeground = MaximumPoolSize - background - lease;
        var foreground = MinimumForegroundPoolSize < 0
            ? Math.Min(availableForeground, Math.Max(1, MaximumPoolSize / 4)) : MinimumForegroundPoolSize;
        if (foreground > availableForeground)
            throw new InvalidDataException("PG foreground minimum exceeds the capacity left by background and lease reservations.");
        return (foreground, background, lease, availableForeground - foreground);
    }

    internal static void ValidateSchema(string schema)
    {
        if (!Regex.IsMatch(schema, "^[a-z][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant))
            throw new InvalidDataException("PG schema must be a lowercase identifier, at most 63 characters.");
    }

    public override string ToString() => "PostgresDatabaseOptions (credentials redacted)";
}
