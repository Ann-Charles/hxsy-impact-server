using Impact.Server.Persistence.Postgres;
using Impact.Server.Persistence.Archive;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

// Explicit provider and lifetime. Strings remain only as an implicit SQLite fixture/config convenience.
public sealed class BusinessDatabaseTarget : IAsyncDisposable
{
    public string? SqlitePath { get; }
    public string? Schema { get; }
    internal PostgresConnectionPool? Pool { get; }
    public IArchiveBusinessGateway? Archive { get; }
    public bool IsArchive => Archive is not null;
    internal bool RuntimePublicationEnabled { get; private init; } = true;
    private readonly bool ownsPool;
    private sealed class AssetSlot { internal CharacterAssetCoordinator? Coordinator; }
    private readonly AssetSlot assets;
    public CharacterAssetCoordinator? Assets => assets.Coordinator;
    public RuntimeHealthRegistry RuntimeHealth { get; }
    internal GroundTreasureProjection GroundTreasures { get; }
    internal SceneEventNotifications SceneEvents { get; }
    public bool IsPostgres => Pool is not null;
    internal string RewardJournalIdentity => Archive?.StorageIdentity ?? SqlitePath ??
        $"{Pool!.Options.Host}:{Pool.Options.Port}/{Pool.Options.Database}/{Schema}";
    private BusinessDatabaseTarget(string path) { SqlitePath = Path.GetFullPath(path); GroundTreasures = new(); SceneEvents = new(); assets = new(); RuntimeHealth = new(); }
    private BusinessDatabaseTarget(PostgresConnectionPool pool, string schema, bool ownsPool, GroundTreasureProjection? groundTreasures = null,
        SceneEventNotifications? sceneEvents = null, AssetSlot? assets = null, RuntimeHealthRegistry? runtimeHealth = null)
    {
        PostgresDatabaseOptions.ValidateSchema(schema);
        Pool = pool; Schema = schema; this.ownsPool = ownsPool;
        GroundTreasures = groundTreasures ?? new();
        SceneEvents = sceneEvents ?? new();
        this.assets = assets ?? new();
        RuntimeHealth = runtimeHealth ?? new();
    }
    public static BusinessDatabaseTarget Postgres(PostgresDatabaseOptions options, string schema)
    {
        if(BusinessDatabaseAccessPolicy.GameArchiveOnly)
            throw new InvalidOperationException("Game cannot construct a business PG pool; use the Archive target.");
        return new(new(options,schema),schema,true);
    }
    public static BusinessDatabaseTarget Remote(IArchiveBusinessGateway gateway)
        => new(gateway);
    private BusinessDatabaseTarget(IArchiveBusinessGateway gateway)
    {
        Archive = gateway; GroundTreasures = new(); SceneEvents = new(); assets = new(); RuntimeHealth = new();
        if (gateway is ArchiveBusinessGateway concrete) concrete.Bind(this);
        ownsPool = gateway.Store == ArchiveStoreKind.Business;
    }
    internal BusinessDatabaseTarget ForArchiveExecution()
        => new(Pool ?? throw new InvalidOperationException("Archive execution needs its local PG pool."),
            Schema!, false) { RuntimePublicationEnabled = false };
    public BusinessDatabaseTarget WithSchema(string schema)
        => new(Pool ?? throw new InvalidOperationException("A SQLite target has no PG schemas."), schema, false,
            schema == Schema ? GroundTreasures : null, schema == Schema ? SceneEvents : null, schema == Schema ? assets : null,
            schema == Schema ? RuntimeHealth : null);
    public bool SameDatabase(BusinessDatabaseTarget other)
        => IsArchive ? other.IsArchive && Archive!.StorageIdentity == other.Archive!.StorageIdentity
            : IsPostgres ? ReferenceEquals(Pool, other.Pool) && Schema == other.Schema
            : !other.IsPostgres && string.Equals(SqlitePath, other.SqlitePath, StringComparison.OrdinalIgnoreCase);
    public static implicit operator BusinessDatabaseTarget(string path) => new(path);
    public override string ToString() => IsArchive ? $"Archive {Archive!.Store}" : SqlitePath ?? $"PostgreSQL schema {Schema}";
    public CharacterAssetCoordinator EnableAssets(CharacterAssetOptions? options = null)
    {
        lock (assets)
        {
            if (assets.Coordinator is not null) return assets.Coordinator;
            if (Archive is { } remote)
            {
                var remotePolicy = options ?? new(PersistenceWorkers: remote.PersistenceWorkers);
                remotePolicy = remotePolicy with { MaximumLegacyConnections = remote.ForegroundCapacity,
                    MaximumLegacyQueuedConnections = remote.MaximumQueued };
                return assets.Coordinator = new(remote.CharacterPersistence, remotePolicy);
            }
            if (!PostgresCharacterAssetSchema.IsInstalled(this))
                throw new InvalidDataException("Install the explicit PG character asset upgrade before enabling memory purchases.");
            // Default save workers follow the background maximum, including
            // bounded sharing, so idle foreground capacity is actually usable.
            var policy = options ?? new(PersistenceWorkers: Math.Min(2, Pool!.ForegroundCapacity)
                + Math.Max(1, Pool.BackgroundCapacity));
            policy = policy with { MaximumLegacyConnections = Pool!.ForegroundCapacity,
                MaximumLegacyQueuedConnections = Pool.ForegroundQueueSize };
            return assets.Coordinator = new(new PostgresCharacterAssetPersistence(this), policy);
        }
    }
    public async ValueTask DisposeAsync()
    {
        if (!ownsPool) return;
        if (Assets is { } coordinator) await coordinator.DisposeAsync();
        if (Archive is { } remote) await remote.DisposeAsync();
        else await Pool!.DisposeAsync();
    }
}
