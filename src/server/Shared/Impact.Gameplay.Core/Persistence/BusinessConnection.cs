using System.Data;
using System.Data.Common;
using System.Globalization;
using Impact.Server.Persistence.Postgres;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif
using Npgsql;
using NpgsqlTypes;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// Provider transport only: no SQL rewriting, implicit business retries, extra commits or global registry.
public sealed class BusinessConnection : IDisposable
{
    internal DbConnection Native { get; }
    private readonly PostgresConnectionPool.Lease? lease;
    private readonly IDisposable? assetAdmission;
    private readonly IDisposable? characterScope;
    internal long? ReservedCharacterId { get; }
    internal long? ScheduledCharacterId { get; }
    internal BusinessDatabaseTarget? Target { get; }
    private readonly bool owns;
    private readonly bool readOnly;
    private readonly int? lockTimeoutMilliseconds;
    private bool sessionPrepared;
    public int DefaultTimeout { get; set; } = -1;
    internal CancellationTokenSource? Budget { get; }
    public bool IsPostgres => Native is NpgsqlConnection;
    internal int ExecutedCommands { get; private set; }
    internal void RecordCommand() => ExecutedCommands++;
    internal void InvalidatePreparation() => sessionPrepared = false;
    public CancellationToken CancellationToken => Budget?.Token ?? CancellationToken.None;
    internal BusinessConnection(DbConnection native, BusinessDatabaseTarget? target, bool owns,
        PostgresConnectionPool.Lease? lease = null, CancellationTokenSource? budget = null, bool readOnly = false,
        IDisposable? assetAdmission = null, IDisposable? characterScope = null, long? reservedCharacterId = null,
        int? lockTimeoutMilliseconds = null, long? scheduledCharacterId = null)
    { Native = native; Target = target; this.owns = owns; this.lease = lease; Budget = budget; this.readOnly = readOnly;
        this.assetAdmission = assetAdmission; this.characterScope = characterScope; ReservedCharacterId = reservedCharacterId;
        this.lockTimeoutMilliseconds = lockTimeoutMilliseconds; ScheduledCharacterId = scheduledCharacterId; }
#if HXSY_SQLITE_COMPATIBILITY
    public static implicit operator BusinessConnection(SqliteConnection sqlite) => new(sqlite, null, false);
    public static implicit operator SqliteConnection(BusinessConnection connection)
        => connection.Native as SqliteConnection ?? throw new InvalidOperationException("PG business connection cannot be used as a SQLite connection.");
#endif
    public BusinessCommand CreateCommand()
    {
        BusinessDatabase.RequireNoMemoryIO();
        if (!Impact.Server.Persistence.Archive.ArchiveBusinessUnitOfWork.Prepare(this))
        PrepareSession();
        var command = Native.CreateCommand();
        if (DefaultTimeout >= 0) command.CommandTimeout = DefaultTimeout;
        return new(command, this);
    }
    // Prepare a rented connection once, piggybacking on transaction preparation
    // when possible. Pool reset remains enabled; every new lease sets its schema.
    private void PrepareSession(BusinessTransaction? transaction = null, bool queryOnly = false)
    {
        if (!IsPostgres || sessionPrepared && !queryOnly) return;
        using var setup = Native.CreateCommand();
        setup.Transaction = transaction?.Native;
        var session = sessionPrepared ? "" :
            $"SET search_path TO \"{Target!.Schema}\",pg_catalog; SET default_transaction_read_only={(readOnly ? "on" : "off")}; SET lock_timeout='{lockTimeoutMilliseconds ?? Target.Pool!.Options.LockTimeoutMilliseconds}ms';";
        setup.CommandText = session + (queryOnly ? " SET TRANSACTION READ ONLY;" : "");
        try
        {
            setup.ExecuteNonQueryAsync(CancellationToken).GetAwaiter().GetResult();
            sessionPrepared = true;
        }
        catch (NpgsqlException error)
        { throw new PostgresDatabaseException(PostgresDatabaseException.Classify(error, false), error); }
    }
    public BusinessTransaction BeginTransaction(bool deferred = false, bool readOnly = false)
    {
        BusinessDatabase.RequireNoMemoryIO();
        var queryOnly = this.readOnly || readOnly;
        if (Impact.Server.Persistence.Archive.ArchiveBusinessUnitOfWork.BorrowTransaction(this, queryOnly) is { } borrowed)
            return borrowed;
#if HXSY_SQLITE_COMPATIBILITY
        DbTransaction native = Native is SqliteConnection sqlite ? sqlite.BeginTransaction(deferred)
            : ((NpgsqlConnection)Native).BeginTransaction(queryOnly ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted);
#else
        DbTransaction native = ((NpgsqlConnection)Native).BeginTransaction(queryOnly ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted);
#endif
        var transaction = new BusinessTransaction(native, this, queryOnly);
        try
        {
            PrepareSession(transaction, queryOnly);
            return transaction;
        }
        catch { transaction.Dispose(); throw; }
    }
    public void Dispose()
    {
        BusinessDatabase.RequireNoMemoryIO();
        if (!owns) return;
        try { if (lease is not null) lease.Dispose(); else Native.Dispose(); }
        finally { Budget?.Dispose(); assetAdmission?.Dispose(); characterScope?.Dispose(); }
    }
    internal static bool Same(BusinessConnection a, BusinessConnection b) => ReferenceEquals(a.Native, b.Native);
    public static bool operator ==(BusinessConnection? a, BusinessConnection? b)
        => ReferenceEquals(a, b) || a is not null && b is not null && Same(a, b);
    public static bool operator !=(BusinessConnection? a, BusinessConnection? b) => !(a == b);
    public override bool Equals(object? obj) => obj is BusinessConnection connection && this == connection;
    public override int GetHashCode() => Native.GetHashCode();
}

