using System.Data;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Impact.Server.Persistence.Postgres;

// Own once at the composition root. Domain stores receive a transaction, never this pool.
// This provider is opt-in and is deliberately not wired into the running SQLite game host yet.
public sealed class PostgresDatabase : IAsyncDisposable
{
    private readonly PostgresConnectionPool pool;
    private readonly PostgresDatabaseOptions options;
    private bool disposed;

    public PostgresDatabase(PostgresDatabaseOptions options, string schema)
    {
        this.options = options;
        pool = new(options, schema);
    }

    public Task<T> ReadAsync<T>(IReadOnlyList<PostgresCharacterOwner> owners,
        Func<PostgresTransaction, Task<T>> action, CancellationToken cancellationToken = default)
        => ExecuteAsync(new(owners), false, action, cancellationToken);

    public Task<T> WriteAsync<T>(PostgresWriteScope scope, Func<PostgresTransaction, Task<T>> action,
        CancellationToken cancellationToken = default) => ExecuteAsync(scope, true, action, cancellationToken);

    public Task<T> WriteIdempotentAsync<T>(PostgresWriteScope scope, long receiptCharacterId, Guid operationId,
        string fingerprint, Func<PostgresTransaction, Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (operationId == Guid.Empty || string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 256)
            throw new InvalidDataException("PG asset operation needs a stable ID and versioned request fingerprint.");
        return WriteAsync(scope, async context =>
        {
            context.RequireCharacter(receiptCharacterId, true);
            using (var command = context.Command("SELECT fingerprint,result_json::text FROM asset_operation_receipts WHERE character_id=$1 AND operation_id=$2;"))
            {
                command.Parameters.AddWithValue(receiptCharacterId);
                command.Parameters.AddWithValue(operationId);
                await using var reader = await command.ExecuteReaderAsync(context.CancellationToken);
                if (await reader.ReadAsync(context.CancellationToken))
                {
                    if (reader.GetString(0) != fingerprint) throw new InvalidDataException("PG operation ID was reused with a different request.");
                    return JsonSerializer.Deserialize<T>(reader.GetString(1))
                        ?? throw new InvalidDataException("PG stored operation receipt is invalid.");
                }
            }
            var result = await action(context);
            if (result is null) throw new InvalidDataException("PG asset receipt cannot be null.");
            using var insert = context.Command("INSERT INTO asset_operation_receipts(character_id,operation_id,fingerprint,result_json) VALUES($1,$2,$3,$4);", true);
            insert.Parameters.AddWithValue(receiptCharacterId);
            insert.Parameters.AddWithValue(operationId);
            insert.Parameters.AddWithValue(fingerprint);
            insert.Parameters.AddWithValue(NpgsqlDbType.Jsonb, JsonSerializer.Serialize(result));
            await insert.ExecuteNonQueryAsync(context.CancellationToken);
            return result;
        }, cancellationToken);
    }

    private async Task<T> ExecuteAsync<T>(PostgresWriteScope scope, bool write,
        Func<PostgresTransaction, Task<T>> action, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        // Copy caller-owned lists before awaiting; authorization and lock order must not change in flight.
        var owners = scope.Characters.OrderBy(o => o.CharacterId).ToArray();
        var accountLocks = (scope.AccountLocks ?? []).Distinct().Order().ToArray();
        if (owners.Length == 0 || owners.Any(o => o.AccountId <= 0 || o.CharacterId <= 0) ||
            owners.Select(o => o.CharacterId).Distinct().Count() != owners.Length || accountLocks.Any(id => id <= 0) ||
            accountLocks.Any(id => !owners.Any(o => o.AccountId == id)))
            throw new InvalidDataException("PG transaction owner scope is invalid.");
        var commitStarted = false;
        PostgresTransaction? context = null;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(options.OperationTimeoutSeconds));
        try
        {
            await using var lease = await pool.RentAsync(budget.Token);
            var connection = lease.Connection;
            await using var transaction = await connection.BeginTransactionAsync(
                write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, budget.Token);
            context = new(connection, transaction, owners, write, budget.Token);
            if (!write)
            {
                using var readOnly = context.Command("SET TRANSACTION READ ONLY;");
                await readOnly.ExecuteNonQueryAsync(budget.Token);
            }
            using (var setup = context.Command("SELECT set_config('lock_timeout',$1,true);"))
            {
                setup.Parameters.AddWithValue($"{options.LockTimeoutMilliseconds}ms");
                await setup.ExecuteNonQueryAsync(budget.Token);
            }
            foreach (var account in write ? accountLocks : [])
            {
                using var command = context.Command("SELECT id FROM accounts WHERE id=$1 FOR UPDATE;");
                command.Parameters.AddWithValue(account);
                if (await command.ExecuteScalarAsync(budget.Token) is null) throw new InvalidDataException("PG account does not exist.");
            }
            foreach (var owner in owners)
            {
                using var command = context.Command("SELECT id FROM characters WHERE id=$1 AND account_id=$2" + (write ? " FOR UPDATE;" : ";"));
                command.Parameters.AddWithValue(owner.CharacterId);
                command.Parameters.AddWithValue(owner.AccountId);
                if (await command.ExecuteScalarAsync(budget.Token) is null) throw new InvalidDataException("PG character ownership differs.");
            }
            var result = await action(context);
            context.Close();
            // The callback's result must not be published until Commit succeeds.
            commitStarted = true;
            await transaction.CommitAsync(budget.Token);
            return result;
        }
        catch (Exception error) when (error is NpgsqlException or OperationCanceledException or TimeoutException)
        {
            throw new PostgresDatabaseException(PostgresDatabaseException.Classify(error, commitStarted), error);
        }
        finally
        {
            context?.Close();
        }
    }

    // The owning host must first stop admission and await its in-flight operations before disposal.
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await pool.DisposeAsync();
    }
}
