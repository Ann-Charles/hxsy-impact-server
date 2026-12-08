using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Login;

public sealed class LoginServiceApplicationFactory : IServiceApplicationFactory
{
    public IServiceApplication Create(ServiceHostContext context) => new LoginServiceApplication();
}

// Login owns authentication/tickets; Gateway owns public HTTP/native sockets.
// This composition cannot load a local business database or the old full server.
public sealed class LoginServiceApplication : IServiceApplication, IServiceRpcHandler
{
    private readonly object phaseGate = new();
    private ServiceHostContext? context;
    private LoginApplicationConfiguration? options;
    private ServiceRpcServer? server;
    private ServiceRpcServer? gameServer;
    private ServiceRpcClient? archive;
    private LoginAccountJournal? journal;
    private ArchiveLoginAccountStorage? storage;
    private LoginAuthenticationService? authentication;
    private LoginTicketAuthority? tickets;
    private Task<ServiceDrainResult>? draining;
    private Task? stopping;
    private int admissionClosed;
    private int started;
    private string? failure;

    public async Task StartAsync(ServiceHostContext hostContext, CancellationToken cancellationToken)
    {
        hostContext.Identity.RequireKind(ServiceKind.Login); context = hostContext;
        options = LoginApplicationConfiguration.Load(hostContext);
        tickets = new(maximumTickets: options.MaximumTickets);
        journal = new(options.JournalDirectory, hostContext.Identity.DeploymentId, options.ArchiveDeploymentId, options.MaximumRecoveryRoots);
        byte[]? businessKey = null, gameKey = null, archiveKey = null, operatorKey = null;
        try
        {
            businessKey = LoginApplicationConfiguration.LoadKey(options.AuthenticationKeyFile);
            gameKey = LoginApplicationConfiguration.LoadKey(options.GameAuthenticationKeyFile);
            archiveKey = LoginApplicationConfiguration.LoadKey(options.ArchiveAuthenticationKeyFile);
            operatorKey = LoginApplicationConfiguration.LoadKey(hostContext.Options.ManagementAuthenticationKeyFile);
            var materials = new[] { businessKey, gameKey, archiveKey, operatorKey };
            if (materials.SelectMany((left, index) => materials.Skip(index + 1).Select(right => CryptographicOperations.FixedTimeEquals(left, right))).Any(equal => equal))
                throw new InvalidDataException("Login pairwise Gateway, Game, Archive and operator authentication require different actual key material.");
            archive = new(new ServiceRpcClientOptions
            {
                Identity = hostContext.Identity, BuildHash = hostContext.BuildHash,
                Host = options.ArchiveHost, Port = options.ArchivePort,
                ExpectedKind = ServiceKind.Archive, ExpectedDeploymentId = options.ArchiveDeploymentId,
                AllowArchiveRuntimeRecovery = true, Key = archiveKey,
                MaximumPendingRequests = options.MaximumPendingRequests, MaximumRetainedBytes = options.MaximumRetainedBytes,
                MaximumFrameBytes = options.MaximumFrameBytes, ConnectTimeoutMilliseconds = options.ConnectTimeoutMilliseconds,
                RequestTimeoutMilliseconds = options.RequestTimeoutMilliseconds, WriteTimeoutMilliseconds = options.WriteTimeoutMilliseconds
            });
            // Partial startup must retain a usable metadata-only recovery
            // adapter even if Archive was unavailable at the first handshake.
            storage = new(archive, hostContext, journal, options.ArchiveDeploymentId);
            authentication = new(storage, tickets);
            await archive.ConnectAsync(cancellationToken).ConfigureAwait(false);
            var dependency = await archive.InvokeAsync<ServiceBusinessHealthRequest, ServiceBusinessHealthResult>(
                ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new(), cancellationToken).ConfigureAwait(false);
            if (dependency.Identity != archive.TargetIdentity || !dependency.AdmitsNewWork)
                throw new InvalidDataException("Login requires the actual authorized Archive account executor before opening authentication.");
            server = new(new ServiceRpcServerOptions
            {
                Identity = hostContext.Identity, BuildHash = hostContext.BuildHash,
                Address = IPAddress.Parse(options.BindAddress), Port = options.BusinessPort, Key = businessKey,
                AllowedPeers = options.AllowedGatewayDeployments.Select(deployment => new ServicePeerAuthorization(ServiceKind.Gateway, deployment)).ToArray(),
                MaximumConnections = options.MaximumConnections, MaximumPendingRequests = options.MaximumPendingRequests,
                MaximumRetainedBytes = options.MaximumRetainedBytes, MaximumFrameBytes = options.MaximumFrameBytes,
                WriteTimeoutMilliseconds = options.WriteTimeoutMilliseconds
            }, this);
            gameServer = new(new ServiceRpcServerOptions
            {
                Identity = hostContext.Identity, BuildHash = hostContext.BuildHash,
                Address = IPAddress.Parse(options.BindAddress), Port = options.GameBusinessPort, Key = gameKey,
                AllowedPeers = options.AllowedGameDeployments.Select(deployment => new ServicePeerAuthorization(ServiceKind.Game, deployment)).ToArray(),
                MaximumConnections = options.MaximumConnections, MaximumPendingRequests = options.MaximumPendingRequests,
                MaximumRetainedBytes = options.MaximumRetainedBytes, MaximumFrameBytes = options.MaximumFrameBytes,
                WriteTimeoutMilliseconds = options.WriteTimeoutMilliseconds
            }, this);
            if (Volatile.Read(ref admissionClosed) != 0) server.CloseAdmission();
            if (Volatile.Read(ref admissionClosed) != 0) gameServer.CloseAdmission();
            await Task.WhenAll(server.StartAsync(cancellationToken), gameServer.StartAsync(cancellationToken)).ConfigureAwait(false);
            Volatile.Write(ref started, 1);
            if (Volatile.Read(ref admissionClosed) != 0) server.CloseAdmission();
            if (Volatile.Read(ref admissionClosed) != 0) gameServer.CloseAdmission();
        }
        catch (Exception error)
        { Volatile.Write(ref failure, "Login startup requires recovery (" + error.GetType().Name + ")."); CloseAdmission(); throw; }
        finally
        {
            if (businessKey is not null) CryptographicOperations.ZeroMemory(businessKey);
            if (gameKey is not null) CryptographicOperations.ZeroMemory(gameKey);
            if (archiveKey is not null) CryptographicOperations.ZeroMemory(archiveKey);
            if (operatorKey is not null) CryptographicOperations.ZeroMemory(operatorKey);
        }
    }

