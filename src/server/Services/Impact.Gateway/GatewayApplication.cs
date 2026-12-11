using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;
using Microsoft.AspNetCore.Builder;

namespace Impact.Gateway;

public sealed class GatewayApplicationFactory : IServiceApplicationFactory
{
    public IServiceApplication Create(ServiceHostContext context) => new GatewayApplication(context);
}

public sealed partial class GatewayApplication : IServiceApplication, IServiceRpcHandler
{
    private readonly ServiceHostContext host;
    private readonly GatewayApplicationConfiguration options;
    private readonly CancellationTokenSource admissionStopped = new();
    private readonly CancellationTokenSource runtimeStopped = new();
    private readonly SemaphoreSlim loginCohortGate = new(1);
    private readonly List<ServiceRpcClient> loginCohorts = [];
    private readonly ConcurrentDictionary<long, GatewayClientSession> routes = new();
    private readonly ConcurrentDictionary<long, Task> connections = new();
    private readonly List<TcpListener> listeners = [];
    private readonly List<Task> accepts = [];
    private readonly object gate = new();
    private ServiceRpcClient? login;
    private ServiceRpcClient? backend;
    private ServiceRpcClient? map;
    private WebApplication? http;
    private long nextConnection;
    private int httpPending;
    private volatile bool dependenciesReady;
    private volatile bool started;
    private volatile bool admissionClosed;
    private Task<ServiceDrainResult>? drain;
    private Task? stop;
    private Task? linkWatch;
    private Task? dependencyProbe;
    public GatewayApplication(ServiceHostContext context)
    {
        if (context.Identity.Kind != ServiceKind.Gateway) throw new InvalidDataException("Gateway factory requires its real Gateway host identity.");
        host = context; options = GatewayApplicationConfiguration.Load(context);
    }
    public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
    {
        if (context.Identity != host.Identity) throw new InvalidDataException("Gateway application cannot change host identity.");
        cancellationToken.ThrowIfCancellationRequested();
        login = options.CreateClient(host, options.Login, ServiceKind.Login);
        loginCohorts.Add(login);
        backend = options.CreateClient(host, options.CompatibilityBackend, ServiceKind.Game, this);
        map = options.CreateClient(host, options.Map, ServiceKind.Map, this);
        await Task.WhenAll(login.ConnectAsync(cancellationToken), backend.ConnectAsync(cancellationToken), map.ConnectAsync(cancellationToken)).ConfigureAwait(false);
        var loginHealth = await login.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth,
            Guid.NewGuid(), new(), cancellationToken).ConfigureAwait(false);
        var backendHealth = await backend.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth,
            Guid.NewGuid(), new(), cancellationToken).ConfigureAwait(false);
        var mapHealth = await map.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth,
            Guid.NewGuid(), new(), cancellationToken).ConfigureAwait(false);
        if (!loginHealth.AdmitsNewWork || loginHealth.Identity != login.TargetIdentity || !backendHealth.AdmitsNewWork || backendHealth.Identity != backend.TargetIdentity
            || !mapHealth.AdmitsNewWork || mapHealth.Identity != map.TargetIdentity)
            throw new InvalidDataException("Gateway cannot expose client ports before real Login, Game and Map admission is ready.");
        dependenciesReady = true; cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (admissionClosed) throw new OperationCanceledException("Gateway admission closed during startup.");
            StartListener(options.LoginPort, ClientEndpoint.Login);
            StartListener(options.WorldPort, ClientEndpoint.World);
            StartListener(options.ZonePort, ClientEndpoint.Zone);
        }
        http = CreateAuthenticationHost(); await http.StartAsync(cancellationToken).ConfigureAwait(false); started = true;
        linkWatch = WatchLinksAsync(); dependencyProbe = ProbeDependenciesAsync();
    }
    private bool AdmitsNewWork => started && !admissionClosed && dependenciesReady && login?.IsConnected == true && backend?.IsConnected == true && map?.IsConnected == true;
    public ServiceApplicationHealth ObserveHealth()
    {
        var unresolved = routes.Values.Sum(route => route.Unresolved);
        var state = admissionClosed ? ServiceHealthState.Draining : unresolved > 0 || !AdmitsNewWork
            ? ServiceHealthState.Degraded : ServiceHealthState.Ready;
        var dependencies = new List<ServiceDependencyHealth>();
        if (login?.TargetIdentity is { } loginIdentity) dependencies.Add(new(loginIdentity, login.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded));
        if (backend?.TargetIdentity is { } backendIdentity) dependencies.Add(new(backendIdentity, backend.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded));
        if (map?.TargetIdentity is { } mapIdentity) dependencies.Add(new(mapIdentity, map.IsConnected ? ServiceHealthState.Ready : ServiceHealthState.Degraded));
        return new(state, state switch
        {
            ServiceHealthState.Ready => "Gateway owns native HTTP/TCP and crypto; Login authentication, Game World and finalized Map Zone routes are connected.",
            ServiceHealthState.Draining => "Client admission is closed; original backend finalization and output routes remain available.",
            _ => unresolved > 0 ? "Original unresolved routes remain isolated; unrelated new routes may enter while real dependencies admit work."
                : "Gateway dependencies or external startup are unavailable; no fallback gameplay authority is enabled."
        }, AdmitsNewWork, started ? [ServiceCapability.ConnectionRouting, ServiceCapability.ReliablePublication] : [], null, 0,
            new(routes.Values.Sum(route => (route.Connection.InputSnapshot?.RetainedBytes ?? 0) + (route.Connection.OutputSnapshot?.RetainedBytes ?? 0)),
                options.MaximumConnections * 2L * options.MaximumOutputBytesPerConnection,
                connections.Count + Volatile.Read(ref httpPending), options.MaximumConnections + options.MaximumHttpAuthenticationRequests, 0, unresolved), dependencies);
    }
    private void StartListener(int port, ClientEndpoint endpoint)
    {
        var listener = new TcpListener(IPAddress.Parse(options.ListenAddress), port); listener.Start(); listeners.Add(listener);
        accepts.Add(AcceptAsync(listener, endpoint));
    }
    private async Task AcceptAsync(TcpListener listener, ClientEndpoint endpoint)
    {
        try
        {
            while (!admissionStopped.IsCancellationRequested)
            {
                var socket = await listener.AcceptTcpClientAsync(admissionStopped.Token).ConfigureAwait(false);
                if (!AdmitsNewWork || connections.Count >= options.MaximumConnections) { socket.Dispose(); continue; }
                socket.NoDelay = true; var id = Interlocked.Increment(ref nextConnection);
                var task = RunClientAsync(id, socket, endpoint); connections[id] = task;
                _ = task.ContinueWith(completed => { _ = completed.Exception; connections.TryRemove(id, out _); },
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (admissionStopped.IsCancellationRequested) { }
        catch (SocketException) when (admissionStopped.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (admissionStopped.IsCancellationRequested) { }
    }
    private async Task RunClientAsync(long id, TcpClient socket, ClientEndpoint endpoint)
    {
        GatewayClientSession? route = null;
        using (socket)
        await using (var connection = new GameConnection(socket.GetStream()))
        {
            try
            {
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(admissionStopped.Token); handshake.CancelAfter(20000);
                await connection.HandshakeAsync(handshake.Token).ConfigureAwait(false); connection.EnableReceiveQueue();
                var identity = new GatewayConnectionIdentity(host.Identity, id, connection.Generation, endpoint);
                route = new(identity, connection, options); if (!routes.TryAdd(id, route)) throw new InvalidDataException("Duplicate Gateway connection identity.");
                if (endpoint == ClientEndpoint.Login)
                {
                    route.LoginClient = await GetCurrentLoginAsync().ConfigureAwait(false);
                    await RunNativeLoginAsync(route).ConfigureAwait(false);
                }
                else if (endpoint == ClientEndpoint.Zone)
                {
                    await RunMapZoneAsync(route).ConfigureAwait(false);
                }
                else
                {
                    route.BackendOpened = true;
                    route.BackendLinkGeneration = backend!.ConnectionGeneration;
                    var opened = await InvokeBackendAsync<CompatibilityOpenRequest, CompatibilityAccepted>(route, ServiceRpcOperation.CompatibilityOpen,
                        Guid.NewGuid(), new(identity)).ConfigureAwait(false);
                    if (opened.Connection == identity && !opened.Admitted)
                    { route.BackendOpened = false; throw new IOException("The Game connection budget rejected this route before creating its session."); }
                    if (opened.Connection != identity || opened.AcceptedReceiveSequence != 0) throw new InvalidDataException("Compatibility backend changed its opened route.");
                    while (!route.InputStopped.IsCancellationRequested)
                    {
                        using var read = CancellationTokenSource.CreateLinkedTokenSource(route.InputStopped); read.CancelAfter(TimeSpan.FromMinutes(endpoint == ClientEndpoint.Zone ? 15 : 3));
                        var payload = await connection.ReceiveAsync(read.Token).ConfigureAwait(false); if (payload is null) break;
                        var sequence = checked(++route.ReceivedSequence);
                        var inputRequestId = Guid.NewGuid(); route.OutstandingInputRequestId = inputRequestId; route.OutstandingInputSequence = sequence;
                        var accepted = await InvokeBackendAsync<CompatibilityInputRequest, CompatibilityAccepted>(route, ServiceRpcOperation.CompatibilityInput,
                            inputRequestId, new(identity, sequence, payload)).ConfigureAwait(false);
                        if (!accepted.Admitted || accepted.Connection != identity || accepted.AcceptedReceiveSequence != sequence)
                            throw new InvalidDataException("Compatibility backend changed the original receive prefix.");
                        route.AcceptedReceiveSequence = sequence; route.OutstandingInputRequestId = null;
                    }
                }
            }
            catch (Exception error) { Console.Error.WriteLine($"Gateway connection {id} stopped ({error.GetType().Name}: {error.Message}); no submitted asset operation is rerun under a new identity."); }
            finally
            {
                if (route is not null)
                {
                    await route.StopInputAsync().ConfigureAwait(false);
                    if (endpoint == ClientEndpoint.Zone)
                    {
                        await CloseMapZoneAsync(route).ConfigureAwait(false);
                    }
                    else if (route.BackendOpened)
                    {
                        if (route.OutstandingInputRequestId.HasValue) await ResolveOutstandingInputAsync(route).ConfigureAwait(false);
                        var finalized = await InvokeBackendAsync<CompatibilityCloseRequest, CompatibilityClosed>(route, ServiceRpcOperation.CompatibilityClose,
                            route.CloseRequestId, new(route.Identity, route.AcceptedReceiveSequence, connection.IsClosed)).ConfigureAwait(false);
                        if (finalized.Connection != route.Identity || !finalized.Finalized || finalized.UnresolvedOperations != 0)
                        { route.Unresolved = Math.Max(1, finalized.UnresolvedOperations); throw new InvalidDataException("Compatibility finalization has no exact safe completion."); }
                    }
                    else
                    {
                        // Login tickets are volatile, and this native route is
                        // permanently retired after its original link is lost.
                        if (route.LoginClient?.IsConnected == true)
                            await route.LoginClient.InvokeAsync<LoginConnectionClosedRequest, LoginNativeAuthenticationResult>(ServiceRpcOperation.LoginConnectionClosed,
                                route.CloseRequestId, new(route.Identity)).ConfigureAwait(false);
                    }
                    route.Finalized = true; route.Unresolved = 0;
                    await route.DisposeAsync().ConfigureAwait(false); routes.TryRemove(id, out _);
                }
            }
        }
    }
    private async Task<TResponse> InvokeBackendAsync<TRequest, TResponse>(GatewayClientSession route, ServiceRpcOperation operation, Guid requestId, TRequest arguments)
    {
        while (true)
        {
            try
            {
                if (operation is ServiceRpcOperation.CompatibilityOpen or ServiceRpcOperation.CompatibilityInput
                    && (route.BackendLinkLost || !backend!.IsConnected || backend.ConnectionGeneration != route.BackendLinkGeneration))
                    throw new IOException("The original compatibility link retired; old client inputs cannot move to a new peer.");
                var result = await backend!.InvokeAsync<TRequest, TResponse>(operation, requestId, arguments).ConfigureAwait(false);
                route.Unresolved = 0; return result;
            }
            catch (Exception error) when (error is ServiceRpcException { MayHaveExecuted: true } or SocketException)
            {
                route.Unresolved = 1;
                if (operation is ServiceRpcOperation.CompatibilityOpen or ServiceRpcOperation.CompatibilityInput
                    && (!backend!.IsConnected || error is not ServiceRpcException { InnerException: OperationCanceledException }))
                {
                    if (!backend!.IsConnected) RetireBackendLink(route);
                    throw new IOException("The original compatibility input is unresolved and must be observed before finalization.", error);
                }
                // The same source and actual backend runtime are retained by the
                // client; a new runtime is rejected instead of becoming fallback.
                // Close observes the once-owned session by its exact route and
                // accepted prefix. A consumed/stale transport failure must not
                // permanently replace a later application retirement receipt.
                if (operation == ServiceRpcOperation.CompatibilityClose) requestId = Guid.NewGuid();
                await Task.Delay(500).ConfigureAwait(false);
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted && operation == ServiceRpcOperation.CompatibilityInput)
            {
                // Before-execution rejection cannot advance the actual backend
                // FIFO prefix. The produced receive sequence remains diagnostic.
                route.OutstandingInputRequestId = null; throw;
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted && operation == ServiceRpcOperation.CompatibilityOpen)
            {
                // A known unadmitted Open never created a gameplay owner; there
                // is no backend session to Close or retain as business Unknown.
                route.BackendOpened = false; route.Unresolved = 0; throw;
            }
        }
    }
    private async Task ResolveOutstandingInputAsync(GatewayClientSession route)
    {
        var original = route.OutstandingInputRequestId!.Value;
        while (true)
        {
            route.Unresolved = 1;
            try
            {
                var resolved = await backend!.InvokeAsync<CompatibilityResolveInputRequest, CompatibilityInputResolution>(
                    ServiceRpcOperation.CompatibilityResolveInput, Guid.NewGuid(), new(route.Identity, route.OutstandingInputSequence, original)).ConfigureAwait(false);
                if (resolved.Connection != route.Identity || resolved.ReceiveSequence != route.OutstandingInputSequence
                    || resolved.Accepted && resolved.RejectedBeforeExecution || resolved.AcceptedReceiveSequence < route.AcceptedReceiveSequence)
                    throw new InvalidDataException("Original input resolution changed its route, sequence or actual FIFO prefix.");
                if (resolved.Accepted && resolved.AcceptedReceiveSequence >= route.OutstandingInputSequence)
                { route.AcceptedReceiveSequence = resolved.AcceptedReceiveSequence; route.OutstandingInputRequestId = null; route.Unresolved = 0; return; }
                if (resolved.RejectedBeforeExecution)
                { route.AcceptedReceiveSequence = resolved.AcceptedReceiveSequence; route.OutstandingInputRequestId = null; route.Unresolved = 0; return; }
            }
            catch (Exception error) when (error is ServiceRpcException or SocketException) { }
            await Task.Delay(500).ConfigureAwait(false);
        }
    }
    private async Task RunNativeLoginAsync(GatewayClientSession route)
    {
        await route.Connection.SendAsync(LoginPackets.Ready(), route.InputStopped).ConfigureAwait(false);
        bool authenticated = false;
        while (!route.InputStopped.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(route.InputStopped); timeout.CancelAfter(TimeSpan.FromMinutes(3));
            var payload = await route.Connection.ReceiveAsync(timeout.Token).ConfigureAwait(false); if (payload is null) break;
            var reader = new PacketReader(payload); var message = reader.U16(); route.ReceivedSequence++;
            if (message == 8 && !authenticated)
            {
                var fields = new string[6]; for (var i = 0; i < fields.Length; i++) fields[i] = reader.String(); reader.End();
                var result = await route.LoginClient!.InvokeAsync<LoginConsumeLauncherRequest, LoginNativeAuthenticationResult>(ServiceRpcOperation.LoginConsumeLauncher,
                    Guid.NewGuid(), new(route.Identity, fields[0], fields[1])).ConfigureAwait(false);
                if (!result.Accepted || result.AccountId is not > 0) throw new InvalidDataException("Native launcher authorization was refused.");
                authenticated = true; await route.Connection.SendAsync(LoginPackets.WorldList(checked((ushort)options.WorldPort), options.ResolvedPublicAddress), route.InputStopped).ConfigureAwait(false);
            }
            else if (message == 2 && authenticated)
            {
                var world = reader.U16(); reader.String(); reader.String(); reader.End();
                var result = await route.LoginClient!.InvokeAsync<LoginIssueWorldRequest, LoginWorldTicketResult>(ServiceRpcOperation.LoginIssueWorld,
                    Guid.NewGuid(), new(route.Identity, world)).ConfigureAwait(false);
                if (!result.Accepted || result.Token is not { Length: 22 }) throw new InvalidDataException("Login refused the original native World ticket.");
                await route.Connection.SendAsync(LoginPackets.WorldTicket(result.Token), route.InputStopped).ConfigureAwait(false);
                await route.Connection.FlushAsync(route.InputStopped).ConfigureAwait(false);
            }
            else throw new InvalidDataException("Unsupported or repeated native login operation.");
        }
    }
    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation, Guid requestId,
        JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (operation is ServiceRpcOperation.MapRouteOutput or ServiceRpcOperation.MapRouteFlush or ServiceRpcOperation.MapRouteAbort)
            return await HandleMapOutputAsync(context, operation, arguments, acceptedLifetime).ConfigureAwait(false);
        if (backend?.TargetIdentity != context.Source || context.Target != host.Identity)
            throw new InvalidDataException("Only this Gateway's exact authenticated compatibility backend may publish client frames.");
        GatewayClientSession Resolve(GatewayConnectionIdentity identity)
        {
            identity.Validate();
            if (identity.Gateway != host.Identity || !routes.TryGetValue(identity.ConnectionId, out var route) || route.Identity != identity)
                throw new InvalidDataException("Gateway frame targeted a stale client connection generation or endpoint.");
            if (identity.Endpoint != ClientEndpoint.World)
                throw new InvalidDataException("Game may publish only its World route; finalized Zone publication belongs to Map.");
            return route;
        }
        switch (operation)
        {
            case ServiceRpcOperation.GatewayOutput:
                var output = ArchiveJson.DeserializeValue<GatewayOutputRequest>(arguments);
                return ArchiveJson.ToElement(await Resolve(output.Connection).OutputAsync(output).ConfigureAwait(false));
            case ServiceRpcOperation.GatewayFlush:
                var flush = ArchiveJson.DeserializeValue<GatewayFlushRequest>(arguments);
                return ArchiveJson.ToElement(await Resolve(flush.Connection).FlushAsync(flush, acceptedLifetime).ConfigureAwait(false));
            case ServiceRpcOperation.GatewayAbort:
                var abort = ArchiveJson.DeserializeValue<GatewayAbortRequest>(arguments);
                abort.Connection.Validate();
                if (abort.Connection.Endpoint == ClientEndpoint.Zone)
                {
                    // Game may retire its exact admitted Zone for confirmed
                    // selection takeover. Output/flush remain World-only. Socket
                    // closure still executes CloseMapZoneAsync with the actual
                    // accepted FIFO prefix and normal Map/Archive retirement.
                    if (abort.Connection.Gateway != host.Identity
                        || !routes.TryGetValue(abort.Connection.ConnectionId, out var original)
                        || original.Identity != abort.Connection || original.MapAdmission?.Binding.Connection != abort.Connection)
                        throw new InvalidDataException("Takeover targeted an unadmitted or stale original Zone route.");
                    original.Connection.Abort(new IOException("Confirmed selection retired this exact admitted Zone."));
                }
                else Resolve(abort.Connection).Connection.Abort(new IOException("Authenticated backend retired this exact client route."));
                return ArchiveJson.ToElement(true);
            default: throw new InvalidDataException("Gateway rejects business operations outside its closed transport output contract.");
        }
    }
    public void CloseAdmission()
    {
        TcpListener[] active; lock (gate) { admissionClosed = true; active = listeners.ToArray(); }
        admissionStopped.Cancel(); foreach (var listener in active) listener.Stop();
    }
    private void RetireBackendLink(GatewayClientSession route)
    {
        route.BackendLinkLost = true; route.Unresolved = 1;
        route.Connection.Abort(new IOException("The exact compatibility service link retired; reconnect under a new client generation."));
    }
    private async Task<ServiceRpcClient> GetCurrentLoginAsync()
    {
        await loginCohortGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (login?.IsConnected == true) return login;
            if (loginCohorts.Count >= 32) throw new IOException("Gateway retained Login generation budget is full; original flows must retire.");
            var fresh = options.CreateClient(host, options.Login, ServiceKind.Login);
            try { await fresh.ConnectAsync().ConfigureAwait(false); }
            catch { await fresh.DisposeAsync().ConfigureAwait(false); throw; }
            lock (gate) { loginCohorts.Add(fresh); login = fresh; }
            return fresh;
        }
        finally { loginCohortGate.Release(); }
    }
    private async Task WatchLinksAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(runtimeStopped.Token).ConfigureAwait(false))
            {
                foreach (var route in routes.Values)
                {
                    if ((route.BackendOpened || route.ZoneEntryRequestId.HasValue) && (!backend!.IsConnected || route.BackendLinkGeneration != backend.ConnectionGeneration))
                        RetireBackendLink(route);
                    else if (route.MapAdmission is not null && (!map!.IsConnected || route.MapLinkGeneration != map.ConnectionGeneration))
                        RetireMapLink(route);
                    else if (route.Identity.Endpoint == ClientEndpoint.Login && route.LoginClient?.IsConnected == false)
                        route.Connection.Abort(new IOException("The original Login link retired; start a fresh authentication flow."));
                }
            }
        }
        catch (OperationCanceledException) when (runtimeStopped.IsCancellationRequested) { }
    }
    private async Task ProbeDependenciesAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(runtimeStopped.Token).ConfigureAwait(false))
            {
                if (admissionClosed) continue;
                try
                {
                    var currentLogin = await GetCurrentLoginAsync().ConfigureAwait(false);
                    var loginHealth = await currentLogin.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new(), runtimeStopped.Token).ConfigureAwait(false);
                    var backendHealth = await backend!.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new(), runtimeStopped.Token).ConfigureAwait(false);
                    var mapHealth = await map!.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new(), runtimeStopped.Token).ConfigureAwait(false);
                    dependenciesReady = loginHealth.Identity == currentLogin.TargetIdentity && loginHealth.AdmitsNewWork
                        && backendHealth.Identity == backend.TargetIdentity && backendHealth.AdmitsNewWork
                        && mapHealth.Identity == map.TargetIdentity && mapHealth.AdmitsNewWork;
                }
                catch { dependenciesReady = false; }
            }
        }
        catch (OperationCanceledException) when (runtimeStopped.IsCancellationRequested) { }
    }
    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
    {
        lock (gate) return drain ??= DrainCoreAsync();
    }
    private async Task<ServiceDrainResult> DrainCoreAsync()
    {
        await Task.Yield(); CloseAdmission();
        await Task.WhenAll(accepts).ConfigureAwait(false);
        foreach (var route in routes.Values) await route.StopInputAsync().ConfigureAwait(false);
        await Task.WhenAll(connections.Values).ConfigureAwait(false);
        while (Volatile.Read(ref httpPending) != 0) await Task.Delay(10).ConfigureAwait(false);
        var unresolved = routes.Values.Sum(route => Math.Max(route.Unresolved, route.Finalized ? 0 : 1));
        return new(unresolved == 0, unresolved, unresolved == 0
            ? "All Gateway input routes retired after exact backend finalization and actual reliable output cleanup."
            : "Original backend finalization is unresolved; routes and service identity remain owned.");
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        Task actual; lock (gate) actual = stop ??= StopCoreAsync(); return actual.WaitAsync(cancellationToken);
    }
    private async Task StopCoreAsync()
    {
        await Task.Yield(); var result = await DrainAsync(new(long.MaxValue), CancellationToken.None).ConfigureAwait(false);
        if (!result.Completed) throw new InvalidDataException("Gateway cannot stop over unresolved backend finalization.");
        runtimeStopped.Cancel(); if (linkWatch is not null) await linkWatch.ConfigureAwait(false);
        if (dependencyProbe is not null) await dependencyProbe.ConfigureAwait(false);
        if (http is not null) { await http.StopAsync().ConfigureAwait(false); await http.DisposeAsync().ConfigureAwait(false); }
        if (backend is not null) await backend.DisposeAsync().ConfigureAwait(false);
        if (map is not null) await map.DisposeAsync().ConfigureAwait(false);
        foreach (var cohort in loginCohorts)
        {
            try { await cohort.DisposeAsync().ConfigureAwait(false); }
            catch (ServiceRpcException) when (cohort.ResourcesRetired) { /* An old, already-lost Login cohort has actually retired. */ }
        }
        started = false;
    }
}
