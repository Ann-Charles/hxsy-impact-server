using System.Diagnostics;

namespace Impact.Server.Protocol;

public sealed record ConnectionOutputOptions(int MaximumGroups = 256, long MaximumBytes = 1024 * 1024,
    int MaximumFramesPerGroup = 4096, int MaximumQueueAgeMilliseconds = 2000,
    int WriteTimeoutMilliseconds = 5000, int DrainTimeoutMilliseconds = 5000)
{
    internal void Validate()
    {
        if (MaximumGroups is < 1 or > 4096 || MaximumBytes is < 65537 or > 64 * 1024 * 1024
            || MaximumFramesPerGroup is < 1 or > 16384 || MaximumQueueAgeMilliseconds is < 1 or > 60000
            || WriteTimeoutMilliseconds is < 1 or > 60000 || DrainTimeoutMilliseconds is < 1 or > 60000)
            throw new ArgumentOutOfRangeException(nameof(ConnectionOutputOptions));
    }
}

public sealed record ConnectionOutputSnapshot(int RetainedGroups, long RetainedBytes, long OldestAgeMilliseconds,
    long AcceptedSequence, long CompletedSequence, bool Accepting, string? Failure);

// Each socket owns one queue and one writer. The short gate protects budgets and
// FIFO metadata only; neither encryption, socket I/O nor eligibility runs in it.
internal sealed class ConnectionOutputQueue : IAsyncDisposable
{
    private sealed class Group(long sequence, byte[][] frames, long bytes, long acceptedAt,
        Func<bool>? eligible, CancellationToken producerCancellation, TaskCompletionSource<bool>? written,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task>? contextualWrite,
        Func<IReadOnlyList<byte[]>, CancellationToken, Task>? contextualBatchWrite)
    {
        public long Sequence { get; set; } = sequence;
        public List<byte[]> Frames { get; } = [.. frames];
        public long Bytes { get; set; } = bytes;
        public long AcceptedAt { get; } = acceptedAt;
        public Func<bool>? Eligible { get; } = eligible;
        public CancellationToken ProducerCancellation { get; } = producerCancellation;
        public TaskCompletionSource<bool>? Written { get; } = written;
        public Func<ReadOnlyMemory<byte>, CancellationToken, Task>? ContextualWrite { get; } = contextualWrite;
        public Func<IReadOnlyList<byte[]>, CancellationToken, Task>? ContextualBatchWrite { get; } = contextualBatchWrite;
    }

    private readonly object gate = new();
    private readonly Queue<Group> pending = new();
    private readonly SemaphoreSlim ready = new(0);
    private readonly CancellationTokenSource stopping = new();
    private readonly ConnectionOutputOptions options;
    private readonly Func<ReadOnlyMemory<byte>, CancellationToken, Task> write;
    private readonly Action<Exception> closeTransport;
    private readonly Task writer;
    private TaskCompletionSource progress = NewProgress();
    private Group? writing;
    private Group? coalescibleTail;
    private long acceptedSequence;
    private long completedSequence;
    private int retainedGroups;
    private long retainedBytes;
    private bool accepting = true;
    private Exception? failure;

    internal ConnectionOutputQueue(ConnectionOutputOptions options,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> write, Action<Exception> closeTransport)
    {
        options.Validate();
        this.options = options;
        this.write = write;
        this.closeTransport = closeTransport;
        writer = WriteLoopAsync();
    }

    internal ConnectionOutputSnapshot Snapshot
    {
        get
        {
            lock (gate)
            {
                var oldest = writing ?? (pending.TryPeek(out var first) ? first : null);
                return new(retainedGroups, retainedBytes, oldest is null ? 0 : Age(oldest.AcceptedAt),
                    acceptedSequence, completedSequence, accepting, failure?.Message);
            }
        }
    }

    internal void EnqueueReliable(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (frames.Count > options.MaximumFramesPerGroup)
            throw new ArgumentOutOfRangeException(nameof(frames), "Too many frames in one output group.");
        var sources = new ReadOnlyMemory<byte>[frames.Count];
        for (var index = 0; index < frames.Count; index++)
        {
            ArgumentNullException.ThrowIfNull(frames[index]);
            sources[index] = frames[index];
        }
        EnqueueReliable(sources, cancellationToken);
    }

