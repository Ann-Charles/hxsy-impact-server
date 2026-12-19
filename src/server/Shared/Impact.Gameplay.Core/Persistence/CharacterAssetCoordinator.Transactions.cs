using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    internal async Task<T> ExecuteStrictStorageAsync<T>(long character, string operation, Func<T> execute)
    {
        using var reservation = await ReserveTransactionAsync(character).ConfigureAwait(false);
        return await work.Queue(character, true, () =>
        {
            using var active = reservation?.Activate();
            return execute();
        }, operation, retainCompletion: true).ConfigureAwait(false);
    }
    private readonly AsyncLocal<CharacterAssetTransactionReservation?> reservedTransaction = new();

    // The active strict stage may preserve its already-drained baseline only
    // when every submitted asset root has a rolled-back rejection or an
    // actually installed committed inventory result. Unknowns still invalidate.
    internal Action? TrackStrictArchiveCall(long character, Guid operation)
    {
        var reservation = reservedTransaction.Value;
        if (reservation is null) return null;
        reservation.RequireActive(character);
        return reservation.TrackArchiveCall(operation);
    }

    // Reserve and drain this role before dispatching synchronous SQL. Waiting
    // here owns neither a database connection nor a shared execution worker.
    internal async Task<CharacterAssetTransactionReservation?> ReserveTransactionAsync(long character,
        CancellationToken cancellationToken = default, bool invalidateAssets = true)
    {
        while (true)
        {
            if (InternalOperation || !entries.TryGetValue(character, out var entry)) return null;
            if (commands.HasQuarantinedOwner(new(entry.Account, entry.Character)))
                throw new CharacterAssetVersionConflictException("Storage reservation cannot bypass unresolved role execution.");
            await entry.Strict.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (Gate(entry))
                {
                    if (entry.Retired) { entry.Strict.Release(); continue; }
                    RequireAuthority(entry);
                    if (entry.CommonPending is not null)
                        throw new CharacterAssetUnavailableException("Strict asset work must resolve only this character's original common operation before reservation.");
                    entry.Paused = true;
                }
                await FlushEntry(entry).WaitAsync(cancellationToken).ConfigureAwait(false);
                var scope = new TransactionScope(entry, invalidateAssets);
                return new(this, character, scope, () =>
                {
                    lock (Gate(entry))
                    {
                        if (!ReferenceEquals(entries.GetValueOrDefault(character), entry) || entry.Retired)
                            throw new CharacterAssetUnavailableException("Reserved asset owner was replaced.");
                        RequireAuthority(entry);
                    }
                }, scope.PreserveUnchangedBaseline);
            }
            catch { lock (Gate(entry)) entry.Paused = false; entry.Strict.Release(); throw; }
        }
    }

    private static void RequireAuthority(Entry entry)
    {
        if (entry.Quarantined || entry.LeaseUntil <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            throw new CharacterAssetVersionConflictException("Strict asset mutation lost its owner lease/version authority.");
    }

    private bool BorrowTransaction(long character)
    {
        if (reservedTransaction.Value is not { } reservation) return false;
        reservation.RequireActive(character);
        return true;
    }

    // This capability is role-specific and is activated only around one
    // synchronous stage. It does not mark the stage as an internal asset save:
    // the ordinary database row lock and owner authorization still run.
    internal sealed class CharacterAssetTransactionReservation : IDisposable
    {
        private readonly CharacterAssetCoordinator owner;
        private readonly long character;
        private readonly IDisposable scope;
        private readonly Action validate;
        private readonly Action preserveBaseline;
        private readonly Dictionary<Guid, bool> archiveOutcomes = new();
        private bool purePlanningRefused;
        private int disposed;
        internal long DeadlineTick { get; } = Environment.TickCount64 + 5000;

        internal CharacterAssetTransactionReservation(CharacterAssetCoordinator owner, long character,
            IDisposable scope, Action validate, Action preserveBaseline)
        { this.owner = owner; this.character = character; this.scope = scope; this.validate = validate;
            this.preserveBaseline = preserveBaseline; }

        internal Action TrackArchiveCall(Guid operation)
        {
            // Track attempts, not only rejected replies: an earlier unknown or
            // committed operation must not be hidden by a later refusal.
            archiveOutcomes[operation] = false;
            return () => { RequireActive(character); archiveOutcomes[operation] = true; };
        }

        internal void InventoryInstalled(Guid operation)
        {
            RequireActive(character);
            if (!archiveOutcomes.ContainsKey(operation))
                throw new InvalidDataException("Inventory installation has no original strict transaction attempt.");
            archiveOutcomes[operation] = true;
        }

        internal void PurePlanningRefused()
        {
            RequireActive(character);
            // This is a no-I/O planning proof, never an Archive receipt. Any
            // earlier or later storage attempt keeps its existing outcome rule.
            if (archiveOutcomes.Count == 0) purePlanningRefused = true;
        }

        internal void RequireActive(long requestedCharacter)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            if (requestedCharacter != character)
                throw new InvalidOperationException("Reserved transaction cannot be borrowed by another character.");
            validate();
        }

        internal IDisposable Activate()
        {
            RequireActive(character);
            var previous = owner.reservedTransaction.Value;
            if (previous is not null && !ReferenceEquals(previous, this))
                throw new InvalidOperationException("Another character transaction reservation is already active.");
            var currentAttempt = CharacterPersistenceWorkPool.CurrentAttempt;
            if (currentAttempt is not null && currentAttempt.CharacterId != character)
                throw new InvalidOperationException("Persistence worker belongs to another character.");
            var attempt = CharacterPersistenceWorkPool.EnterAttempt(currentAttempt
                ?? new(character, PostgresWorkClass.Foreground, DeadlineTick));
            owner.reservedTransaction.Value = this;
            return new Activation(owner, previous, attempt);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            if (purePlanningRefused && archiveOutcomes.Count == 0
                || archiveOutcomes.Count > 0 && archiveOutcomes.Values.All(rejected => rejected)) preserveBaseline();
            scope.Dispose();
        }

        private sealed class Activation(CharacterAssetCoordinator owner,
            CharacterAssetTransactionReservation? previous, IDisposable attempt) : IDisposable
        {
            private bool disposed;
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                owner.reservedTransaction.Value = previous;
                attempt.Dispose();
            }
        }
    }
}
