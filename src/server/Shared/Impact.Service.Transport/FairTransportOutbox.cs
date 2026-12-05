namespace Impact.Service.Transport;

public interface IFrozenTransportMessage<out T>
{
    long PayloadBytes { get; }
    int FrameCount { get; }
    T Frame(int index);
}

// One shared bounded FIFO/fair single-writer implementation. Different physical
// control/data connections own different instances and never share a gate.
public sealed class FairTransportOutbox<T> : IAsyncDisposable
{
    private sealed class Item(IFrozenTransportMessage<T> message, Action? started, Action<Exception>? failed)
    {
        public IFrozenTransportMessage<T> Message { get; } = message;
        public Action? Started { get; } = started;
        public Action<Exception>? Failed { get; } = failed;
        public TaskCompletionSource<Exception?> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public long QueuedTimestamp { get; } = ServicePerformanceDiagnostics.Timestamp();
        public int Frame;
    }
    private readonly object gate = new();
    private readonly Dictionary<string, Queue<Item>> owners = new(StringComparer.Ordinal);
    private readonly Queue<string> ready = new();
    private readonly SemaphoreSlim signal = new(0);
    private readonly CancellationTokenSource stopping = new();
    private readonly Func<T, CancellationToken, Task> write;
    private readonly Action<Exception> transportFailed;
    private readonly int maximumRequests;
    private readonly long maximumBytes;
    private readonly int writeTimeout;
    private readonly int reservedRequests;
    private readonly long reservedBytes;
    private readonly Task writer;
    // A deadline can stop observing a socket callback before that callback
    // actually unwinds. Reconnection must join both, without changing the
    // existing scheduling/deadline policy or joining business handlers.
    private Task? physicalWrite;
    internal bool PhysicalResourcesRetired
    { get { lock (gate) return writer.IsCompleted && (physicalWrite?.IsCompleted ?? true); } }
    private int requests;
    private long bytes;
    private Exception? fault;
    private Exception? acceptedOutputFailure;
    private bool accepting = true;
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FairTransportOutbox(Func<T, CancellationToken, Task> write, Action<Exception> transportFailed,
        int maximumRequests = 512, long maximumBytes = 128L * 1024 * 1024, int writeTimeoutMilliseconds = 10000,
        int reservedRequests = 0, long reservedBytes = 0)
    {
        if (maximumRequests is < 1 or > 4096 || maximumBytes is < 1024 or > 512L * 1024 * 1024
            || writeTimeoutMilliseconds is < 1 or > 60000 || reservedRequests < 0 || reservedRequests >= maximumRequests
            || reservedBytes < 0 || reservedBytes >= maximumBytes) throw new ArgumentOutOfRangeException(nameof(maximumRequests));
        this.write = write; this.transportFailed = transportFailed;
        this.maximumRequests = maximumRequests; this.maximumBytes = maximumBytes; writeTimeout = writeTimeoutMilliseconds;
        this.reservedRequests = reservedRequests; this.reservedBytes = reservedBytes;
        writer = WriteAsync();
    }
    public bool TryEnqueue(IFrozenTransportMessage<T> message, string routingOwner, Action? started = null, Action<Exception>? failed = null,
        bool useReservedCapacity = false)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.PayloadBytes <= 0 || message.FrameCount <= 0) throw new ArgumentOutOfRangeException(nameof(message));
        if (string.IsNullOrWhiteSpace(routingOwner) || routingOwner.Length > 256) throw new ArgumentOutOfRangeException(nameof(routingOwner));
        lock (gate)
        {
            var requestLimit = useReservedCapacity ? maximumRequests : maximumRequests - reservedRequests;
            var byteLimit = useReservedCapacity ? maximumBytes : maximumBytes - reservedBytes;
            if (!accepting || fault is not null || stopping.IsCancellationRequested || requests >= requestLimit
                || message.PayloadBytes > byteLimit - bytes) return false;
            if (!owners.TryGetValue(routingOwner, out var queue))
            { owners.Add(routingOwner, queue = new()); ready.Enqueue(routingOwner); signal.Release(); }
            if (queue.Count >= 64) return false;
            queue.Enqueue(new(message, started, failed)); requests++; bytes += message.PayloadBytes;
            return true;
        }
    }
    private async Task WriteAsync()
    {
        try
        {
            while (true)
            {
                await signal.WaitAsync(stopping.Token).ConfigureAwait(false);
                string owner; Item item;
                lock (gate) { owner = ready.Dequeue(); item = owners[owner].Peek(); }
                var queueMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(item.QueuedTimestamp);
                if (item.Frame == 0) item.Started?.Invoke();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                timeout.CancelAfter(writeTimeout);
                var started = ServicePerformanceDiagnostics.Timestamp();
                try
                {
                    var writing = write(item.Message.Frame(item.Frame), timeout.Token);
                    lock (gate) physicalWrite = writing;
                    await writing.WaitAsync(timeout.Token).ConfigureAwait(false);
                }
                finally
                {
                    if (ServicePerformanceDiagnostics.Enabled && item.Message is ITransportDiagnosticIdentity diagnostic)
                        ServicePerformanceDiagnostics.Record("rpc-outbox", diagnostic.DiagnosticOperation, diagnostic.DiagnosticRequestId, item.Message.PayloadBytes,
                            [("queueMs", queueMs), ("writerMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))]);
                }
                lock (gate)
                {
                    if (++item.Frame == item.Message.FrameCount)
                    {
                        owners[owner].Dequeue(); requests--; bytes -= item.Message.PayloadBytes;
                        item.Completed.TrySetResult(null);
                        var previous = changed; changed = new(TaskCreationOptions.RunContinuationsAsynchronously); previous.TrySetResult();
                    }
                    if (owners[owner].Count == 0) owners.Remove(owner);
                    else { ready.Enqueue(owner); signal.Release(); }
                }
            }
        }
        catch (Exception error) { Abort(error); }
    }
    public void Abort(Exception error)
    {
        Item[] pending;
        lock (gate)
        {
            if (fault is not null) return;
            fault = error; pending = owners.Values.SelectMany(queue => queue).ToArray();
            // A closed connection prevents future admission, but does not
            // undo a prefix whose writes had all completed before closure.
            if (pending.Length != 0) acceptedOutputFailure = error;
            owners.Clear(); ready.Clear(); requests = 0; bytes = 0; accepting = false;
            foreach (var item in pending) item.Completed.TrySetResult(error);
            changed.TrySetResult();
        }
        stopping.Cancel();
        foreach (var item in pending) item.Failed?.Invoke(error);
        transportFailed(error);
    }
    public async Task FlushAcceptedPrefixAsync(CancellationToken cancellationToken = default)
    {
        Task<Exception?>[] prefix;
        lock (gate)
        {
            if (acceptedOutputFailure is not null)
                throw new IOException("Transport output failed before prefix completion.", acceptedOutputFailure);
            prefix = owners.Values.SelectMany(queue => queue).Select(item => item.Completed.Task).ToArray();
        }
        var failures = await Task.WhenAll(prefix).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (failures.FirstOrDefault(error => error is not null) is { } failure)
            throw new IOException("An accepted output prefix failed before it was written.", failure);
    }
    public async Task EnqueueAsync(IFrozenTransportMessage<T> message, string routingOwner, bool useReservedCapacity = false,
        CancellationToken cancellationToken = default)
    {
        var byteLimit = useReservedCapacity ? maximumBytes : maximumBytes - reservedBytes;
        if (message.PayloadBytes > byteLimit) throw new IOException("One transport message exceeds its complete retained budget.");
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (fault is not null || !accepting) throw new IOException("Transport output is no longer available.", fault);
                if (TryEnqueue(message, routingOwner, useReservedCapacity: useReservedCapacity)) return;
                wait = changed.Task;
            }
            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
    public async Task DrainAsync(int timeoutMilliseconds, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMilliseconds);
        lock (gate) accepting = false;
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (acceptedOutputFailure is not null)
                    throw new IOException("Transport output failed before drain completion.", acceptedOutputFailure);
                if (requests == 0) return;
                wait = changed.Task;
            }
            try { await wait.WaitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            { throw new TimeoutException("Transport output did not drain its accepted prefix."); }
        }
    }
    public async ValueTask DisposeAsync()
    {
        Abort(new IOException("Transport output stopped; an admitted request may have executed."));
        try { await writer.WaitAsync(TimeSpan.FromMilliseconds(writeTimeout)).ConfigureAwait(false); }
        catch (TimeoutException) { }
    }

    internal async Task JoinPhysicalResourcesAsync()
    {
        Exception? workerFailure = null;
        try { await writer.ConfigureAwait(false); }
        catch (Exception error) { workerFailure = error; }
        Task? actual;
        lock (gate) actual = physicalWrite;
        Exception? callbackFailure = null;
        if (actual is not null)
            try { await actual.ConfigureAwait(false); }
            catch (Exception error) { callbackFailure = error; }
        if (workerFailure is not null && callbackFailure is not null)
            throw new AggregateException("Physical output worker and its final write both ended with failure.", workerFailure, callbackFailure);
        if (workerFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(workerFailure).Throw();
        if (callbackFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(callbackFailure).Throw();
    }
}
