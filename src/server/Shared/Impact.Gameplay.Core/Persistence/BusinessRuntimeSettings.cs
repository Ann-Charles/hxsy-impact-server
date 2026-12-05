using System.Text.Json;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Persistence.Archive;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

// A host owns one pool; all business stores and the independent mall share that pool.
// A selected PG target must be ready. Configuration errors never fall back to SQLite.
public sealed class BusinessRuntimeSettings : IAsyncDisposable
{
    public BusinessDatabaseTarget Business { get; }
    public BusinessDatabaseTarget Mall { get; }
    public string Provider => Business.IsArchive ? "archive/postgresql" : Business.IsPostgres ? "postgresql" : "sqlite";
    private BusinessRuntimeSettings(BusinessDatabaseTarget business, BusinessDatabaseTarget mall)
    { Business = business; Mall = mall; }
    public static async Task<BusinessRuntimeSettings> LoadForGameAsync(string workspace,CancellationToken cancellationToken=default,string clientRole="game",
        Impact.Service.Contracts.ServiceInstanceIdentity? serviceIdentity=null, string? serviceBuildHash=null)
    {
        BusinessDatabaseAccessPolicy.RequireArchiveForGame();
        var gateway=await GameArchiveConfiguration.ConnectAsync(workspace,cancellationToken,clientRole,serviceIdentity,serviceBuildHash);
        return new(BusinessDatabaseTarget.Remote(gateway),BusinessDatabaseTarget.Remote(gateway.ForStore(ArchiveStoreKind.Mall)));
    }
    public static BusinessRuntimeSettings Load(string workspace)
    {
        var path = Path.Combine(workspace, "work", "runtime", "business-database.local.json");
        if (!File.Exists(path))
#if HXSY_SQLITE_COMPATIBILITY
            return new(Path.Combine(workspace, "work", "runtime", "sqlite", "impact.db"),
                Path.Combine(workspace, "work", "runtime", "sqlite", "mall.db"));
#else
            throw new FileNotFoundException("The runtime PostgreSQL configuration is required.", path);
#endif
        var config = JsonSerializer.Deserialize<Configuration>(File.ReadAllText(path), new JsonSerializerOptions
            { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
            ?? throw new InvalidDataException("Business database configuration is empty.");
        if (config.Provider != "postgresql") throw new InvalidDataException("Explicit business configuration requires postgresql.");
        var optionsPath = Path.GetFullPath(config.OptionsFile, workspace);
        var target = BusinessDatabaseTarget.Postgres(PostgresDatabaseOptions.Load(optionsPath), config.BusinessSchema);
        try
        {
            var mall = target.WithSchema(config.MallSchema);
            PostgresRuntimeSchema.RequireReady(target);
            PostgresRuntimeSchema.RequireReady(mall, mall: true);
            return new(target, mall);
        }
        catch { target.DisposeAsync().AsTask().GetAwaiter().GetResult(); throw; }
    }
    public ValueTask DisposeAsync() => Business.DisposeAsync();
    private sealed record Configuration(string Provider, string OptionsFile, string BusinessSchema, string MallSchema);
}
