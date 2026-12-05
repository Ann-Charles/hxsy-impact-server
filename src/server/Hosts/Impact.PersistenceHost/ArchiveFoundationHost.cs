using System.Collections.Concurrent;
using System.Net.Sockets;
using Impact.Persistence.Contracts;

namespace Impact.PersistenceHost;

/// <summary>Independent authenticated transport; business execution is composed through its bounded dispatcher.</summary>
internal sealed class ArchiveFoundationHost : IAsyncDisposable
{
    internal const string ReadinessReason = "FoundationOnly: persistent reads, batch execution and owner lifecycle are not installed.";
    internal static readonly ArchiveCapability[] Capabilities = [ArchiveCapability.Handshake, ArchiveCapability.Health];

    private readonly ArchiveHostOptions options;
    private readonly ArchiveProcessIdentity identity;
    private readonly byte[] authenticationKey;
    private readonly IArchiveRequestDispatcher? dispatcher;
    private readonly ConcurrentDictionary<long, ArchiveConnection> connections = new();
    private readonly ConcurrentDictionary<Guid, Guid> sessions = new();
    private readonly CancellationTokenSource readShutdown = new();
    private readonly CancellationTokenSource admissionShutdown = new();
    private readonly object lifecycleGate = new();
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? stoppingTask;
    private Task? legacyShutdownTask;
    private Task? controlAdmission;
    private Task? dataAdmission;
    private string? recoveryReason;
    private string? runtimeFailure;
    private readonly TcpListener controlListener;
    private readonly TcpListener dataListener;
    private readonly SemaphoreSlim controlSlots;
    private readonly SemaphoreSlim dataSlots;
    private long connectionSequence;
    private int running;
    private int disposed;

    internal Task Started => started.Task;
    internal bool GracefullyStopped => stopped.Task.IsCompletedSuccessfully;
    internal string? RecoveryReason => Volatile.Read(ref recoveryReason);
    internal string? RuntimeFailure => Volatile.Read(ref runtimeFailure);

    public ArchiveFoundationHost(ArchiveHostOptions options, ArchiveProcessIdentity identity, byte[] authenticationKey,
        IArchiveRequestDispatcher? dispatcher = null)
    {
        this.options = options;
        this.identity = identity;
        this.authenticationKey = authenticationKey;
        this.dispatcher = dispatcher;
        controlListener = new TcpListener(options.Address, options.ControlPort);
        dataListener = new TcpListener(options.Address, options.DataPort);
        controlSlots = new SemaphoreSlim(options.MaxControlConnections, options.MaxControlConnections);
        dataSlots = new SemaphoreSlim(options.MaxDataConnections, options.MaxDataConnections);
    }

    public async Task RunAsync(CancellationToken shutdown)
    {
        if (Interlocked.Exchange(ref running, 1) != 0)
            throw new InvalidOperationException("An Archive host can be run only once.");
        using var shutdownRegistration = shutdown.Register(RequestLegacyShutdown);
        Task? control = null;
        Task? data = null;
        try
        {
            lock (lifecycleGate)
            {
                if (admissionShutdown.IsCancellationRequested) { started.TrySetResult(); return; }
                controlListener.Start(options.MaxControlConnections);
                dataListener.Start(options.MaxDataConnections);
                Console.WriteLine($"Archive transport started instance={identity.InstanceId:D} pid={identity.ProcessId} build={identity.Build} contract={ArchiveProtocol.CurrentVersion} control={options.BindAddress}:{options.ControlPort} data={options.BindAddress}:{options.DataPort} persistenceReady={dispatcher?.State.PersistenceReady == true}");
                control = controlAdmission = AcceptAsync(controlListener, ArchiveChannel.Control, controlSlots, admissionShutdown.Token);
                data = dataAdmission = AcceptAsync(dataListener, ArchiveChannel.Data, dataSlots, admissionShutdown.Token);
                started.TrySetResult();
            }
            // Observe a failed listener without forgetting already accepted PG.
            var completedListener = await Task.WhenAny(control, data);
            await completedListener;
            if (!admissionShutdown.IsCancellationRequested)
                throw new IOException("An Archive listener ended before its explicit lifecycle stop.");
            await Task.WhenAll(control, data);
            await stopped.Task;
        }
        catch (Exception error)
        {
            Volatile.Write(ref runtimeFailure, "Archive native transport requires lifecycle recovery (" + error.GetType().Name + ").");
            BeginDrain();
            if (!started.Task.IsCompletedSuccessfully)
            {
                started.TrySetException(error);
                throw;
            }
            // Existing authenticated controls and PG work remain available.
            // Only an explicit successful recovery/drain may release this host.
            await stopped.Task;
            throw;
        }
    }

