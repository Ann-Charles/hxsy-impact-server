using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace Impact.Service.Transport;

// One producer reads bounded frames; pure preparation may overlap. The sole
// consumer observes only the next wire position. Prepared later frames acquire
// no transport/business authority until every earlier position was consumed.
public sealed class OrderedTransportPreprocessor<TFrame, TPrepared> : IAsyncDisposable
{
    private sealed class Job(long sequence)
    {
        internal long Sequence { get; } = sequence;
        internal long QueuedTimestamp { get; } = ServicePerformanceDiagnostics.Timestamp();
        internal long StartedTimestamp, CompletedTimestamp;
        internal Task<TPrepared> Work = null!;
    }
    public sealed class PreparedFrame : IDisposable
    {
        private Action? release;
        public long Sequence { get; }
        public TPrepared Value { get; }
        public double QueueMilliseconds { get; }
        public double PreparationMilliseconds { get; }
        public double OrderedWaitMilliseconds { get; }
        public double ReadyWaitMilliseconds { get; }
        internal PreparedFrame(long sequence, TPrepared value, double queueMilliseconds,
            double preparationMilliseconds, double orderedWaitMilliseconds, double readyWaitMilliseconds, Action release)
        {
            Sequence = sequence; Value = value; QueueMilliseconds = queueMilliseconds;
            PreparationMilliseconds = preparationMilliseconds; OrderedWaitMilliseconds = orderedWaitMilliseconds;
            ReadyWaitMilliseconds = readyWaitMilliseconds;
            this.release = release;
        }
        public void Dispose() => Interlocked.Exchange(ref release, null)?.Invoke();
    }
    private readonly object gate = new();
    private readonly HashSet<Job> jobs = new();
    private readonly Channel<Job> ordered;
    private readonly SemaphoreSlim slots;
    private readonly SemaphoreSlim consumer = new(1, 1);
    private readonly CancellationTokenSource stop;
    private readonly CancellationToken lifetime;
    private readonly Func<CancellationToken, Task<TFrame>> read;
    private readonly Func<TFrame, long, TPrepared> prepare;
    private readonly long frameReservationBytes;
    private readonly Task producer;
    private Exception? producerFailure;
    private Exception? orderedFailure;
    private Task? disposal;
    private bool retired;
    public int WindowSize { get; }
    public long MaximumReservedBytes { get; }
    public long ReservedBytes { get { lock (gate) return retired ? 0 : (WindowSize - slots.CurrentCount) * frameReservationBytes; } }