public sealed class BusinessTransaction : IDisposable
{
    private readonly bool ownsNative;
    private readonly string? savepoint;
    private readonly long[]? previousOwners;
    private readonly long[]? previousAccounts;
    internal DbTransaction Native { get; }
    public BusinessConnection? Connection { get; }
    public bool ReadOnly { get; }
    private bool active = true;
    internal readonly Dictionary<long, long> CharacterOwners = new();
    internal readonly HashSet<long> AccountLocks = new();
    private readonly List<IDisposable> assetScopes = new();
    private readonly List<GroundTreasure> groundAdded = new();
    private readonly List<(SceneInstanceKey Scene, uint Actor)> groundRemoved = new();
    private readonly Dictionary<long, PendingSceneEventKinds> pendingSceneEvents = new();
    internal void RecordPendingSceneEvents(long character, PendingSceneEventKinds events)
    {
        RequireActive();
        if (ReadOnly) throw new InvalidOperationException("Scene events require a write transaction.");
        pendingSceneEvents[character] = pendingSceneEvents.GetValueOrDefault(character) | events;
    }
    internal void RecordGroundAdded(GroundTreasure treasure) { RequireActive(); groundAdded.Add(treasure); }
    internal void RecordGroundRemoved(SceneInstanceKey scene, uint actor) { RequireActive(); groundRemoved.Add((scene, actor)); }
    internal void LockCharacter(long characterId)
    {
        RequireActive();
        if (!Connection!.IsPostgres || ReadOnly || CharacterOwners.ContainsKey(characterId)) return;
        if (Connection.ScheduledCharacterId is { } scheduled && scheduled != characterId)
            throw new InvalidOperationException("Scheduled persistence cannot lock another character.");
        if (Connection.Target?.Assets is { } owner && !owner.InternalOperation && CharacterOwners.Keys.Any(id => id > characterId))
            throw new InvalidOperationException("Cross-character asset transactions must lock character IDs in ascending order.");
        if (Connection.ReservedCharacterId is { } reserved && characterId != reserved && CharacterOwners.Count == 0)
            throw new InvalidOperationException("The first character lock must match the reserved asset owner.");
        if (Connection.ReservedCharacterId != characterId && Connection.Target?.Assets is { } assets
            && assets.EnterTransaction(characterId, Connection.CancellationToken) is { } scope)
            assetScopes.Add(scope);
        using var command = Connection.CreateCommand(); command.Transaction = this;
        command.CommandText = "SELECT account_id FROM characters WHERE id=@id FOR UPDATE;";
        command.Parameters.AddWithValue("@id", characterId);
        CharacterOwners.Add(characterId, Convert.ToInt64(command.ExecuteScalar()
            ?? throw new InvalidDataException("Character does not exist.")));
        if (Connection.Target?.Assets is { InternalOperation: false } coordinator
            && coordinator.OwnerToken(characterId) is { } token)
            PostgresCharacterAssetPersistence.Authorize(Connection, this, characterId, token);
    }
    internal BusinessTransaction(DbTransaction transaction, BusinessConnection connection, bool readOnly = false,
        bool ownsNative = true, Dictionary<long, long>? owners = null, string? savepoint = null, HashSet<long>? accounts = null)
    { Native = transaction; Connection = connection; ReadOnly = readOnly; this.ownsNative = ownsNative;
        this.savepoint = savepoint;
        if (owners is not null) { CharacterOwners = owners; previousOwners=owners.Keys.ToArray(); }
        if (accounts is not null) { AccountLocks=accounts; previousAccounts=accounts.ToArray(); }
    }
    private void RestoreSavepointLocks()
    {
        Impact.Server.Persistence.Archive.ArchiveBusinessUnitOfWork.InvalidateSchema();
        if(previousOwners is not null) foreach(var id in CharacterOwners.Keys.Except(previousOwners).ToArray()) CharacterOwners.Remove(id);
        if(previousAccounts is not null) AccountLocks.IntersectWith(previousAccounts);
    }
#if HXSY_SQLITE_COMPATIBILITY
    public static implicit operator BusinessTransaction(SqliteTransaction sqlite)
        => new(sqlite, sqlite.Connection is { } connection ? connection : throw new InvalidOperationException("SQLite transaction is closed."));
    public static implicit operator SqliteTransaction(BusinessTransaction transaction)
        => transaction.Native as SqliteTransaction ?? throw new InvalidOperationException("PG business transaction cannot be used as SQLite.");
#endif
    internal void RequireActive()
    { if (!active) throw new InvalidOperationException("Business transaction is closed."); }
    public void Commit()
    {
        BusinessDatabase.RequireNoMemoryIO();
        RequireActive();
        try
        {
            if (!ownsNative)
            {
                if (savepoint is not null) Native.Release(savepoint);
                active = false; return;
            }
            if (Connection!.Target is { RuntimePublicationEnabled: true } target && (groundAdded.Count != 0 || groundRemoved.Count != 0))
                target.GroundTreasures.Commit(groundAdded, groundRemoved, Native.Commit);
            else Native.Commit();
            active = false;
            // The durable outbox remains recovery authority. A rollback or failed
            // commit never publishes; no observer can make a committed reward fail.
            if (Connection!.Target is { RuntimePublicationEnabled: true } committedTarget)
                foreach (var (character, events) in pendingSceneEvents)
                    committedTarget.SceneEvents.Publish(character, events);
        }
        catch (Exception error) when (Connection!.IsPostgres && error is NpgsqlException or OperationCanceledException or TimeoutException)
        { throw new PostgresDatabaseException(PostgresDatabaseException.Classify(error, ownsNative), error); }
    }
    public void Rollback()
    {
        BusinessDatabase.RequireNoMemoryIO(); RequireActive();
        if (!ownsNative && savepoint is not null) { Native.Rollback(savepoint); Native.Release(savepoint); RestoreSavepointLocks(); }
        else Native.Rollback();
        active = false; Connection!.InvalidatePreparation();
    }
    public void Dispose()
    {
        BusinessDatabase.RequireNoMemoryIO();
        if (!ownsNative)
        {
            if (active && savepoint is not null) { Native.Rollback(savepoint); Native.Release(savepoint); RestoreSavepointLocks(); }
            active = false; return;
        }
        if (active) Connection!.InvalidatePreparation();
        active = false;
        try { Native.Dispose(); }
        finally { for (var i = assetScopes.Count - 1; i >= 0; i--) assetScopes[i].Dispose(); assetScopes.Clear(); }
    }
}