    public ServiceApplicationHealth ObserveHealth()
    {
        var pending = (server?.RetainedRequests ?? 0) + (gameServer?.RetainedRequests ?? 0); var unresolved = journal?.PendingRoots ?? 0;
        var ready = Volatile.Read(ref started) != 0 && server?.AdmitsNewWork == true
            && gameServer?.IsListening == true
            && archive?.IsConnected == true && Volatile.Read(ref admissionClosed) == 0
            && unresolved < (options?.MaximumRecoveryRoots ?? 1);
        var currentFailure = Volatile.Read(ref failure);
        var state = currentFailure is not null ? ServiceHealthState.RecoveryRequired
            : Volatile.Read(ref admissionClosed) != 0 ? ServiceHealthState.Draining
            : !ready ? ServiceHealthState.Degraded : unresolved != 0 ? ServiceHealthState.Degraded : ServiceHealthState.Ready;
        var dependencies = archive?.TargetIdentity is { } identity
            ? new[] { new ServiceDependencyHealth(identity, archive.IsConnected ? ServiceHealthState.Alive : ServiceHealthState.Degraded) }
            : Array.Empty<ServiceDependencyHealth>();
        return new(state, currentFailure ?? (ready ? "Login authentication and one-use ticket authority are active; account commits are owned by Archive."
            : "Login has no ready authenticated Archive dependency or is closing admission."),
            ready && currentFailure is null, Volatile.Read(ref started) == 0 ? Array.Empty<ServiceCapability>() : new[] { ServiceCapability.Authentication },
            null, 0, new((server?.RetainedBytes ?? 0) + (gameServer?.RetainedBytes ?? 0), (options?.MaximumRetainedBytes ?? 1) * 2,
                pending, (options?.MaximumPendingRequests ?? 1) * 2,
                Math.Max(Math.Max(server?.OldestAgeMilliseconds ?? 0, gameServer?.OldestAgeMilliseconds ?? 0), journal?.OldestAgeMilliseconds ?? 0), unresolved), dependencies);
    }

    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext requestContext, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (context is null || requestContext.Target != context.Identity || options is null || tickets is null)
            throw new InvalidDataException("Login requests require their actual current process authority.");
        var completion = operation is ServiceRpcOperation.LoginConsumeWorld or ServiceRpcOperation.LoginConnectionClosed or ServiceRpcOperation.BusinessHealth;
        if (Volatile.Read(ref admissionClosed) != 0 && !completion)
            throw new InvalidOperationException("Login new authentication admission is closed.");
        if (arguments.GetRawText().Length > 4096) throw new InvalidDataException("Login accepts only bounded credential/ticket values.");
        if (operation is not (ServiceRpcOperation.LoginConsumeWorld or ServiceRpcOperation.BusinessHealth) && requestContext.Source.Kind != ServiceKind.Gateway)
            throw new InvalidDataException("Only the authorized Gateway may enter launcher/native Login operations.");
        object result;
        switch (operation)
        {
            case ServiceRpcOperation.LoginRegister:
                result = await authentication!.RegisterAsync(requestId, ArchiveJson.DeserializeValue<LoginCredentialsRequest>(arguments), acceptedLifetime).ConfigureAwait(false); break;
            case ServiceRpcOperation.LoginAuthenticate:
                result = await authentication!.AuthenticateAndIssueAsync(requestId, ArchiveJson.DeserializeValue<LoginCredentialsRequest>(arguments), acceptedLifetime).ConfigureAwait(false); break;
            case ServiceRpcOperation.LoginConsumeLauncher:
            {
                var request = ArchiveJson.DeserializeValue<LoginConsumeLauncherRequest>(arguments);
                RequireGatewayOrigin(requestContext.Source, request.Connection);
                var nativeResult = tickets.ConsumeForNative(request);
                if (!nativeResult.Accepted && request.LauncherToken.Length != 64)
                    nativeResult = await authentication!.AuthenticateNativePasswordAsync(requestId, request, acceptedLifetime).ConfigureAwait(false);
                result = nativeResult;
                break;
            }
            case ServiceRpcOperation.LoginIssueWorld:
            {
                var request = ArchiveJson.DeserializeValue<LoginIssueWorldRequest>(arguments);
                RequireGatewayOrigin(requestContext.Source, request.Connection);
                result = tickets.IssueWorld(request, IPAddress.Parse(options.WorldAddress), options.WorldPort); break;
            }
            case ServiceRpcOperation.LoginConsumeWorld:
            {
                var request = ArchiveJson.DeserializeValue<LoginConsumeWorldRequest>(arguments); request.Connection.Validate();
                if (requestContext.Source.Kind == ServiceKind.Gateway) RequireGatewayOrigin(requestContext.Source, request.Connection);
                else if (requestContext.Source.Kind != ServiceKind.Game || !options.AllowedGameDeployments.Contains(requestContext.Source.DeploymentId))
                    throw new InvalidDataException("World consumption requires an authorized actual Game backend or owning Gateway.");
                if (!options.AllowedGatewayDeployments.Contains(request.Connection.Gateway.DeploymentId))
                    throw new InvalidDataException("The World route does not belong to an authorized Gateway.");
                result = tickets.ConsumeWorld(request); break;
            }
            case ServiceRpcOperation.LoginConnectionClosed:
            {
                var request = ArchiveJson.DeserializeValue<LoginConnectionClosedRequest>(arguments);
                RequireGatewayOrigin(requestContext.Source, request.Connection); tickets.ConnectionClosed(request.Connection);
                result = new LoginNativeAuthenticationResult(true, null, "The original native Login connection was retired."); break;
            }
            case ServiceRpcOperation.BusinessHealth:
                result = new ServiceBusinessHealthResult(context.Identity, ObserveHealth().AdmitsNewWork, "Login account/ticket authority readiness."); break;
            default: throw new InvalidDataException("This operation is not a Login capability.");
        }
        return ArchiveJson.ToElement(result);
    }
    private static void RequireGatewayOrigin(ServiceInstanceIdentity source, GatewayConnectionIdentity connection)
    {
        connection.Validate();
        if (source.Kind != ServiceKind.Gateway || source != connection.Gateway)
            throw new InvalidDataException("The Login source does not own the exact Gateway connection generation.");
    }

    public void CloseAdmission() { Interlocked.Exchange(ref admissionClosed, 1); server?.CloseAdmission(); gameServer?.CloseAdmission(); }
    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext drainContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); CloseAdmission();
        lock (phaseGate) return draining ??= DrainToCompletionAsync();
    }
    private async Task<ServiceDrainResult> DrainToCompletionAsync()
    {
        await Task.Yield();
        if (server is not null) await server.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        if (gameServer is not null) await gameServer.DrainAsync(CancellationToken.None).ConfigureAwait(false);
        while (storage is not null && journal?.PendingRoots > 0)
        {
            try { if (await storage.ResolvePendingAsync(CancellationToken.None).ConfigureAwait(false) == 0) break; }
            catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException)
            { Volatile.Write(ref failure, "Login retains unresolved account roots; their original Archive resolution remains required."); }
            await Task.Delay(250).ConfigureAwait(false);
        }
        if (journal?.PendingRoots > 0) throw new LoginAccountUnavailableException("Login partial startup retains unresolved account metadata.");
        Volatile.Write(ref failure, null);
        return new(true, 0, "Login accepted authentication/results and original account roots have actually drained.");
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (phaseGate)
        {
            if (draining?.IsCompletedSuccessfully != true || !draining.Result.Completed)
                throw new InvalidOperationException("Login stop requires its original actual completed drain.");
            return stopping ??= StopToCompletionAsync();
        }
    }
    private async Task StopToCompletionAsync()
    {
        await Task.Yield();
        if (server is not null) await server.StopAsync(CancellationToken.None).ConfigureAwait(false);
        if (gameServer is not null) await gameServer.StopAsync(CancellationToken.None).ConfigureAwait(false);
        if (archive is not null) await archive.DisposeAsync().ConfigureAwait(false);
        tickets?.Clear(); Volatile.Write(ref started, 0);
    }
}
