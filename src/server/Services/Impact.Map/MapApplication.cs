using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Map;

public sealed class MapApplicationFactory : IServiceApplicationFactory
{
    public IServiceApplication Create(ServiceHostContext context) => new MapApplication();
}

internal sealed partial class MapApplication : IServiceApplication, IServiceRpcHandler
{
    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new();
    private ServiceHostContext? host;
    private MapConfiguration? options;
    private ServiceRpcServer? gameRpc, gatewayRpc;
    private ServiceRpcClient? game;
    private ClientSceneActivityCatalog? activities;
    private MapRuntime? runtime;
    private MapCommonRpcHandler? handler;
    private byte[]? gameKey, gatewayKey;
    private Task<ServiceDrainResult>? drain;
    private Task? stop, startupPeer;
    private Exception? startupFailure;
    private int ready, closed;

    public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
    {
        context.Identity.RequireKind(ServiceKind.Map); cancellationToken.ThrowIfCancellationRequested(); host = context;
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        options = MapConfiguration.Load(context);
        gameKey = MapConfiguration.Key(options.AuthenticationKeyFile); gatewayKey = MapConfiguration.Key(options.GatewayAuthenticationKeyFile);
        var operatorKey = MapConfiguration.Key(context.Options.ManagementAuthenticationKeyFile);
        try
        {
            if (CryptographicOperations.FixedTimeEquals(gameKey, gatewayKey) || CryptographicOperations.FixedTimeEquals(gameKey, operatorKey)
                || CryptographicOperations.FixedTimeEquals(gatewayKey, operatorKey))
                throw new InvalidDataException("Map's Game, Gateway and operator authorizations require distinct actual key material.");
        }
        finally { CryptographicOperations.ZeroMemory(operatorKey); }
        game = new(new ServiceRpcClientOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Host = options.GameHost, Port = options.GamePort,
            ExpectedKind = ServiceKind.Game, ExpectedDeploymentId = options.GameDeploymentId, ExpectedInstanceId = options.GameInstanceId, Key = gameKey
        }, this);
        // The real transport listeners precede peer connection and catalog
        // initialization. Lazy handlers expose no gameplay until initialized.
        gameRpc = new(new ServiceRpcServerOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Address = IPAddress.Parse(options.BindAddress),
            Port = options.Port, Key = gameKey, AllowedPeers = options.AllowedGames
        }, this);
        gatewayRpc = new(new ServiceRpcServerOptions
        {
            Identity = context.Identity, BuildHash = context.BuildHash, Address = IPAddress.Parse(options.BindAddress),
            Port = options.GatewayInboundPort, Key = gatewayKey, AllowedPeers = options.AllowedGateways
        }, this);
        if (Volatile.Read(ref closed) != 0) { gameRpc.CloseAdmission(); gatewayRpc.CloseAdmission(); }
        await Task.WhenAll(gameRpc.StartAsync(CancellationToken.None), gatewayRpc.StartAsync(CancellationToken.None)).ConfigureAwait(false);
        startupPeer = ConnectGameStartupAsync(startup.Token);
        var resources = ClientResourceCatalog.OpenDirectory(options.ClientDataDirectory, options.ClientSha256, options.ResourceIndexSha256);
        var zone = new ZoneSceneResources(resources, Console.WriteLine);
        zone.Scenes.PrepareSharedDefinitions();
        if (zone.Scenes.GetMap(options.DefaultMapClientId) is null)
            throw new InvalidDataException("Map's configured default original map ID is absent from the canonical catalog.");
        activities = new(resources, options.SceneActivitiesFile, options.ClientSha256, options.ResourceIndexSha256, log: Console.WriteLine);
        await startupPeer.ConfigureAwait(false);
        await InitializeManagementConfigurationAsync(startup.Token).ConfigureAwait(false);
        var worlds = zone.CreateRegistry(options.DefaultMapClientId, activities.GetPolicy,
            runtimePolicy: () => operatingConfiguration!.Current.Runtime.ApplyTo(options.RuntimePolicy));
        _ = worlds.Get(options.DefaultMapClientId); // Existing shared static/world preflight belongs to startup, never a first actor turn.
        runtime = new(context.Identity, game.TargetIdentity!.Value, worlds, options.ClientSha256, options.ResourceIndexSha256,
            new RemoteGameAssets(game), Console.WriteLine, options.MaximumActors);
        runtime.ConfigureGameplay(new(resources, new ClientDataCatalog(resources), zone.Scenes));
        runtime.ConfigureOperatingPolicy(() => operatingConfiguration!.Current.Runtime);
        handler = new(context, runtime, game, options);
        if (Volatile.Read(ref closed) != 0) { handler.CloseAdmission(); runtime.CloseAdmission(); }
        startup.Token.ThrowIfCancellationRequested();
        Volatile.Write(ref ready, 1);
    }
    private async Task ConnectGameStartupAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { await game!.ConnectAsync(cancellationToken).ConfigureAwait(false); return; }
            catch (System.Net.Sockets.SocketException) { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
        }
    }
    private bool AdmitsNewWork => ready != 0 && closed == 0 && game?.IsConnected == true
        && gameRpc?.AdmitsNewWork == true && gatewayRpc?.AdmitsNewWork == true;
    public ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (context.Target != host?.Identity || context.Source.Kind is not (ServiceKind.Game or ServiceKind.Gateway))
            throw new InvalidDataException("Map's application only accepts its authenticated Game and Gateway peers.");
        if (operation == ServiceRpcOperation.BusinessHealth)
            return ValueTask.FromResult(ArchiveJson.ToElement(new ServiceBusinessHealthResult(context.Target, AdmitsNewWork,
                "Map owns canonical scene runtime; new gameplay requires initialized catalogs and the original authenticated Game.")));
        if (handler is null || context.Source.Kind == ServiceKind.Game && context.Source != game?.TargetIdentity)
            throw new InvalidDataException("Map cannot accept gameplay before its exact Game authority and real runtime are installed.");
        return handler.HandleAsync(context, operation, requestId, arguments, acceptedLifetime);
    }
    public ServiceApplicationHealth ObserveHealth()
    {
        var unknown = (handler?.Unresolved ?? 0) + (runtime?.UnresolvedCostCount ?? 0);
        var sceneFaults = runtime?.SceneFaults.Count ?? 0;
        var broken = ready != 0 && (gameRpc?.IsListening != true || gatewayRpc?.IsListening != true);
        var active = AdmitsNewWork && !broken;
        var state = broken ? ServiceHealthState.RecoveryRequired : closed != 0 ? ServiceHealthState.Draining
            : ready == 0 ? ServiceHealthState.Alive : !active || unknown != 0 || sceneFaults != 0 ? ServiceHealthState.Degraded : ServiceHealthState.Ready;
        var reason = broken ? "Map's real service listener requires recovery."
            : closed != 0 ? "Map closes new actor/input admission while preserving original common completion and exact retirement."
            : ready == 0 ? "Map transport is initializing; no actor business is admitted."
            : sceneFaults != 0 || unknown != 0 ? "Affected scene/actor participants retain recovery; unrelated qualified scenes remain separately admitted."
            : "Map owns scene Tick, AI, combat, AOI and ground state; assets remain at the original Game authority.";
        var bytes = (gameRpc?.RetainedBytes ?? 0) + (gatewayRpc?.RetainedBytes ?? 0);
        var pending = (gameRpc?.RetainedRequests ?? 0) + (gatewayRpc?.RetainedRequests ?? 0);
        return new(state, reason, active, ready != 0 ? [ServiceCapability.SceneRuntime, ServiceCapability.CommonOperations, ServiceCapability.ReceiptResolution] : [],
            ready != 0 ? options!.ResourceIndexSha256 : null, 0, new(bytes, 128L * 1024 * 1024, pending, 512,
                Math.Max(gameRpc?.OldestAgeMilliseconds ?? 0, gatewayRpc?.OldestAgeMilliseconds ?? 0), unknown),
            game?.TargetIdentity is { } target ? [new(target, game.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded)] : []);
    }
    public void CloseAdmission()
    {
        Interlocked.Exchange(ref closed, 1); gameRpc?.CloseAdmission(); gatewayRpc?.CloseAdmission(); handler?.CloseAdmission(); runtime?.CloseAdmission();
    }
    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
    {
        CloseAdmission(); cancellationToken.ThrowIfCancellationRequested();
        lock (gate) return drain ??= DrainCoreAsync();
    }
    private async Task<ServiceDrainResult> DrainCoreAsync()
    {
        await Task.Yield();
        if (gameRpc is not null) await gameRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        if (gatewayRpc is not null) await gatewayRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        if (handler is not null) await handler.DrainAsync().ConfigureAwait(false);
        if (gameRpc is not null) await gameRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        if (gatewayRpc is not null) await gatewayRpc.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        var unknown = Math.Max((handler?.Unresolved ?? 0) + (runtime?.UnresolvedCostCount ?? 0),
            (runtime?.ActiveActorCount ?? 0) + (runtime?.PendingActorCount ?? 0));
        return new(unknown == 0,
            unknown, "Original Map actors and Game common results must retire before this service can stop.");
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (drain?.IsCompletedSuccessfully != true || !drain.Result.Completed)
                throw new InvalidDataException("Map normal stop requires its original exact actor retirement drain.");
            return stop ??= StopCoreAsync();
        }
    }
    private async Task StopCoreAsync()
    {
        await Task.Yield();
        var retirement = new ServiceApplicationRetirement();
        await retirement.CleanupAsync("cancel producer lifetime", () => { lifetime.Cancel(); return Task.CompletedTask; });
        if (startupPeer is not null)
            await retirement.CleanupAsync("observe original startup peer", () => ServiceApplicationRetirement.ObserveProducerAsync(
                startupPeer, lifetime.Token, error =>
                {
                    startupFailure = error;
                    Console.Error.WriteLine("Map retires its settled startup peer failure after the original drain: " + startupFailure);
                }));
        if (runtime is not null) await retirement.CleanupAsync("scene runtime", () => runtime.DisposeAsync().AsTask());
        if (gameRpc is not null) await retirement.CleanupAsync("Game RPC listener", () => gameRpc.StopAsync(CancellationToken.None));
        if (gatewayRpc is not null) await retirement.CleanupAsync("Gateway RPC listener", () => gatewayRpc.StopAsync(CancellationToken.None));
        if (operatingConfiguration is not null) await retirement.CleanupAsync("operating configuration", () => operatingConfiguration.DisposeAsync().AsTask());
        if (game is not null) await retirement.CleanupAsync("Game client", () => game.DisposeAsync().AsTask());
        if (activities is not null) await retirement.CleanupAsync("scene activities", () => activities.DisposeAsync().AsTask());
        await retirement.CleanupAsync("authentication material", () =>
        {
            if (gameKey is not null) CryptographicOperations.ZeroMemory(gameKey);
            if (gatewayKey is not null) CryptographicOperations.ZeroMemory(gatewayKey);
            return Task.CompletedTask;
        });
        Volatile.Write(ref ready, 0);
        retirement.RequireComplete();
    }
    private sealed class RemoteGameAssets(ServiceRpcClient game) : IMapGameAssets
    {
        public async Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken)
        {
            while (true)
            {
                try
                {
                    return await game.InvokeAsync<MapAssetCostRequest, MapAssetCostResult>(ServiceRpcOperation.GameAssetCost,
                        request.OperationId, request, cancellationToken).ConfigureAwait(false);
                }
                catch (ServiceRpcException error) when (error.MayHaveExecuted && error.InnerException is OperationCanceledException
                    && !cancellationToken.IsCancellationRequested && game.IsConnected)
                { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
            }
        }
    }
}