public sealed class BusinessCommand : IDisposable
{
    private readonly DbCommand native;
    private readonly BusinessConnection connection;
    private BusinessTransaction? transaction;
    public BusinessParameters Parameters { get; }
    public bool IsPostgres => connection.IsPostgres;
    internal BusinessCommand(DbCommand native, BusinessConnection connection)
    { this.native = native; this.connection = connection; Parameters = new(native.Parameters, connection.IsPostgres); }
    public string CommandText { get => native.CommandText; set => native.CommandText = value; }
    public BusinessTransaction? Transaction
    {
        get => transaction;
        set { if (value is not null && value.Connection != connection) throw new ArgumentException("Business command transaction connection differs.");
            transaction = value; native.Transaction = value?.Native; }
    }
    private T Execute<T>(Func<T> operation)
    {
        BusinessDatabase.RequireNoMemoryIO();
        transaction?.RequireActive();
        connection.CancellationToken.ThrowIfCancellationRequested();
        connection.RecordCommand();
        try { return operation(); }
        catch (NpgsqlException error) { throw new PostgresDatabaseException(PostgresDatabaseException.Classify(error, false), error); }
    }
    public int ExecuteNonQuery() => Execute(() => connection.IsPostgres
        ? native.ExecuteNonQueryAsync(connection.CancellationToken).GetAwaiter().GetResult() : native.ExecuteNonQuery());
    public object? ExecuteScalar() => Execute(() => Normalize(connection.IsPostgres
        ? native.ExecuteScalarAsync(connection.CancellationToken).GetAwaiter().GetResult() : native.ExecuteScalar()));
    public BusinessDataReader ExecuteReader() => Execute(() => new BusinessDataReader(connection.IsPostgres
        ? native.ExecuteReaderAsync(connection.CancellationToken).GetAwaiter().GetResult() : native.ExecuteReader()));
    internal static object? Normalize(object? value) => value switch { bool boolean => boolean ? 1L : 0L, int number => (long)number, short number => (long)number, _ => value };
    public void Dispose() { BusinessDatabase.RequireNoMemoryIO(); native.Dispose(); }
}