    internal void EnqueueReliable(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        => EnqueueReliable([payload], cancellationToken);

    // Local producer metadata is frozen into this group writer. It never
    // travels as a callback; the default queue still owns budgets and FIFO.
    internal void EnqueueReliableContext(IReadOnlyList<byte[]> frames,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> contextualWrite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contextualWrite); cancellationToken.ThrowIfCancellationRequested();
        var values = frames.Select(frame => (ReadOnlyMemory<byte>)(frame ?? throw new ArgumentNullException(nameof(frames)))).ToArray();
        if (values.Length == 0) { RequireOpen(); return; }
        if (TryEnqueue(values, null, cancellationToken, null, contextualWrite)) return;
        var error = new IOException("Reliable connection output exceeded its bounded queue; reconnect to rebuild presentation.");
        Abort(error); throw error;
    }
    internal Task<bool> EnqueueLossyContext(ReadOnlyMemory<byte> payload, Func<bool> eligible,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task> contextualWrite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(eligible); ArgumentNullException.ThrowIfNull(contextualWrite);
        if (cancellationToken.IsCancellationRequested) return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        return TryEnqueue([payload], eligible, cancellationToken, completion, contextualWrite) ? completion.Task : Task.FromResult(false);
    }

    // A service hop can carry the actual FIFO group in one bounded message.
    // The socket writer still encrypts individual native frames in order.
    internal void EnqueueReliableBatchContext(IReadOnlyList<byte[]> frames,
        Func<IReadOnlyList<byte[]>, CancellationToken, Task> contextualWrite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contextualWrite); cancellationToken.ThrowIfCancellationRequested();
        var values = frames.Select(frame => (ReadOnlyMemory<byte>)(frame ?? throw new ArgumentNullException(nameof(frames)))).ToArray();
        if (values.Length == 0) { RequireOpen(); return; }
        if (TryEnqueue(values, null, cancellationToken, null, contextualBatchWrite: contextualWrite)) return;
        var error = new IOException("Reliable connection output exceeded its bounded queue; reconnect to rebuild presentation.");
        Abort(error); throw error;
    }

    private void EnqueueReliable(IReadOnlyList<ReadOnlyMemory<byte>> frames, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (frames.Count == 0) { RequireOpen(); return; }
        if (TryEnqueue(frames, null, cancellationToken, null)) return;
        var error = new IOException("Reliable connection output exceeded its bounded queue; reconnect to rebuild presentation.");
        Abort(error);
        throw error;
    }

    internal Task<bool> EnqueueLossy(ReadOnlyMemory<byte> payload, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(eligible);
        if (cancellationToken.IsCancellationRequested) return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        return TryEnqueue([payload], eligible, cancellationToken, completion)
            ? completion.Task : Task.FromResult(false);
    }

    private bool TryEnqueue(IReadOnlyList<ReadOnlyMemory<byte>> frames, Func<bool>? eligible,
        CancellationToken cancellationToken, TaskCompletionSource<bool>? written,
        Func<ReadOnlyMemory<byte>, CancellationToken, Task>? contextualWrite = null,
        Func<IReadOnlyList<byte[]>, CancellationToken, Task>? contextualBatchWrite = null)
    {
        if (frames.Count > options.MaximumFramesPerGroup)
            throw new ArgumentOutOfRangeException(nameof(frames), "Too many frames in one output group.");
        long bytes = 64;
        foreach (var frame in frames)
        {
            if (frame.Length is < 2 or > GameConnection.MaximumPayload)
                throw new ArgumentOutOfRangeException(nameof(frames));
            bytes = checked(bytes + frame.Length + 2 + 64);
        }
        var addedGroup = false;
        lock (gate)
        {
            RequireOpenUnderGate();
            if (cancellationToken.IsCancellationRequested)
            {
                if (eligible is not null) return false;
                cancellationToken.ThrowIfCancellationRequested();
            }
            // Existing callers often publish a view one frame at a time. Coalesce
            // adjacent reliable admissions into small writer groups so a normal
            // initialization burst does not consume one queue slot per scalar.
            // No reordering or priority insertion is allowed across producers.
            var tail = eligible is null && written is null && coalescibleTail is { } candidate
                && ReferenceEquals(candidate.ContextualWrite, contextualWrite)
                && ReferenceEquals(candidate.ContextualBatchWrite, contextualBatchWrite)
                && candidate.Frames.Count + frames.Count <= Math.Min(64, options.MaximumFramesPerGroup)
                && candidate.Bytes + bytes - 64 <= 64 * 1024 ? candidate : null;
            var charged = tail is null ? bytes : bytes - 64;
            if ((tail is null && retainedGroups >= options.MaximumGroups)
                || charged > options.MaximumBytes - retainedBytes) return false;
            // Clone only after capacity has been reserved by this same gate. Producers
            // cannot mutate accepted payloads while another callback encrypts them.
            var owned = new byte[frames.Count][];
            for (var index = 0; index < frames.Count; index++) owned[index] = frames[index].ToArray();
            var sequence = checked(++acceptedSequence);
            if (tail is not null)
            {
                tail.Frames.AddRange(owned);
                tail.Bytes += charged;
                tail.Sequence = sequence;
            }
            else
            {
                var group = new Group(sequence, owned, charged, Stopwatch.GetTimestamp(),
                    eligible, cancellationToken, written, contextualWrite, contextualBatchWrite);
                pending.Enqueue(group);
                coalescibleTail = eligible is null ? group : null;
                retainedGroups++;
                addedGroup = true;
            }
            retainedBytes += charged;
        }
        if (addedGroup) ready.Release();
        return true;
    }

    // Captures the accepted prefix, rather than waiting for an always-growing
    // queue to become empty. New unrelated publication does not extend the drain.
    internal Task FlushAsync(CancellationToken cancellationToken)
    {
        long target;
        lock (gate)
        {
            RequireHealthyUnderGate();
            target = acceptedSequence;
            coalescibleTail = null; // Later admissions cannot extend this captured prefix.
        }
        return WaitForPrefixAsync(target, cancellationToken);
    }

    private async Task WaitForPrefixAsync(long target, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.DrainTimeoutMilliseconds);
        while (true)
        {
            Task changed;
            lock (gate)
            {
                RequireHealthyUnderGate();
                if (completedSequence >= target) return;
                changed = progress.Task;
            }
            try { await changed.WaitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                var error = new IOException("Connection output drain timed out.");
                Abort(error);
                throw error;
            }
        }
    }

    private async Task WriteLoopAsync()
    {
        try
        {
            while (true)
            {
                await ready.WaitAsync(stopping.Token).ConfigureAwait(false);
                Group group;
                lock (gate)
                {
                    if (pending.Count == 0)
                    {
                        if (!accepting) return;
                        continue;
                    }
                    writing = group = pending.Dequeue();
                    if (ReferenceEquals(coalescibleTail, group)) coalescibleTail = null;
                }
                bool delivered;
                try
                {
                    if (Age(group.AcceptedAt) > options.MaximumQueueAgeMilliseconds)
                        throw new IOException("Connection output queue exceeded its maximum age.");
                    // A lossy source can retire while queued. Check its exact
                    // generation immediately before the single writer advances RC4.
                    delivered = group.Eligible is null
                        || !group.ProducerCancellation.IsCancellationRequested && group.Eligible();
                    if (delivered)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                        timeout.CancelAfter(options.WriteTimeoutMilliseconds);
                        if (group.ContextualBatchWrite is { } batch)
                            await batch(group.Frames, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
                        else foreach (var frame in group.Frames)
                        {
                            stopping.Token.ThrowIfCancellationRequested();
                            await (group.ContextualWrite ?? write)(frame, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
                        }
                    }
                    group.Written?.TrySetResult(delivered);
                }
                catch (Exception error)
                {
                    group.Written?.TrySetException(error);
                    Abort(error); // Publish failure before any prefix completion can wake.
                    throw;
                }
                finally
                {
                    lock (gate)
                    {
                        retainedGroups--;
                        retainedBytes -= group.Bytes;
                        if (failure is null) completedSequence = group.Sequence;
                        writing = null;
                        SignalProgressUnderGate();
                    }
                }
            }
        }
        catch (Exception error) { Abort(error); }
    }

    internal void Abort(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        lock (gate)
        {
            if (failure is not null) return;
            failure = error;
            accepting = false;
            coalescibleTail = null;
            while (pending.TryDequeue(out var group))
            {
                retainedGroups--;
                retainedBytes -= group.Bytes;
                group.Written?.TrySetException(new IOException("The game transport has closed.", error));
            }
            SignalProgressUnderGate();
        }
        stopping.Cancel();
        closeTransport(error);
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate) accepting = false;
        ready.Release();
        try { await writer.WaitAsync(TimeSpan.FromMilliseconds(options.DrainTimeoutMilliseconds)).ConfigureAwait(false); }
        catch (TimeoutException) { Abort(new IOException("Connection output shutdown drain timed out.")); }
        // The writer owns cancellation and encryption until it ends. Closing the
        // transport aborts an unresponsive write; never dispose its gates early.
    }

    private void RequireOpen() { lock (gate) RequireOpenUnderGate(); }
    private void RequireOpenUnderGate()
    {
        RequireHealthyUnderGate();
        if (!accepting) throw new IOException("The game output is draining.");
    }
    private void RequireHealthyUnderGate()
    {
        if (failure is not null) throw new IOException("The game transport has closed.", failure);
    }
    private void SignalProgressUnderGate()
    {
        var previous = progress;
        progress = NewProgress();
        previous.TrySetResult();
    }
    private static TaskCompletionSource NewProgress() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static long Age(long acceptedAt) => (long)Stopwatch.GetElapsedTime(acceptedAt).TotalMilliseconds;
}
