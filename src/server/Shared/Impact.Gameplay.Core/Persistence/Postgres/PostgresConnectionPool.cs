using Npgsql;

namespace Impact.Server.Persistence.Postgres;

internal enum PostgresWorkClass { Foreground, Background, Lease, Health }
public sealed record PostgresPoolLaneStatus(string WorkClass, int Capacity, int InUse, int Queued)
{
    public int ReservedCapacity { get; init; }
    public int ReservedInUse { get; init; }
    public int SharedCapacity { get; init; }
    public int SharedInUse { get; init; }
}

// One data source and one total physical budget. Foreground and background
// have private minima plus a common budget; renewals keep their own lane.
public sealed class PostgresConnectionPool : IAsyncDisposable
{
    private sealed class Lane(int size, int queued)
    {
        internal readonly int Size = size, QueueSize = queued;
        internal int Outstanding, InUse, ReservedInUse, SharedInUse;
    }
    private enum CapacityKind { None, Reserved, Shared }
    private sealed class ScheduledOpen(Task source)
    {
        internal Task Source { get; } = source;
        internal readonly TaskCompletionSource<Lease> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Claimed;
    }
    private readonly Dictionary<Task, ScheduledOpen> scheduledOpens = new();
    private readonly NpgsqlDataSource source;
    private readonly Lane foreground, background, renewal;
    private readonly int sharedCapacity;
    private int sharedInUse;
    private readonly CancellationTokenSource stopping = new();
    private readonly object lifetime = new();
    private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource capacityChanged = NewSignal();
    private int outstanding;
    private bool disposed;
    private Task? disposal;
    internal PostgresDatabaseOptions Options { get; }
    internal int ForegroundCapacity => foreground.Size + sharedCapacity;
    internal int ForegroundQueueSize => foreground.QueueSize;
    internal int BackgroundCapacity => background.Size == 0 ? ForegroundCapacity : background.Size + sharedCapacity;

    public PostgresConnectionPool(PostgresDatabaseOptions options, string schema)
    {
        Options = options;
        source = NpgsqlDataSource.Create(options.Build(schema));
        var sizes = options.CapacityAllocation();
        sharedCapacity = sizes.Shared;
        var backgroundQueue = options.MaximumQueuedOperations * sizes.Background / options.MaximumPoolSize;
        var leaseQueue = options.MaximumQueuedOperations * sizes.Lease / options.MaximumPoolSize;
        foreground = new(sizes.Foreground, options.MaximumQueuedOperations - backgroundQueue - leaseQueue);
        background = new(sizes.Background, backgroundQueue);
        renewal = new(sizes.Lease, leaseQueue);
    }

    public IReadOnlyList<PostgresPoolLaneStatus> CapacityStatus
    {
        get
        {
            lock (lifetime)
                return [Status(PostgresWorkClass.Foreground, foreground), Status(PostgresWorkClass.Background, background),
                    Status(PostgresWorkClass.Lease, renewal)];
        }
    }
    private PostgresPoolLaneStatus Status(PostgresWorkClass kind, Lane lane) =>
        new(kind.ToString(), lane.Size + SharedLimit(lane), lane.InUse, lane.Outstanding - lane.InUse)
        {
            ReservedCapacity = lane.Size, ReservedInUse = lane.ReservedInUse,
            SharedCapacity = SharedLimit(lane), SharedInUse = lane.SharedInUse
        };
    private int SharedLimit(Lane lane) => lane.Size != 0 && lane != renewal ? sharedCapacity : 0;
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Called only under lifetime. No connection open/close or other I/O occurs
    // under this gate. At most sum(reservations)+sharedCapacity can be acquired.
    private CapacityKind TryAcquire(Lane lane)
    {
        CapacityKind acquired;
        if (lane.ReservedInUse < lane.Size)
        {
            lane.ReservedInUse++;
            acquired = CapacityKind.Reserved;
        }
        else if (SharedLimit(lane) != 0 && sharedInUse < sharedCapacity
            && (lane != background || foreground.Outstanding == foreground.InUse))
        {
            // Existing borrowers are never interrupted. Waiting foreground
            // work gets the next shared slot before new background borrowing.
            sharedInUse++; lane.SharedInUse++;
            acquired = CapacityKind.Shared;
        }
        else return CapacityKind.None;
        lane.InUse++;
        return acquired;
    }

