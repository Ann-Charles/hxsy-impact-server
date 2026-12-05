using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;
using Impact.Server.Persistence;

namespace Impact.PersistenceHost;

internal sealed class ArchiveServiceApplicationFactory : IServiceApplicationFactory
{
    public IServiceApplication Create(ServiceHostContext context) => new ArchiveServiceApplication();
}

// One native Archive execution authority, exposed through the common lifecycle.
// No new dispatcher, PG pool, role state or management SQL probe is created.
internal sealed class ArchiveServiceApplication : IServiceApplication, IServiceManagementApplication
{
    private readonly object phaseGate = new();
    private ArchiveComposition? composition;
    private ArchiveFoundationHost? host;
    private ServiceRpcServer? accountRpc;
    private byte[]? accountRpcKey;
    private ArchiveProcessLease? nativeLease;
    private byte[]? authenticationKey;
    private Task? runtime;
    private Task<ServiceDrainResult>? drain;
    private Task? stop;
    private string? failure;
    private int admissionClosed;
    private int started;

    public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        context.Identity.RequireKind(ServiceKind.Archive);
        var native = context.Options.NativeArchiveConfigurationFile
            ?? throw new InvalidDataException("Archive requires its explicitly selected native configuration.");
        var options = ArchiveHostOptions.Load(native);
        RequireConfigurationBoundary(context, options);
        authenticationKey = options.LoadAuthenticationKey();
        RequireSeparateOperatorKey(context, authenticationKey);
        var identity = new ArchiveProcessIdentity(context.Identity.InstanceId, context.BuildHash,
            context.ProcessId, context.StartedUtc);
        try
        {
            // The common deployment lock and old native lock protect distinct
            // entry paths. Both remain held through incomplete drain/recovery.
            nativeLease = ArchiveProcessLease.Acquire(options.ProcessLockFile, identity);
            composition = new(options); // RequireReady only; ordinary start never installs schema.
            host = new(options, identity, authenticationKey, composition.Dispatcher);
            if (Volatile.Read(ref admissionClosed) != 0) host.BeginDrain();
            runtime = host.RunAsync(CancellationToken.None);
            await host.Started.ConfigureAwait(false);
            if(context.Options.ApplicationConfigurationFile is not null)
            {
                var policy=ArchiveAccountRpcConfiguration.Load(context,options);
                accountRpcKey=policy.LoadKey();RequireSeparateOperatorKey(context,accountRpcKey);
                if(CryptographicOperations.FixedTimeEquals(authenticationKey,accountRpcKey))
                    throw new InvalidDataException("Login service RPC and Game v2 authentication require distinct key material.");
                accountRpc=new(new ServiceRpcServerOptions {Identity=context.Identity,BuildHash=context.BuildHash,
                    Address=System.Net.IPAddress.Parse(policy.BindAddress),Port=policy.Port,Key=accountRpcKey,
                    AllowedPeers=policy.AllowedLoginPeers,MaximumConnections=policy.MaximumConnections,
                    MaximumPendingRequests=policy.MaximumPendingRequests,MaximumRetainedBytes=policy.MaximumRetainedBytes,
                    MaximumFrameBytes=65536,HandshakeTimeoutMilliseconds=policy.HandshakeTimeoutMilliseconds,
                    WriteTimeoutMilliseconds=policy.WriteTimeoutMilliseconds},
                    new ArchiveAccountRpcHandler(composition.Dispatcher,context.Identity,policy));
                if(Volatile.Read(ref admissionClosed)!=0)accountRpc.CloseAdmission();
                await accountRpc.StartAsync(CancellationToken.None).ConfigureAwait(false);
            }
            Volatile.Write(ref started, 1);
        }
        catch (Exception error)
        {
            Volatile.Write(ref failure, "Archive native startup requires recovery (" + error.GetType().Name + ").");
            CloseAdmission();
            throw;
        }
    }

    public ServiceApplicationHealth ObserveHealth()
    {
        var current = composition;
        var native = host;
        if (current is null || native is null || Volatile.Read(ref started) == 0)
            return new(failure is null ? ServiceHealthState.Alive : ServiceHealthState.RecoveryRequired,
                failure ?? "Archive application has not established its actual PG executor and native listeners.",
                false, [], null, 0, new(0, 1, 0, 1, 0, 0), []);
        var installed = current.Dispatcher.State;
        var execution = current.Dispatcher.Snapshot();
        var queue = new ServiceQueueHealth(execution.RetainedBytes, execution.MaximumRetainedBytes,
            execution.Pending, execution.MaximumPending, execution.OldestAgeMilliseconds,
            execution.UnresolvedOperations);
        var diagnostic = Volatile.Read(ref failure) ?? native.RuntimeFailure ?? native.RecoveryReason;
        if(accountRpc?.Completion.IsFaulted==true)
            diagnostic="Archive Login service listener failed; its accepted roots remain owned.";
        var state = diagnostic is not null ? ServiceHealthState.RecoveryRequired
            : execution.Draining || execution.Closed || native.GracefullyStopped ? ServiceHealthState.Draining
            : execution.UnresolvedOperations != 0 || queue.IsOverBudget() ? ServiceHealthState.Degraded
            : installed.PersistenceReady ? ServiceHealthState.Ready : ServiceHealthState.Alive;
        var admits = diagnostic is null && installed.PersistenceReady && installed.AdmitsNewWork
            && Volatile.Read(ref admissionClosed) == 0 && !queue.IsOverBudget() && !native.GracefullyStopped;
        return new(state, diagnostic ?? installed.ReadinessReason, admits,
            installed.PersistenceReady ? [ServiceCapability.Persistence, ServiceCapability.ReceiptResolution] : [],
            installed.CatalogSha256, installed.SchemaRevision, queue, []);
    }
    public ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
    {
        if(Volatile.Read(ref started)==0 || Volatile.Read(ref admissionClosed)!=0 || composition is null)
            return ValueTask.FromResult(new ServiceManagementResult(503,ArchiveJson.ToElement(new {message="Archive 尚未就绪或正在排空。"})));
        if(request.Operation is ServiceManagementOperation.ConfigurationRead or ServiceManagementOperation.ConfigurationReload)
        {
            var current=composition.ReadConfiguration(request.Operation==ServiceManagementOperation.ConfigurationReload);
            return ValueTask.FromResult(new ServiceManagementResult(200,ArchiveJson.ToElement(new {current.Revision,configurationHash=ServerRuntimeConfiguration.ContentHash(current)})));
        }
        if(request.Operation is ServiceManagementOperation.MallSnapshotRead or ServiceManagementOperation.MallSnapshotReload)
        {
            var current=composition.ReadMall(request.Operation==ServiceManagementOperation.MallSnapshotReload);
            return ValueTask.FromResult(new ServiceManagementResult(200,ArchiveJson.ToElement(new {current.Revision,configurationHash=ItemMallManagementStore.ContentHash(current)})));
        }
        throw new InvalidDataException("Archive operator port only accepts closed operating snapshot observation/reload.");
    }

    public void CloseAdmission()
    {
        Interlocked.Exchange(ref admissionClosed, 1);
        host?.BeginDrain();
        accountRpc?.CloseAdmission();
        composition?.Dispatcher.BeginDrain();
    }

    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CloseAdmission();
        lock (phaseGate) return drain ??= DrainToCompletionAsync();
    }

    private async Task<ServiceDrainResult> DrainToCompletionAsync()
    {
        await Task.Yield();
        while (true)
        {
            var native = host;
            if (native is null)
                return new(true, 0, "Archive startup did not admit native work; its partial resources may now be retired.");
            try
            {
                if(accountRpc is not null)await accountRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
                var unresolved = await native.DrainCommittedAsync(CancellationToken.None).ConfigureAwait(false);
                if (unresolved == 0)
                {
                    Volatile.Write(ref failure, null);
                    return new(true, 0, "Archive accepted PG work and the actual output prefix have completed.");
                }
                Volatile.Write(ref failure, "Archive retains unresolved roots; original v2 receipt and owner recovery remain available.");
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException)
            { Volatile.Write(ref failure, "Archive accepted output/drain remains incomplete; no successful stop is asserted."); }
            // This is the original owned lifecycle task. Manager timeout or a
            // disconnected caller cannot cancel it, replay SQL or discard roots.
            await Task.Delay(250).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (phaseGate)
        {
            if (drain?.IsCompletedSuccessfully != true || !drain.Result.Completed || drain.Result.UnresolvedOperations != 0)
                throw new InvalidOperationException("Archive stop requires its original completed PG/output drain.");
            return stop ??= StopToCompletionAsync();
        }
    }

    private async Task StopToCompletionAsync()
    {
        await Task.Yield();
        while (host is { } native && !native.GracefullyStopped)
        {
            try { await native.StopAsync(CancellationToken.None,
                accountRpc is null?null:token=>accountRpc.DrainAsync(token)).ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException)
            {
                Volatile.Write(ref failure, "Archive final native stop remains unresolved; recovery and ownership are retained.");
                await Task.Delay(250).ConfigureAwait(false);
            }
        }
        if(accountRpc is not null)await accountRpc.StopAsync(CancellationToken.None).ConfigureAwait(false);
        if (runtime is not null)
        {
            try { await runtime.ConfigureAwait(false); }
            catch when (host?.GracefullyStopped == true)
            { /* A prior listener fault settled only after the real drain. */ }
        }
        if (host is not null) await host.DisposeAsync().ConfigureAwait(false);
        if (composition is not null) await composition.DisposeAsync().ConfigureAwait(false);
        nativeLease?.Dispose();
        if (authenticationKey is not null) CryptographicOperations.ZeroMemory(authenticationKey);
        if(accountRpcKey is not null)CryptographicOperations.ZeroMemory(accountRpcKey);
        Volatile.Write(ref failure, null);
    }

    private static void RequireConfigurationBoundary(ServiceHostContext context, ArchiveHostOptions options)
    {
        if (!Path.TrimEndingDirectorySeparator(options.Workspace).Equals(
            Path.TrimEndingDirectorySeparator(context.Options.Workspace), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive native and management configurations must identify the same workspace.");
        if (context.Options.ManagementPort == options.ControlPort || context.Options.ManagementPort == options.DataPort)
            throw new InvalidDataException("Archive management and native v2 endpoints must remain distinct.");
        var runtimeRoot = Path.Combine(options.Workspace, "work", "runtime");
        RequireRuntimePath(runtimeRoot, options.ProcessLockFile);
        RequireRuntimePath(runtimeRoot, options.AuthenticationKeyFile);
        var reserved = new[] { context.Options.ProcessLockFile, context.Options.StateFile,
            context.Options.ConfigurationFile, context.Options.ManagementAuthenticationKeyFile,
            context.Options.NativeArchiveConfigurationFile! };
        if (reserved.Any(path => options.ProcessLockFile.Equals(path, StringComparison.OrdinalIgnoreCase))
            || reserved.Any(path => options.AuthenticationKeyFile.Equals(path, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Archive locks, application configuration and operator/service materials must remain separate.");
    }

    private static void RequireRuntimePath(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        path = Path.GetFullPath(path);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive native runtime files must remain inside ignored work/runtime.");
        for (var entry = new FileInfo(path) as FileSystemInfo; entry is not null; entry = entry switch
            { FileInfo file => file.Directory, DirectoryInfo directory => directory.Parent, _ => null })
        {
            if (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Archive runtime paths cannot follow reparse aliases.");
            if (entry.FullName.Equals(root, StringComparison.OrdinalIgnoreCase)) break;
        }
    }

    private static void RequireSeparateOperatorKey(ServiceHostContext context, byte[] nativeKey)
    {
        byte[]? operatorKey = null;
        try
        {
            operatorKey = Convert.FromBase64String(File.ReadAllText(context.Options.ManagementAuthenticationKeyFile).Trim());
            if (CryptographicOperations.FixedTimeEquals(nativeKey, operatorKey))
                throw new InvalidDataException("Operator lifecycle and native service authentication require different key material.");
        }
        finally { if (operatorKey is not null) CryptographicOperations.ZeroMemory(operatorKey); }
    }
}
