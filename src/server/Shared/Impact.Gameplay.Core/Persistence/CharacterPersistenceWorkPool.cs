using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

internal sealed class CharacterPersistenceBusyException(string message) : Exception(message);
// An adapter has retained an actually submitted side-effecting root. Its
// observation window cannot cancel the owned completion or permit a new root.
internal sealed class CharacterPersistenceRecoveryRequiredException(string message) : Exception(message);
// Deadline for starting database operations in this attempt. The provider still
// owns its bounded command/transaction execution budget and unknown-commit rules.
internal sealed record CharacterPersistenceAttempt(long CharacterId, PostgresWorkClass WorkClass, long DeadlineTick)
{
    // Closed multi-owner/account operations retain their queue/open budgets,
    // while their actual declared participants provide SQL authorization.
    internal bool EnforceCharacterAffinity { get; init; } = true;
    // The Archive boundary owns one outer transaction; its nested stores borrow
    // it. Generic callbacks with separate transactions must not be replayed
    // merely because a later connection could not be opened.
    internal bool AtomicDatabaseUnit { get; init; }
    // An async adapter reserves the original completion before side effects.
    // A settled fresh source cannot acquire ownership after its deadline.
    internal Func<bool>? TryRetainCompletion { get; init; }
    internal Func<bool>? IsSourceActive { get; init; }
    internal Task? SourceCompletion { get; init; }
}
internal sealed record CharacterPersistenceWorkPoolSnapshot(int Admitted, int Queued, int Running,
    int ForegroundQueued, int BackgroundQueued, long OldestQueuedMilliseconds,
    long RetryCount, long CompletedCount, long FailedCount, long QueueWaitMilliseconds, long ExecutionMilliseconds);