    internal async Task<Lease> RentAsync(CancellationToken cancellationToken, PostgresWorkClass workClass = PostgresWorkClass.Foreground)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var lane = SelectLane(workClass);
        CapacityKind acquired;
        lock (lifetime)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            acquired = TryAcquire(lane);
            if (acquired == CapacityKind.None && lane.Outstanding - lane.InUse >= lane.QueueSize)
                throw new PostgresDatabaseException(PostgresFailureKind.Unavailable,
                new InvalidOperationException($"PG {workClass} admission queue is full."));
            outstanding++; lane.Outstanding++;
        }
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping.Token);
            var deadline = Environment.TickCount64 + (long)Options.AdmissionTimeoutSeconds * 1000;
            while (acquired == CapacityKind.None)
            {
                budget.Token.ThrowIfCancellationRequested();
                Task changed;
                lock (lifetime)
                {
                    ObjectDisposedException.ThrowIf(disposed, this);
                    budget.Token.ThrowIfCancellationRequested();
                    if (Environment.TickCount64 >= deadline)
                        throw new TimeoutException($"PG {workClass} pool admission timed out.");
                    acquired = TryAcquire(lane);
                    changed = capacityChanged.Task;
                }
                if (acquired != CapacityKind.None) break;
                var remaining = deadline - Environment.TickCount64;
                if (remaining <= 0) throw new TimeoutException($"PG {workClass} pool admission timed out.");
                await changed.WaitAsync(TimeSpan.FromMilliseconds(remaining), budget.Token).ConfigureAwait(false);
            }
            var connection = await source.OpenConnectionAsync(budget.Token).ConfigureAwait(false);
            return new(connection, () => Release(lane, acquired));
        }
        catch { Release(lane, acquired); throw; }
    }

    // Scheduled character work already has a bounded, fair queue. A worker
    // must return a busy role to that queue instead of waiting in a second one.
    internal async Task<Lease?> TryRentAsync(CancellationToken cancellationToken, PostgresWorkClass workClass)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CharacterPersistenceWorkPool.CurrentAttempt is { AtomicDatabaseUnit: true, SourceCompletion: { } completion })
            return TryRentScheduled(completion, workClass);
        var lane = SelectLane(workClass);
        CapacityKind acquired;
        lock (lifetime)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            acquired = TryAcquire(lane);
            if (acquired == CapacityKind.None) return null;
            outstanding++;
            lane.Outstanding++;
        }
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping.Token);
            var connection = await source.OpenConnectionAsync(budget.Token).ConfigureAwait(false);
            return new(connection, () => Release(lane, acquired));
        }
        catch { Release(lane, acquired); throw; }
    }

    private Lease? TryRentScheduled(Task sourceCompletion, PostgresWorkClass workClass)
    {
        var lane = SelectLane(workClass); ScheduledOpen flight;
        var acquired = CapacityKind.None; var start = false;
        lock (lifetime)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (sourceCompletion.IsCompleted) throw new OperationCanceledException("The original scheduled source has ended.");
            if (scheduledOpens.TryGetValue(sourceCompletion, out flight!))
            {
                if (!flight.Result.Task.IsCompleted) return null;
                scheduledOpens.Remove(sourceCompletion); flight.Claimed = true;
            }
            else
            {
                acquired = TryAcquire(lane); if (acquired == CapacityKind.None) return null;
                outstanding++; lane.Outstanding++;
                scheduledOpens.Add(sourceCompletion, flight = new(sourceCompletion)); start = true;
            }
        }
        if (!start) return flight.Result.Task.GetAwaiter().GetResult(); // Already complete; never waits for I/O.
        _ = OpenScheduledAsync(flight, lane, acquired);
        _ = RetireScheduledAsync(flight);
        var ready = false;
        lock (lifetime)
        {
            // Warm pooled connections often open synchronously. Claim them
            // immediately rather than adding a scheduler backoff to every read.
            if (flight.Result.Task.IsCompleted && !sourceCompletion.IsCompleted && !flight.Claimed)
            {
                flight.Claimed = ready = true;
                if (scheduledOpens.GetValueOrDefault(sourceCompletion) == flight) scheduledOpens.Remove(sourceCompletion);
            }
        }
        if (ready) return flight.Result.Task.GetAwaiter().GetResult();
        return null; // The original FIFO head returns its worker while opening.
    }

    private async Task OpenScheduledAsync(ScheduledOpen flight, Lane lane, CapacityKind acquired)
    {
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
            budget.CancelAfter(Options.ScheduledOpenTimeoutMilliseconds);
            var connection = await source.OpenConnectionAsync(budget.Token).ConfigureAwait(false);
            flight.Result.TrySetResult(new(connection, () => Release(lane, acquired)));
        }
        catch (Exception error) { Release(lane, acquired); flight.Result.TrySetException(error); }
    }

    private async Task RetireScheduledAsync(ScheduledOpen flight)
    {
        await flight.Source.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Lease? unclaimed = null;
        try
        {
            var value = await flight.Result.Task.ConfigureAwait(false);
            lock (lifetime)
            {
                if (!flight.Claimed) { flight.Claimed = true; unclaimed = value; }
            }
        }
        catch { /* Opening has already returned its physical budget. */ }
        finally
        {
            lock (lifetime)
                if (scheduledOpens.GetValueOrDefault(flight.Source) == flight) scheduledOpens.Remove(flight.Source);
            unclaimed?.Dispose();
        }
    }

    private Lane SelectLane(PostgresWorkClass workClass) => workClass switch
    {
        PostgresWorkClass.Foreground => foreground,
        PostgresWorkClass.Background or PostgresWorkClass.Health => background.Size == 0 ? foreground : background,
        PostgresWorkClass.Lease => renewal.Size == 0 ? foreground : renewal,
        _ => throw new ArgumentOutOfRangeException(nameof(workClass))
    };

    private void Release(Lane lane, CapacityKind acquired)
    {
        lock (lifetime)
        {
            if (acquired != CapacityKind.None)
            {
                lane.InUse--;
                if (acquired == CapacityKind.Reserved) lane.ReservedInUse--;
                else { lane.SharedInUse--; sharedInUse--; }
            }
            lane.Outstanding--;
            if (--outstanding == 0 && disposed) drained.TrySetResult();
            var changed = capacityChanged;
            capacityChanged = NewSignal();
            changed.TrySetResult();
        }
    }

    internal sealed class Lease(NpgsqlConnection connection, Action release) : IDisposable, IAsyncDisposable
    {
        internal NpgsqlConnection Connection { get; } = connection;
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try { Connection.Dispose(); } finally { release(); }
        }
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try { await Connection.DisposeAsync().ConfigureAwait(false); } finally { release(); }
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (lifetime)
        {
            disposed = true;
            if (outstanding == 0) drained.TrySetResult();
            return new(disposal ??= DisposeCore());
        }
    }
    private async Task DisposeCore()
    {
        await Task.Yield();
        stopping.Cancel();
        await drained.Task.ConfigureAwait(false);
        try { await source.DisposeAsync().ConfigureAwait(false); }
        finally { stopping.Dispose(); }
    }
}
