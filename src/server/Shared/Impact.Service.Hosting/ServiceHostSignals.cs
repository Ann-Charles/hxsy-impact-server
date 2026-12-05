using System.Runtime.InteropServices;

namespace Impact.Service.Hosting;

// Registrations live for the actual retained host lifetime, including startup
// failure/recovery. A signal requests the same owned drain, never kills a host.
internal sealed class ServiceHostSignals : IDisposable
{
    private readonly SemaphoreSlim retry = new(0, 1);
    private readonly ConsoleCancelEventHandler cancel;
    private readonly CancellationTokenRegistration external;
    private readonly PosixSignalRegistration? term;
    private int disposed;

    internal ServiceHostSignals(ServiceLifecycleCoordinator lifecycle, CancellationToken cancellationToken)
    {
        void RequestStop()
        {
            if (Volatile.Read(ref disposed) != 0) return;
            try { if (retry.CurrentCount == 0) retry.Release(); }
            catch (SemaphoreFullException) { }
            catch (ObjectDisposedException) { return; }
            if (lifecycle.Exit.Task.IsCompleted) return;
            var pending = lifecycle.StopFromSignalAsync();
            _ = pending.ContinueWith(completed =>
            {
                if (completed.IsFaulted)
                    lifecycle.MarkRecovery("Local signal drain failed: " + completed.Exception!.GetBaseException().GetType().Name);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        cancel = (_, eventArgs) => { eventArgs.Cancel = true; RequestStop(); };
        Console.CancelKeyPress += cancel;
        external = cancellationToken.Register(RequestStop);
        if (!OperatingSystem.IsWindows())
            term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal => { signal.Cancel = true; RequestStop(); });
    }

    internal Task WaitForRetryAsync() => retry.WaitAsync();
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        Console.CancelKeyPress -= cancel;
        external.Dispose(); term?.Dispose(); retry.Dispose();
    }
}
