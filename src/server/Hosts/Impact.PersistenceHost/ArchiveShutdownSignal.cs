namespace Impact.PersistenceHost;

internal sealed class ArchiveShutdownSignal : IDisposable
{
    private readonly EventWaitHandle? signal;
    private readonly RegisteredWaitHandle? registration;
    internal ArchiveShutdownSignal(CancellationTokenSource shutdown)
    {
        if(!OperatingSystem.IsWindows())return;
        signal=new(false,EventResetMode.ManualReset,$"Local\\ImpactArchiveShutdown-{Environment.ProcessId}");
        registration=ThreadPool.RegisterWaitForSingleObject(signal,static(state,_)=>{
            try{((CancellationTokenSource)state!).Cancel();}catch(ObjectDisposedException){}
        },shutdown,Timeout.Infinite,true);
    }
    public void Dispose(){registration?.Unregister(null);signal?.Dispose();}
}
