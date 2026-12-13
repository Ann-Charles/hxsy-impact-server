using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Game;

public sealed class GameApplicationFactory : IServiceApplicationFactory
{
    public IServiceApplication Create(ServiceHostContext context) => new GameApplication();
}

internal sealed partial class GameApplication : IServiceApplication, IServiceRpcHandler
{
    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new();
    private LegacyGameAuthorityLease? authority;
    private BusinessRuntimeSettings? databases;
    private LocalServer? kernel;
    private GameRpcHandler? handler;
    private GameMapBridge? mapBridge;
    private ServiceRpcServer? rpc;
    private ServiceRpcServer? mapRpc;
    private ServiceRpcClient? login;
    private ServiceRpcClient? map;
    private Task? runtime, watch, stop, startupPeers;
    private readonly List<Exception> retiredProducerFailures = [];
    private Task<ServiceDrainResult>? drain;
    private GameApplicationConfiguration? options;
    private byte[]? gatewayKey, loginKey, mapKey;
    private string? failure;
    private int closed, ready;

    public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
    {
        context.Identity.RequireKind(ServiceKind.Game); cancellationToken.ThrowIfCancellationRequested();
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        options = GameApplicationConfiguration.Load(context);
        authority = LegacyGameAuthorityLease.Acquire(context.Options.Workspace, requireRecordedCombinedRetired: true);
        gatewayKey = GameApplicationConfiguration.Key(options.AuthenticationKeyFile);
        loginKey = GameApplicationConfiguration.Key(options.LoginAuthenticationKeyFile);
        mapKey = GameApplicationConfiguration.Key(options.MapAuthenticationKeyFile);
        var operatorKey = GameApplicationConfiguration.Key(context.Options.ManagementAuthenticationKeyFile);
        try
        {
            if (CryptographicOperations.FixedTimeEquals(gatewayKey, loginKey)
                || CryptographicOperations.FixedTimeEquals(gatewayKey, operatorKey)
                || CryptographicOperations.FixedTimeEquals(loginKey, operatorKey)
                || CryptographicOperations.FixedTimeEquals(mapKey, operatorKey)
                || CryptographicOperations.FixedTimeEquals(mapKey, gatewayKey)
                || CryptographicOperations.FixedTimeEquals(mapKey, loginKey))
                throw new InvalidDataException("Game service and operator authentication materials must be distinct.");
        }
        finally { CryptographicOperations.ZeroMemory(operatorKey); }
        login = new(new ServiceRpcClientOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Host = options.LoginHost, Port = options.LoginPort,
            ExpectedKind = ServiceKind.Login, ExpectedDeploymentId = options.LoginDeploymentId, Key = loginKey
        });
        map = new(new ServiceRpcClientOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Host = options.MapHost, Port = options.MapPort,
            ExpectedKind = ServiceKind.Map, ExpectedDeploymentId = options.MapDeploymentId, ExpectedInstanceId = options.MapInstanceId, Key = mapKey
        }, this);
        // The authenticated Map listener exists before outbound connection.
        // Its lazy handler grants no business admission until the actual bridge
        // is installed; neither service waits for the other's Ready state.
        mapRpc = new(new ServiceRpcServerOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Address = IPAddress.Parse(options.BindAddress),
            Port = options.MapInboundPort, Key = mapKey, AllowedPeers = options.AllowedMaps
        }, this);
        if (Volatile.Read(ref closed) != 0) mapRpc.CloseAdmission();
        await mapRpc.StartAsync(CancellationToken.None).ConfigureAwait(false);
        startupPeers = Task.WhenAll(login.ConnectAsync(startup.Token), ConnectMapStartupAsync(startup.Token));
        await startupPeers.ConfigureAwait(false);
        databases = await BusinessRuntimeSettings.LoadForGameAsync(context.Options.Workspace, startup.Token,
            serviceIdentity: context.Identity, serviceBuildHash: context.BuildHash).ConfigureAwait(false);
        var created = new TaskCompletionSource<LocalServer>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Composition has a substantial synchronous prefix. Publish the
        // constructed configuration owner in its callback, before RunAsync's
        // prefix can wait on another service. Only configuration is exposed;
        // actor/business admission still requires the fully started bridge.
        Console.WriteLine("Game startup phase: composing kernel.");
        runtime = Task.Run(() => WorldComposition.RunAsync(new ServerOptions(context.Options.Workspace,
            WorldPort: options.WorldPort, ZonePort: options.ZonePort, ExternalListenersEnabled: false,
            PublicAddress: options.PublicAddress),
            databases, value =>
            {
                Volatile.Write(ref kernel, value);
                created.TrySetResult(value);
                Console.WriteLine("Game startup phase: kernel constructed; configuration source available.");
            }, lifetime.Token));
        var first = await Task.WhenAny(created.Task, runtime).WaitAsync(startup.Token).ConfigureAwait(false);
        if (first == runtime) await runtime.ConfigureAwait(false);
        kernel = await created.Task.WaitAsync(startup.Token).ConfigureAwait(false);
        var initialized = await Task.WhenAny(kernel.Started, runtime).WaitAsync(startup.Token).ConfigureAwait(false);
        if (initialized == runtime) await runtime.ConfigureAwait(false);
        await kernel.Started.WaitAsync(startup.Token).ConfigureAwait(false);
        Console.WriteLine("Game startup phase: kernel started.");
        mapBridge = new(context, kernel, map);
        kernel.ModernMallClaim = mapBridge.ClaimMallAsync;
        kernel.ModernGuildInput = mapBridge.UpdateGuildAsync;
        handler = new(kernel, login, options.MaximumConnections, mapBridge);
        kernel.RemoteWorldTicketConsumer = handler.ConsumeWorldAsync;
        if (Volatile.Read(ref closed) != 0) handler.CloseAdmission();
        rpc = new(new ServiceRpcServerOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Address = IPAddress.Parse(options.BindAddress),
            Port = options.Port, Key = gatewayKey, AllowedPeers = options.AllowedGateways
        }, handler);
        if (Volatile.Read(ref closed) != 0) rpc.CloseAdmission();
        await rpc.StartAsync(CancellationToken.None).ConfigureAwait(false);
        startup.Token.ThrowIfCancellationRequested();
        watch = WatchRoutesAsync(); Volatile.Write(ref ready, 1);
        Console.WriteLine("Game startup phase: business bridge ready.");
    }
    private async Task ConnectMapStartupAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { await map!.ConnectAsync(cancellationToken).ConfigureAwait(false); return; }
            catch (System.Net.Sockets.SocketException) { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
        }
    }
    public ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        var configurationOwner = Volatile.Read(ref kernel);
        if (operation == ServiceRpcOperation.GameConfigurationRead && context.Source == map?.TargetIdentity
            && context.Target.Kind == ServiceKind.Game && configurationOwner is not null)
            return ValueTask.FromResult(Impact.Persistence.Contracts.ArchiveJson.ToElement(configurationOwner.ManagementConfiguration.Current));
        if (mapBridge is null || context.Source != map?.TargetIdentity || context.Target.Kind != ServiceKind.Game)
            throw new InvalidDataException("Only the exact original Map may enter the ready Game bridge.");
        return mapBridge.HandleAsync(context, operation, requestId, arguments, acceptedLifetime);
    }
    private async Task WatchRoutesAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(lifetime.Token).ConfigureAwait(false))
            {
                handler?.RetireBrokenRoutes();
                if (mapBridge is not null)
                    try { await mapBridge.ObserveCommittedPrefixesAsync().ConfigureAwait(false); }
                    catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException)
                    { Console.Error.WriteLine($"Game retains original common saved-prefix observation ({error.GetType().Name}); unrelated owners remain admitted."); }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    public ServiceApplicationHealth ObserveHealth()
    {
        var unresolved = (handler?.Unresolved ?? 0) + (mapBridge?.Unresolved ?? 0);
        var diagnostic = Volatile.Read(ref failure);
        if (runtime?.IsFaulted == true || ready != 0 && (rpc?.IsListening != true || mapRpc?.IsListening != true))
            diagnostic ??= "The actual Game runtime or authenticated service listener requires recovery.";
        var active = ready != 0 && diagnostic is null && closed == 0 && rpc?.AdmitsNewWork == true
            && mapRpc?.AdmitsNewWork == true && login?.IsConnected == true && map?.IsConnected == true;
        var state = diagnostic is not null ? ServiceHealthState.RecoveryRequired
            : closed != 0 ? ServiceHealthState.Draining : ready == 0 ? ServiceHealthState.Alive
            : unresolved != 0 || !active ? ServiceHealthState.Degraded : ServiceHealthState.Ready;
        var dependencies = new List<ServiceDependencyHealth>();
        if (login?.TargetIdentity is { } loginIdentity) dependencies.Add(new(loginIdentity, login.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded));
        if (map?.TargetIdentity is { } mapIdentity) dependencies.Add(new(mapIdentity, map.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded));
        return new(state, diagnostic ?? "Game owns character lifecycle and assets; Map owns realtime scenes through exact common completion and retirement.",
            active, ready != 0 ? [ServiceCapability.CharacterLifecycle, ServiceCapability.CharacterAssets,
                ServiceCapability.CommonOperations, ServiceCapability.ReceiptResolution] : [],
            ready != 0 ? ClientPlayerAttributeCatalog.CurrentPackageIndexSha256 : null, CharacterStore.SchemaVersion,
            new((rpc?.RetainedBytes ?? 0) + (mapRpc?.RetainedBytes ?? 0), 128L * 1024 * 1024,
                (rpc?.RetainedRequests ?? 0) + (mapRpc?.RetainedRequests ?? 0), 512,
                Math.Max(rpc?.OldestAgeMilliseconds ?? 0, mapRpc?.OldestAgeMilliseconds ?? 0), unresolved), dependencies);
    }
    public void CloseAdmission()
    { Interlocked.Exchange(ref closed, 1); rpc?.CloseAdmission(); mapRpc?.CloseAdmission(); handler?.CloseAdmission(); mapBridge?.CloseAdmission(); }
    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
    {
        CloseAdmission(); cancellationToken.ThrowIfCancellationRequested();
        lock (gate) return drain ??= DrainCoreAsync();
    }
    private async Task<ServiceDrainResult> DrainCoreAsync()
    {
        await Task.Yield();
        await DrainAcceptedMapWorkAsync(
            mapBridge is null ? null : () => mapBridge.DrainAsync(),
            rpc is null ? null : () => rpc.DrainAsync(CancellationToken.None),
            mapRpc is null ? null : () => mapRpc.DrainAsync(CancellationToken.None)).ConfigureAwait(false);
        if (handler is not null) await handler.DrainAsync().ConfigureAwait(false);
        if (rpc is not null) await rpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        if (mapRpc is not null) await mapRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        var unresolved = (handler?.Unresolved ?? 0) + (mapBridge?.Unresolved ?? 0);
        return new(unresolved == 0, unresolved, "Original World sessions, exact Map actors, character owners and accepted service reply prefixes have retired.");
    }
    internal static async Task DrainAcceptedMapWorkAsync(Func<Task>? retireMapRoutes,
        Func<Task>? drainWorldRequests, Func<Task>? drainMapRequests)
    {
        // Already accepted Game business may await its original Map Release.
        // Start real route retirement before awaiting those request/reply
        // prefixes; it can close the actual output authority they depend on.
        // Every task still completes before application drain or link disposal.
        var retirements = retireMapRoutes?.Invoke() ?? Task.CompletedTask;
        var worldRequests = drainWorldRequests?.Invoke() ?? Task.CompletedTask;
        var mapRequests = drainMapRequests?.Invoke() ?? Task.CompletedTask;
        await Task.WhenAll(retirements, worldRequests, mapRequests).ConfigureAwait(false);
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (drain?.IsCompletedSuccessfully != true || !drain.Result.Completed)
                throw new InvalidOperationException("Game stop requires its original actual session drain.");
            return stop ??= StopCoreAsync();
        }
    }
    private async Task StopCoreAsync()
    {
        await Task.Yield();
        var retirement = new ServiceApplicationRetirement();
        void Observe(Exception error)
        {
            retiredProducerFailures.Add(error);
            Console.Error.WriteLine("Game retires its settled producer failure after the original drain: " + error);
        }
        await retirement.CleanupAsync("cancel producer lifetime", () => { lifetime.Cancel(); return Task.CompletedTask; });
        if (startupPeers is not null) await retirement.CleanupAsync("observe original startup peers",
            () => ServiceApplicationRetirement.ObserveProducerAsync(startupPeers, lifetime.Token, Observe));
        if (watch is not null) await retirement.CleanupAsync("observe original route watcher",
            () => ServiceApplicationRetirement.ObserveProducerAsync(watch, lifetime.Token, Observe));
        if (runtime is not null)
        {
            if ((handler?.Unresolved ?? 0) != 0 || (mapBridge?.Unresolved ?? 0) != 0)
                throw new InvalidDataException("Game retains unresolved original business before runtime retirement.");
            await retirement.CleanupAsync("observe original kernel runtime",
                () => ServiceApplicationRetirement.ObserveProducerAsync(runtime, lifetime.Token, Observe));
        }
        while (kernel?.PendingFinalHealth > 0)
        {
            try { kernel.CompleteFinalHealth(); }
            catch (Exception error)
            {
                Volatile.Write(ref failure, "The original final HP snapshot remains unresolved (" + error.GetType().Name + ").");
                await Task.Delay(250).ConfigureAwait(false);
            }
        }
        if (rpc is not null) await retirement.CleanupAsync("Gateway RPC listener", () => rpc.StopAsync(CancellationToken.None));
        if (mapRpc is not null) await retirement.CleanupAsync("Map RPC listener", () => mapRpc.StopAsync(CancellationToken.None));
        if (databases is not null) await retirement.CleanupAsync("business runtime settings", () => databases.DisposeAsync().AsTask());
        if (login is not null) await retirement.CleanupAsync("Login client", () => login.DisposeAsync().AsTask());
        if (map is not null) await retirement.CleanupAsync("Map client", () => map.DisposeAsync().AsTask());
        await retirement.CleanupAsync("legacy authority", () => { authority?.Dispose(); return Task.CompletedTask; });
        await retirement.CleanupAsync("authentication material", () =>
        {
            if (gatewayKey is not null) CryptographicOperations.ZeroMemory(gatewayKey);
            if (loginKey is not null) CryptographicOperations.ZeroMemory(loginKey);
            if (mapKey is not null) CryptographicOperations.ZeroMemory(mapKey);
            return Task.CompletedTask;
        });
        Volatile.Write(ref ready, 0);
        retirement.RequireComplete();
    }
}