// A role keeps its FIFO head across retries, but returns its worker immediately.
// Only admitted work has state: fixed workers and one timer, no task per retry.
internal sealed class CharacterPersistenceWorkPool : IAsyncDisposable
{
    private sealed class Work(long character, bool foreground, PostgresWorkClass workClass, string operation,
        Func<object?> execute, Func<Exception, bool>? retryable, CancellationToken cancellation,
        long queuedAt, long? queueDeadline)
    {
        internal readonly long Character = character, QueuedAt = queuedAt;
        internal readonly long? QueueDeadline = queueDeadline;
        internal readonly bool Foreground = foreground;
        internal readonly PostgresWorkClass WorkClass = workClass;
        internal readonly string Operation = operation;
        internal readonly Func<object?> Execute = execute;
        internal readonly Func<Exception, bool>? Retryable = retryable;
        internal readonly CancellationToken Cancellation = cancellation;
        internal readonly TaskCompletionSource<object?> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Running;
        internal bool RetainCompletion;
        internal long RetryAt;
        internal long WaitingSince = queuedAt;
        internal Exception? LastFailure;
        internal LinkedListNode<Work>? Ready;
    }
    private static readonly AsyncLocal<CharacterPersistenceAttempt?> attempt = new();
    internal static CharacterPersistenceAttempt? CurrentAttempt => attempt.Value;
    internal static IDisposable EnterAttempt(CharacterPersistenceAttempt? value)
    {
        var previous = attempt.Value; attempt.Value = value;
        return new AttemptScope(previous);
    }
    private sealed class AttemptScope(CharacterPersistenceAttempt? previous) : IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; attempt.Value = previous;
        }
    }
    private readonly object gate = new();
    private readonly Dictionary<long, LinkedList<Work>> roles = new();
    private readonly LinkedList<Work> foreground = new(), background = new();
    private TaskCompletionSource changed = NewSignal();
    private readonly Task[] workers;
    private readonly Task timer;
    private readonly int capacity, backgroundCapacity, timeoutMilliseconds, attemptTimeoutMilliseconds, shutdownTimeoutMilliseconds;
    private int admitted, backgroundAdmitted;
    private bool closed;
    private long? drainDeadline;
    private long retryCount, completedCount, failedCount, queueWaitMilliseconds, executionMilliseconds;

    internal CharacterPersistenceWorkPool(int capacity, int backgroundWorkers, int foregroundWorkers = 1,
        int timeoutMilliseconds = 5000, int attemptTimeoutMilliseconds = 5000, int shutdownTimeoutMilliseconds = 30000)
    {
        if (capacity < 1 || backgroundWorkers < 1 || foregroundWorkers < 0 || timeoutMilliseconds < 1
            || attemptTimeoutMilliseconds < 1 || shutdownTimeoutMilliseconds < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity; this.timeoutMilliseconds = timeoutMilliseconds;
        this.attemptTimeoutMilliseconds = attemptTimeoutMilliseconds; this.shutdownTimeoutMilliseconds = shutdownTimeoutMilliseconds;
        backgroundCapacity = foregroundWorkers == 0 ? capacity : Math.Max(1, capacity - Math.Max(1, capacity / 4));
        workers = Enumerable.Range(0, backgroundWorkers).Select(_ => Task.Run(() => Run(false)))
            .Concat(Enumerable.Range(0, foregroundWorkers).Select(_ => Task.Run(() => Run(true)))).ToArray();
        timer = Task.Run(Maintain);
    }

    internal Task<T> Queue<T>(long character, bool isForeground, Func<T> execute, string operation = "persistence",
        PostgresWorkClass? workClass = null, Func<Exception, bool>? retryable = null,
        CancellationToken cancellationToken = default, bool retainCompletion = false)
    {
        ArgumentNullException.ThrowIfNull(execute);
        cancellationToken.ThrowIfCancellationRequested();
        var queuedAt = Environment.TickCount64;
        var work = new Work(character, isForeground,
            workClass ?? (isForeground ? PostgresWorkClass.Foreground : PostgresWorkClass.Background), operation,
            () => execute(), retryable, cancellationToken, queuedAt,
            isForeground ? queuedAt + timeoutMilliseconds : null) { RetainCompletion = retainCompletion };
        lock (gate)
        {
            roles.TryGetValue(character, out var queue);
            if (closed || admitted >= capacity || queue?.Count >= 4
                || (!isForeground && backgroundAdmitted >= backgroundCapacity))
                throw new CharacterAssetUnavailableException($"Character persistence admission is full or closed: character={character}, operation={operation}.");
            admitted++;
            if (!isForeground) backgroundAdmitted++;
            if (queue is null) roles.Add(character, queue = new());
            queue.AddLast(work);
            if (queue.Count == 1) Publish(work);
            Pulse();
        }
        return Result<T>(work.Completion.Task);
    }

    // Read on demand; no per-save log or retained completed-work history.
    internal CharacterPersistenceWorkPoolSnapshot Snapshot()
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            var waiting = roles.Values.SelectMany(queue => queue).Where(work => !work.Running).ToArray();
            var foregroundWaiting = waiting.Count(work => work.Foreground);
            return new(admitted, waiting.Length, admitted - waiting.Length, foregroundWaiting,
                waiting.Length - foregroundWaiting, waiting.Length == 0 ? 0 : Math.Max(0, now - waiting.Min(work => work.QueuedAt)),
                retryCount, completedCount, failedCount, queueWaitMilliseconds, executionMilliseconds);
        }
    }

    internal static bool IsBusy(Exception error) => error is CharacterPersistenceBusyException or CharacterPersistenceRecoveryRequiredException
        or PostgresDatabaseException { BeforeOperation: true, Kind: PostgresFailureKind.Unavailable or PostgresFailureKind.Cancelled }
        or PostgresDatabaseException { Kind: PostgresFailureKind.LockTimeout or PostgresFailureKind.Conflict };
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static async Task<T> Result<T>(Task<object?> task) => (T)(await task)!;
    private LinkedList<Work> Lane(Work work) => work.Foreground ? foreground : background;
    private void Pulse() { var previous = changed; changed = NewSignal(); previous.TrySetResult(); }
    private void Publish(Work work)
    {
        if (work.Ready is null && !work.Running && work.RetryAt <= Environment.TickCount64)
            work.Ready = Lane(work).AddLast(work);
    }
    private void RemoveReady(Work work)
    {
        if (work.Ready is not { } ready) return;
        Lane(work).Remove(ready); work.Ready = null;
    }
    private void Complete(Work work, object? result = null, Exception? failure = null)
    {
        RemoveReady(work);
        var queue = roles[work.Character];
        queue.Remove(work); admitted--;
        if (!work.Foreground) backgroundAdmitted--;
        if (queue.First is { } first) Publish(first.Value);
        else roles.Remove(work.Character);
        completedCount++;
        if (failure is not null) failedCount++;
        if (failure is not null) work.Completion.TrySetException(failure);
        else work.Completion.TrySetResult(result);
        Pulse();
    }
    private Exception? Expired(Work work)
        => work.RetainCompletion ? null
            : work.Cancellation.IsCancellationRequested ? new OperationCanceledException(work.Cancellation)
            : work.QueueDeadline is { } deadline && Environment.TickCount64 >= deadline
                ? new TimeoutException($"Character persistence queue deadline exceeded: character={work.Character}, operation={work.Operation}, lane={work.WorkClass}.", work.LastFailure)
                : drainDeadline is { } drain && Environment.TickCount64 >= drain
                    ? new TimeoutException($"Character persistence shutdown drain deadline exceeded: character={work.Character}, operation={work.Operation}, lane={work.WorkClass}.", work.LastFailure)
                : null;

    private async Task Run(bool isForeground)
    {
        var lane = isForeground ? foreground : background;
        while (true)
        {
            Work? work = null;
            Task? wait = null;
            long startedAt = 0;
            long attemptDeadline = 0;
            lock (gate)
            {
                if (closed && admitted == 0) return;
                if (lane.First is { } first)
                {
                    work = first.Value; RemoveReady(work);
                    if (Expired(work) is { } expired) { Complete(work, failure: expired); continue; }
                    work.Running = true;
                    startedAt = Environment.TickCount64;
                    queueWaitMilliseconds += Math.Max(0, startedAt - work.WaitingSince);
                    // Background backlog is already accepted gameplay. Its age
                    // must not consume the next attempt's database-open budget.
                    attemptDeadline = work.RetainCompletion ? startedAt + attemptTimeoutMilliseconds
                        : Math.Min(startedAt + attemptTimeoutMilliseconds,
                            Math.Min(work.QueueDeadline ?? long.MaxValue, drainDeadline ?? long.MaxValue));
                }
                else wait = changed.Task;
            }
            if (wait is not null) { await wait; continue; }
            object? result = null;
            Exception? failure = null;
            if (work is null) throw new InvalidOperationException("Scheduled persistence work is absent from its actual lane.");
            var ownedWork = work;
            using (EnterAttempt(new(ownedWork.Character, ownedWork.WorkClass, attemptDeadline)
            {
                TryRetainCompletion = () =>
                {
                    lock (gate)
                    {
                        if (ownedWork.Completion.Task.IsCompleted || Expired(ownedWork) is not null) return false;
                        ownedWork.RetainCompletion = true; return true;
                    }
                },
                IsSourceActive = () =>
                { lock (gate) return !ownedWork.Completion.Task.IsCompleted && Expired(ownedWork) is null; },
                SourceCompletion = ownedWork.Completion.Task
            }))
            {
                try { result = work.Execute(); }
                catch (Exception error) { failure = error; }
            }
            var finishedAt = Environment.TickCount64;
            bool retry = false;
            if (failure is not null)
            {
                // A caller's classifier is outside the scheduler gate, just as
                // its database callback is. A broken classifier fails this work
                // without taking a worker or other roles down with it.
                try { retry = IsBusy(failure) || work.Retryable?.Invoke(failure) == true; }
                catch (Exception error) { failure = new AggregateException("Persistence retry classification failed.", failure, error); }
            }
            lock (gate)
            {
                work.Running = false;
                executionMilliseconds += Math.Max(0, finishedAt - startedAt);
                if (retry)
                {
                    work.RetainCompletion |= failure is CharacterPersistenceRecoveryRequiredException;
                    work.LastFailure = failure;
                    if (Expired(work) is { } expired) Complete(work, failure: expired);
                    else
                    {
                        retryCount++;
                        work.WaitingSince = Environment.TickCount64;
                        work.RetryAt = work.WaitingSince + 50;
                    }
                }
                else Complete(work, result, failure);
            }
        }
    }

    private async Task Maintain()
    {
        using var tick = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        while (await tick.WaitForNextTickAsync())
        {
            lock (gate)
            {
                if (closed && admitted == 0) return;
                foreach (var queue in roles.Values.ToArray())
                {
                    // Cancel followers and expire foreground requests even while
                    // their predecessor runs. Background saves retain their FIFO
                    // head and identity until completion, cancellation or shutdown.
                    for (var node = queue.First; node is not null;)
                    {
                        var next = node.Next;
                        if (!node.Value.Running && Expired(node.Value) is { } expired)
                            Complete(node.Value, failure: expired);
                        node = next;
                    }
                    if (queue.First is { } first) Publish(first.Value);
                }
                if (foreground.Count != 0 || background.Count != 0) Pulse();
            }
        }
    }

    public ValueTask DisposeAsync()
        => DisposeAsync(Environment.TickCount64 + shutdownTimeoutMilliseconds);

    // Share the coordinator's absolute shutdown budget instead of starting a
    // second drain window after its flush/release phase has already timed out.
    internal async ValueTask DisposeAsync(long deadlineTick)
    {
        lock (gate)
        {
            closed = true;
            drainDeadline = Math.Min(drainDeadline ?? long.MaxValue, deadlineTick);
            Pulse();
        }
        await Task.WhenAll(workers.Append(timer));
    }
}
