namespace Impact.Server.Hosting;

// One independent timer/worker per loaded scene. There is no per-round join,
// no overlap within a scene and no growing backlog when its callback is slow.
public sealed class SceneTickScheduler<TScene>(Func<TScene, TimeSpan> interval, Action<TScene> tick,
    Action<TScene, Exception> fault, CancellationToken cancellationToken) : IAsyncDisposable where TScene : class
{
    private readonly object gate = new();
    private sealed class Worker(CancellationToken globalStop)
    {
        internal CancellationTokenSource Stop { get; } = CancellationTokenSource.CreateLinkedTokenSource(globalStop);
        internal Task Task = System.Threading.Tasks.Task.CompletedTask;
        internal bool Restart;
        internal volatile bool Faulted;
        internal Task? StopCompletion;
    }
    private readonly Dictionary<TScene, Worker> workers = new(ReferenceEqualityComparer.Instance);
    private readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    private bool disposed;
    private Task? shutdown;
    public int WorkerCount { get { lock (gate) return workers.Count; } }

    public bool EnsureStarted(TScene scene)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (stop.IsCancellationRequested) return false;
            if (workers.TryGetValue(scene, out var existing))
            {
                if (existing.Faulted) return false;
                if (!existing.Stop.IsCancellationRequested) return false;
                // The previous callback must finish before a reconnect can
                // start the same actual scene. Never overlap two workers.
                existing.Restart = true; return true;
            }
            Start(scene);
            return true;
        }
    }

    private void Start(TScene scene)
    {
        var worker = new Worker(stop.Token);
        workers.Add(scene, worker);
        worker.Task = Task.Run(() => RunAsync(scene, worker), CancellationToken.None);
    }

    // An exact last-owner retirement removes its timer, rather than leaving
    // an idle scene on a periodic scan. Cancellation never aborts a callback.
    public Task StopAsync(TScene scene)
    {
        lock (gate)
        {
            if (!workers.TryGetValue(scene, out var worker)) return Task.CompletedTask;
            if (worker.Faulted) return worker.Task;
            worker.Restart = false;
            if (worker.StopCompletion is { } pending) return pending;
            var cancellation = worker.Stop.CancelAsync();
            return worker.StopCompletion = AwaitStop(worker, cancellation);
        }
    }

    private static async Task AwaitStop(Worker worker, Task cancellation)
    {
        try { await cancellation.ConfigureAwait(false); await worker.Task.ConfigureAwait(false); }
        finally { worker.Stop.Dispose(); }
    }

    private async Task RunAsync(TScene scene, Worker worker)
    {
        try
        {
            using var timer = new PeriodicTimer(interval(scene));
            while (await timer.WaitForNextTickAsync(worker.Stop.Token).ConfigureAwait(false))
            {
                if (worker.Stop.IsCancellationRequested) break;
                tick(scene);
                // The callback can arm a new skill deadline. Compute the next
                // wait from that committed state, preserving a single worker.
                timer.Period = interval(scene);
            }
        }
        catch (OperationCanceledException) when (worker.Stop.IsCancellationRequested) { }
        // An unexpected callback failure stops this worker. Never silently
        // restart an uncertain cut or take down other scene workers.
        catch (Exception error) { worker.Faulted = true; fault(scene, error); }
        finally
        {
            lock (gate)
            {
                if (!worker.Faulted && workers.TryGetValue(scene, out var current) && ReferenceEquals(current, worker))
                {
                    workers.Remove(scene);
                    if (worker.Restart && !disposed && !stop.IsCancellationRequested) Start(scene);
                }
            }
            if (worker.StopCompletion is null) worker.Stop.Dispose();
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (shutdown is not null) return new(shutdown);
            disposed = true;
            // Mark cancellation before yielding the caller. A queued drain
            // must not leave another timer round admissible during shutdown.
            var cancellation = stop.CancelAsync();
            var pending = workers.Values.Select(worker => worker.Task).ToArray();
            shutdown = DrainAsync(pending, cancellation);
            return new(shutdown);
        }
    }

    private async Task DrainAsync(Task[] pending, Task cancellation)
    {
        await cancellation.ConfigureAwait(false);
        try { await Task.WhenAll(pending).ConfigureAwait(false); }
        finally
        {
            lock (gate) workers.Clear();
            stop.Dispose();
        }
    }
}