    public static int CalculateWindow(int maximumConcurrency, long maximumRetainedBytes, long frameReservationBytes)
    {
        if (maximumConcurrency is < 1 or > 8 || maximumRetainedBytes <= 0 || frameReservationBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumConcurrency));
        return checked((int)Math.Min(maximumConcurrency, maximumRetainedBytes / frameReservationBytes));
    }
    public OrderedTransportPreprocessor(int maximumConcurrency, long maximumRetainedBytes, long frameReservationBytes,
        Func<CancellationToken, Task<TFrame>> read, Func<TFrame, long, TPrepared> prepare,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(read); ArgumentNullException.ThrowIfNull(prepare);
        WindowSize = CalculateWindow(maximumConcurrency, maximumRetainedBytes, frameReservationBytes);
        if (WindowSize == 0) throw new ArgumentException("The receive budget cannot reserve one complete frame.", nameof(maximumRetainedBytes));
        this.read = read; this.prepare = prepare; this.frameReservationBytes = frameReservationBytes;
        MaximumReservedBytes = checked(WindowSize * frameReservationBytes);
        slots = new(WindowSize, WindowSize);
        ordered = Channel.CreateBounded<Job>(new BoundedChannelOptions(WindowSize)
        { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
        stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); lifetime = stop.Token;
        producer = ProduceAsync();
    }
    private async Task ProduceAsync()
    {
        long sequence = 0;
        try
        {
            while (true)
            {
                await slots.WaitAsync(lifetime).ConfigureAwait(false);
                Job? job = null;
                try
                {
                    var frame = await read(lifetime).ConfigureAwait(false);
                    lifetime.ThrowIfCancellationRequested();
                    job = new(checked(++sequence));
                    lock (gate) jobs.Add(job);
                    var current = job;
                    current.Work = Task.Run(() =>
                    {
                        current.StartedTimestamp = ServicePerformanceDiagnostics.Timestamp();
                        try { return prepare(frame, current.Sequence); }
                        finally { current.CompletedTimestamp = ServicePerformanceDiagnostics.Timestamp(); }
                    }, CancellationToken.None);
                    // Publish immediately. A single frame never waits for the
                    // producer to fill the rest of its window.
                    await ordered.Writer.WriteAsync(current, lifetime).ConfigureAwait(false);
                }
                finally
                {
                    // A started pure job retains its reservation even when a
                    // cancelled channel did not publish it. Disposal joins it.
                    if (job is null) slots.Release();
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { producerFailure = error; }
        finally { ordered.Writer.TryComplete(); }
    }
    public async Task<PreparedFrame> ReadAsync(CancellationToken cancellationToken = default)
    {
        RequireReadable();
        using var observation = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellationToken) : null;
        var token = observation?.Token ?? lifetime;
        await consumer.WaitAsync(token).ConfigureAwait(false);
        var transferred = false;
        Job? current = null;
        try
        {
            RequireReadable();
            if (!await ordered.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                if (producerFailure is { } error) ExceptionDispatchInfo.Capture(error).Throw();
                throw new OperationCanceledException("Ordered frame reading stopped.", lifetime);
            }
            var job = current = await ordered.Reader.ReadAsync(token).ConfigureAwait(false);
            var started = ServicePerformanceDiagnostics.Timestamp();
            // This is pure bounded CPU work. Finish it even if observation was
            // cancelled: no slot or retained body is released while it runs.
            var value = await job.Work.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            transferred = true;
            return new(job.Sequence, value,
                TicksToMilliseconds(job.StartedTimestamp - job.QueuedTimestamp),
                TicksToMilliseconds(job.CompletedTimestamp - job.StartedTimestamp),
                ServicePerformanceDiagnostics.ElapsedMilliseconds(started),
                ServicePerformanceDiagnostics.ElapsedMilliseconds(job.CompletedTimestamp), () => { Release(job); consumer.Release(); });
        }
        catch (Exception error)
        {
            lock (gate) orderedFailure ??= error;
            try { await stop.CancelAsync().ConfigureAwait(false); }
            catch (ObjectDisposedException) { lock (gate) if (!retired) throw; }
            if (current is not null) Release(current);
            throw;
        }
        finally { if (!transferred) consumer.Release(); }
    }
    private void RequireReadable()
    {
        lock (gate)
        {
            if (orderedFailure is { } error) ExceptionDispatchInfo.Capture(error).Throw();
            ObjectDisposedException.ThrowIf(retired, this);
        }
    }
    private static double TicksToMilliseconds(long ticks) => ticks * 1000d / System.Diagnostics.Stopwatch.Frequency;
    private void Release(Job job)
    {
        lock (gate) if (jobs.Remove(job) && !retired) slots.Release();
    }
    public ValueTask DisposeAsync()
    {
        lock (gate) return new(disposal ??= DisposeCoreAsync());
    }
    private async Task DisposeCoreAsync()
    {
        // Do not run cancellation callbacks under the metadata gate.
        await Task.Yield();
        try { await stop.CancelAsync().ConfigureAwait(false); }
        finally
        {
            // Even a cancellation callback failure must not skip the join.
            await producer.ConfigureAwait(false);
            Task[] pending;
            lock (gate) pending = jobs.Where(job => job.Work is not null).Select(job => (Task)job.Work).ToArray();
            try { await Task.WhenAll(pending).ConfigureAwait(false); }
            catch { /* Join every pure failure; only ordered consumption publishes errors. */ }
            while (ordered.Reader.TryRead(out _)) { }
            lock (gate) { retired = true; jobs.Clear(); slots.Dispose(); }
            stop.Dispose();
        }
    }
}