public sealed class BusinessParameters(DbParameterCollection native, bool postgres)
{
    public void Clear() => native.Clear();
    public void AddWithValue(string name, object? value)
    {
        value ??= DBNull.Value;
#if HXSY_SQLITE_COMPATIBILITY
        if (!postgres) { ((SqliteParameterCollection)native).AddWithValue(name, value); return; }
#endif
        value = value switch { bool boolean => boolean ? 1L : 0L, byte number => (int)number, ushort number => (int)number, uint number => (long)number, Enum item => Convert.ToInt32(item, CultureInfo.InvariantCulture), _ => value };
        var parameter = new NpgsqlParameter { ParameterName = name, Value = value };
        if (value is DBNull) parameter.NpgsqlDbType = NpgsqlDbType.Unknown;
        native.Add(parameter);
    }
    public void AddJson(string name, string? value)
    {
        if (!postgres) { AddWithValue(name, value); return; }
        native.Add(new NpgsqlParameter(name, NpgsqlDbType.Jsonb) { Value = (object?)value ?? DBNull.Value });
    }
    public void AddNullableInt64(string name, long? value)
    {
        if (!postgres) { AddWithValue(name, value); return; }
        native.Add(new NpgsqlParameter(name, NpgsqlDbType.Bigint) { Value = (object?)value ?? DBNull.Value });
    }
}

public sealed class BusinessDataReader : IDisposable
{
    private readonly DbDataReader native;
    internal BusinessDataReader(DbDataReader native) => this.native = native;
#if HXSY_SQLITE_COMPATIBILITY
    public static implicit operator BusinessDataReader(SqliteDataReader sqlite) => new(sqlite);
#endif
    public bool Read() { BusinessDatabase.RequireNoMemoryIO(); return native.Read(); }
    public bool IsDBNull(int index) => native.IsDBNull(index);
    public long GetInt64(int index) => Convert.ToInt64(native.GetValue(index), CultureInfo.InvariantCulture);
    public int GetInt32(int index) => checked((int)GetInt64(index));
    public short GetInt16(int index) => checked((short)GetInt64(index));
    public byte GetByte(int index) => checked((byte)GetInt64(index));
    public float GetFloat(int index) => Convert.ToSingle(native.GetValue(index), CultureInfo.InvariantCulture);
    public double GetDouble(int index) => Convert.ToDouble(native.GetValue(index), CultureInfo.InvariantCulture);
    public bool GetBoolean(int index) => Convert.ToBoolean(native.GetValue(index), CultureInfo.InvariantCulture);
    public string GetString(int index) => native.GetString(index);
    public object GetValue(int index) => BusinessCommand.Normalize(native.GetValue(index))!;
    public T GetFieldValue<T>(int index) => native.GetFieldValue<T>(index);
    public object this[int index] => GetValue(index);
    public void Close() { BusinessDatabase.RequireNoMemoryIO(); native.Close(); }
    public void Dispose() { BusinessDatabase.RequireNoMemoryIO(); native.Dispose(); }
}
