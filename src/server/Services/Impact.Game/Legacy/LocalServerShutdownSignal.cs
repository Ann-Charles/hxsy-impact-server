namespace Impact.Server.Hosting;

// The owned Windows runtime exposes only a stop signal, routed through its existing shutdown/drain path.
internal sealed class LocalServerShutdownSignal : IDisposable
{
    private readonly EventWaitHandle? signal;
    private readonly RegisteredWaitHandle? registration;

    public LocalServerShutdownSignal(CancellationTokenSource shutdown)
    {
        if (!OperatingSystem.IsWindows()) return;
        signal = new(false, EventResetMode.ManualReset, $"Local\\ImpactServerShutdown-{Environment.ProcessId}");
        registration = ThreadPool.RegisterWaitForSingleObject(signal, static (state, _) =>
        {
            try { ((CancellationTokenSource)state!).Cancel(); }
            catch (ObjectDisposedException) { }
        }, shutdown, Timeout.Infinite, executeOnlyOnce: true);
    }

    public void Dispose()
    {
        registration?.Unregister(null);
        signal?.Dispose();
    }
}
