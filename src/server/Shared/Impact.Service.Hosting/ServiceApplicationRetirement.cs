namespace Impact.Service.Hosting;

// Normal drain remains the application's prerequisite. A producer that already
// failed is different from a resource-retirement failure: its exact task must
// settle and its original exception is observed, while every cleanup is tried.
public sealed class ServiceApplicationRetirement
{
    private readonly List<Exception> cleanupFailures = [];

    public static async Task ObserveProducerAsync(Task producer, CancellationToken stopping,
        Action<Exception> observeFailure)
    {
        ArgumentNullException.ThrowIfNull(producer);
        ArgumentNullException.ThrowIfNull(observeFailure);
        try { await producer.ConfigureAwait(false); }
        catch (OperationCanceledException) when (producer.IsCanceled && stopping.IsCancellationRequested) { }
        catch (Exception) when (producer.IsFaulted)
        {
            // Task.Exception retains all original WhenAll failures, not merely
            // the first exception rethrown by await. No timeout or IsCompleted
            // shortcut can convert a still-running producer into retirement.
            observeFailure(producer.Exception!);
        }
    }

    public async Task CleanupAsync(string stage, Func<Task> cleanup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stage);
        ArgumentNullException.ThrowIfNull(cleanup);
        try { await cleanup().ConfigureAwait(false); }
        catch (Exception error)
        { cleanupFailures.Add(new InvalidOperationException("Application cleanup failed: " + stage, error)); }
    }

    public void RequireComplete()
    {
        if (cleanupFailures.Count != 0)
            throw new AggregateException("Actual application cleanup did not complete successfully.", cleanupFailures);
    }
}