    private async Task AcceptAsync(TcpListener listener, ArchiveChannel channel, SemaphoreSlim slots,
        CancellationToken cancellation)
    {
        await Task.Yield();
        while (!cancellation.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(cancellation); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
            catch (SocketException) when (cancellation.IsCancellationRequested) { break; }
            if (!slots.Wait(0))
            {
                client.Dispose();
                continue;
            }
            if (cancellation.IsCancellationRequested)
            {
                client.Dispose();
                slots.Release();
                break;
            }
            var id = Interlocked.Increment(ref connectionSequence);
            var connection = new ArchiveConnection(client, channel, options, identity, authenticationKey,
                readShutdown.Token, sessions, dispatcher);
            if (!connections.TryAdd(id, connection))
            {
                client.Dispose();
                slots.Release();
                throw new InvalidOperationException("Archive connection identity collision.");
            }
            connection.Start(() =>
            {
                slots.Release();
                connections.TryRemove(id, out _);
            });
        }
    }

    internal void BeginDrain() => dispatcher?.BeginDrain();

    internal async Task<int> DrainCommittedAsync(CancellationToken cancellationToken)
    {
        BeginDrain();
        var unresolved = dispatcher is null ? 0 : await dispatcher.DrainCommittedAsync(cancellationToken).ConfigureAwait(false);
        var active = connections.Values.ToArray();
        await Task.WhenAll(active.Select(connection => connection.FlushAcceptedPrefixAsync(cancellationToken))).ConfigureAwait(false);
        Volatile.Write(ref recoveryReason, unresolved == 0 ? null : "Archive retains unresolved fixed roots; authenticated resolution remains open.");
        return unresolved;
    }

    internal async Task StopAsync(CancellationToken cancellationToken,
        Func<CancellationToken,Task>? additionalOutputPrefix=null)
    {
        Task task;
        lock (lifecycleGate) task = stoppingTask ??= StopCoreAsync(cancellationToken,additionalOutputPrefix);
        try { await task.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch
        {
            lock (lifecycleGate)
                if (ReferenceEquals(stoppingTask, task) && task.IsCompleted && !GracefullyStopped) stoppingTask = null;
            throw;
        }
    }

    private async Task StopCoreAsync(CancellationToken cancellationToken,
        Func<CancellationToken,Task>? additionalOutputPrefix)
    {
        await Task.Yield();
        if (dispatcher is not null && !dispatcher.TrySealDrain())
            throw new InvalidOperationException("Archive has accepted or unresolved recovery work; final stop is not permitted.");
        try
        {
            // Seal before the prefix flush: no new PG operation can race a
            // successful drain. A failed flush reopens recovery, never data.
            var prefix = connections.Values.ToArray();
            if(additionalOutputPrefix is not null)
                await additionalOutputPrefix(cancellationToken).ConfigureAwait(false);
            await Task.WhenAll(prefix.Select(connection => connection.FlushAcceptedPrefixAsync(cancellationToken))).ConfigureAwait(false);
        }
        catch
        {
            dispatcher?.ResumeRecoveryAfterFailedSeal();
            Volatile.Write(ref recoveryReason, "Archive output prefix is incomplete; recovery controls remain available.");
            throw;
        }
        // This phase has no accepted PG operation left. Stop readers, process
        // their already buffered envelopes, then drain completion/output work.
        lock (lifecycleGate)
        {
            admissionShutdown.Cancel();
            controlListener.Stop();
            dataListener.Stop();
            readShutdown.Cancel();
        }
        try { await Task.WhenAll(controlAdmission ?? Task.CompletedTask, dataAdmission ?? Task.CompletedTask).ConfigureAwait(false); }
        catch (Exception error)
        { Volatile.Write(ref runtimeFailure, "Archive listener settled with a fault before final stop (" + error.GetType().Name + ")."); }
        var active = connections.Values.ToArray();
        await Task.WhenAll(Task.WhenAll(active.Select(connection => connection.Completion)),
            dispatcher?.DrainAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        Volatile.Write(ref recoveryReason, null);
        stopped.TrySetResult();
        Console.WriteLine($"Archive native lifecycle drained instance={identity.InstanceId:D}; accepted PG/output prefix completed.");
    }

    private void RequestLegacyShutdown()
    {
        lock (lifecycleGate) legacyShutdownTask ??= LegacyShutdownAsync();
    }

    private async Task LegacyShutdownAsync()
    {
        await Task.Yield();
        BeginDrain();
        while (!GracefullyStopped)
        {
            using var deadline = new CancellationTokenSource(options.DrainTimeoutMilliseconds);
            try
            {
                if (await DrainCommittedAsync(deadline.Token).ConfigureAwait(false) == 0)
                {
                    await StopAsync(deadline.Token).ConfigureAwait(false);
                    return;
                }
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or OperationCanceledException or TimeoutException)
            { Volatile.Write(ref recoveryReason, "Archive shutdown remains incomplete; receipts/control and process lease are retained."); }
            // Wait only for the same accepted work/recovery roots; never run a
            // new gameplay transaction or force termination to finish shutdown.
            await Task.Delay(250).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        if (!GracefullyStopped)
        {
            using var deadline = new CancellationTokenSource(options.DrainTimeoutMilliseconds);
            if (await DrainCommittedAsync(deadline.Token).ConfigureAwait(false) != 0)
                throw new InvalidOperationException("Archive disposal cannot discard an unresolved drain.");
            await StopAsync(deadline.Token).ConfigureAwait(false);
        }
        readShutdown.Dispose();
        admissionShutdown.Dispose();
        controlSlots.Dispose();
        dataSlots.Dispose();
    }
}
