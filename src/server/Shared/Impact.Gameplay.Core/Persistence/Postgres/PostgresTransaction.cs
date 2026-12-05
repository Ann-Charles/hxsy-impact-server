using Npgsql;

namespace Impact.Server.Persistence.Postgres;

public readonly record struct PostgresCharacterOwner(long AccountId, long CharacterId);

// Optional account locks cover account-owned assets; character-only work never takes an account write lock.
public sealed record PostgresWriteScope(IReadOnlyList<PostgresCharacterOwner> Characters,
    IReadOnlyList<long>? AccountLocks = null);

public sealed class PostgresTransaction
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction transaction;
    private readonly HashSet<long> characters;
    private bool active = true;
    internal PostgresTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction,
        IEnumerable<PostgresCharacterOwner> owners, bool writable, CancellationToken cancellationToken)
    {
        this.connection = connection;
        this.transaction = transaction;
        characters = owners.Select(o => o.CharacterId).ToHashSet();
        IsWritable = writable;
        CancellationToken = cancellationToken;
    }

    public bool IsWritable { get; }
    internal CancellationToken CancellationToken { get; }
    internal NpgsqlCommand Command(string sql, bool mutation = false)
    {
        if (!active) throw new InvalidOperationException("PG transaction context is no longer active.");
        if (mutation && !IsWritable) throw new InvalidOperationException("PG read context cannot mutate state.");
        return new NpgsqlCommand(sql, connection, transaction);
    }

    internal void RequireCharacter(long characterId, bool mutation = false)
    {
        if (!active) throw new InvalidOperationException("PG transaction context is no longer active.");
        if (!characters.Contains(characterId)) throw new InvalidDataException("Character is outside the authorized PG transaction scope.");
        if (mutation && !IsWritable) throw new InvalidOperationException("PG read context cannot mutate state.");
    }

    internal void Close() => active = false;
}
