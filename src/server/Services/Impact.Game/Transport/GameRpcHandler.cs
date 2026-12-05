using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Game;

internal sealed class GameRpcHandler(LocalServer server, ServiceRpcClient login, int maximumConnections, GameMapBridge bridge)
    : IServiceRpcHandler
{
    private sealed record Entry(long Id, GameGatewayConnection Connection, Task Session);
    private readonly object gate = new();
    private readonly Dictionary<GatewayConnectionIdentity, Entry> connections = new();
    private readonly Dictionary<GatewayConnectionIdentity, (long Prefix, CompatibilityClosed Result)> retired = new();
    private readonly Queue<GatewayConnectionIdentity> retirementOrder = new();
    private readonly Dictionary<ServiceInstanceIdentity, long> retiredFloors = new();
    private readonly Dictionary<(GatewayConnectionIdentity Connection, Guid Request), (long Sequence, bool Accepted)> inputs = new();
    private readonly Queue<(GatewayConnectionIdentity Connection, Guid Request)> inputOrder = new();
    private long nextId;
    private bool admitting = true;
    internal int Unresolved
    { get { lock (gate) return connections.Values.Count(entry => entry.Session.IsFaulted || !server.ConnectionFinalized(entry.Id)); } }
    internal int Count { get { lock (gate) return connections.Count; } }

    internal void CloseAdmission() { lock (gate) admitting = false; }
    internal async Task<long> ConsumeWorldAsync(byte[] token, Impact.Server.Protocol.IGameConnection connection, CancellationToken cancellationToken)
    {
        if (connection is not GameGatewayConnection remote) throw new InvalidDataException("Only the exact Gateway route can use remote Login identity.");
        var fixedValue = ArchiveJson.ToElement(new LoginConsumeWorldRequest(remote.Identity, token));
        var digest = SHA256.HashData(ArchiveJson.Canonicalize(fixedValue));
        var root = new Guid(digest.AsSpan(0, 16));
        var identity = await login.InvokeAsync<LoginConsumeWorldRequest, LoginWorldIdentityResult>(
            ServiceRpcOperation.LoginConsumeWorld, root, new(remote.Identity, token), cancellationToken).ConfigureAwait(false);
        if (!identity.Accepted || identity.AccountId is not > 0 || identity.OriginatingLogin?.Gateway != remote.Identity.Gateway)
            throw new InvalidDataException("The original Login World ticket is invalid or has retired.");
        return identity.AccountId.Value;
    }
    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (context.Source.Kind != ServiceKind.Gateway || context.Target.Kind != ServiceKind.Game)
            throw new InvalidDataException("Only an authenticated Gateway may enter the Game authority.");
        switch (operation)
        {
            case ServiceRpcOperation.GameZoneEntry:
            {
                var value = ArchiveJson.DeserializeValue<GameZoneEntryRequest>(arguments);
                RequireRoute(context, value.Connection);
                try
                {
                    return ArchiveJson.ToElement(new GameZoneEntryResolution(value.Connection,
                        await bridge.EnterZoneAsync(value, requestId), false, 0));
                }
                catch (GameMapBridge.EarlyEntryRejectedException rejected)
                {
                    return ArchiveJson.ToElement(new GameZoneEntryResolution(value.Connection, null, true, 0)
                        { EarlyRejection = rejected.Rejection });
                }
                catch (GameMapProposalRejectedException)
                {
                    // Joint Abort and actual writer Release were cached by
                    // the bridge. Return their terminal result, not RPC Unknown.
                    return ArchiveJson.ToElement(bridge.ResolveEntry(new(value.Connection, requestId)));
                }
            }
            case ServiceRpcOperation.GameZoneEntryResolve:
            {
                var value = ArchiveJson.DeserializeValue<GameZoneEntryResolveRequest>(arguments);
                RequireRoute(context, value.Connection);
                return ArchiveJson.ToElement(bridge.ResolveEntry(value));
            }
            case ServiceRpcOperation.BusinessHealth:
                return ArchiveJson.ToElement(new ServiceBusinessHealthResult(context.Target, IsAdmitting(), "Game character lifecycle and asset authority; Map migration is pending."));
            case ServiceRpcOperation.CompatibilityOpen:
            {
                var value = ArchiveJson.DeserializeValue<CompatibilityOpenRequest>(arguments);
                RequireRoute(context, value.Connection);
                if (value.Connection.Endpoint != ClientEndpoint.World)
                    throw new InvalidDataException("Native Zone has the unique Map route; Game opens only World.");
                Entry entry;
                lock (gate)
                {
                    if (retired.ContainsKey(value.Connection)) throw new InvalidDataException("This original route has already finalized.");
                    if (connections.TryGetValue(value.Connection, out entry!))
                    {
                        if (entry.Connection.IsClosed) throw new IOException("The original route has retired; reenter with a new connection generation.");
                    }
                    else
                    {
                        if (!retiredFloors.TryGetValue(value.Connection.Gateway, out var floor))
                        {
                            if (retiredFloors.Count >= maximumConnections * 8)
                                return ArchiveJson.ToElement(new CompatibilityAccepted(value.Connection, 0, false));
                            retiredFloors.Add(value.Connection.Gateway, floor = 0);
                        }
                        if (value.Connection.ConnectionId <= floor)
                            return ArchiveJson.ToElement(new CompatibilityAccepted(value.Connection, 0, false));
                        // The shared RPC ledger has already admitted this
                        // original Open. A later drain closes new transport
                        // admission without cancelling accepted factories.
                        if (connections.Count >= maximumConnections)
                            return ArchiveJson.ToElement(new CompatibilityAccepted(value.Connection, 0, false));
                        var id = checked(++nextId); var remote = new GameGatewayConnection(value.Connection, context);
                        // Reserve a single original session before starting its
                        // factory; business work must run outside this short gate.
                        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        connections.Add(value.Connection, entry = new(id, remote, started.Task));
                        _ = RunSessionAsync(entry, started, value.Connection.Endpoint);
                    }
                }
                return ArchiveJson.ToElement(new CompatibilityAccepted(value.Connection, entry.Connection.LastReceiveSequence));
            }
            case ServiceRpcOperation.CompatibilityInput:
            {
                var value = ArchiveJson.DeserializeValue<CompatibilityInputRequest>(arguments); RequireRoute(context, value.Connection);
                var entry = Find(value.Connection);
                try { entry.Connection.Accept(value.ReceiveSequence, value.Plaintext); }
                catch { RecordInput(value, requestId, false); throw; }
                RecordInput(value, requestId, true);
                return ArchiveJson.ToElement(new CompatibilityAccepted(value.Connection, entry.Connection.LastReceiveSequence));
            }
            case ServiceRpcOperation.CompatibilityResolveInput:
            {
                var value = ArchiveJson.DeserializeValue<CompatibilityResolveInputRequest>(arguments); RequireRoute(context, value.Connection);
                if (value.ReceiveSequence <= 0 || value.OriginalInputRequestId == Guid.Empty || value.OriginalInputRequestId == requestId)
                    throw new InvalidDataException("Input resolution requires its original request and positive sequence.");
                // Join only the already-owned original transport factory. An
                // absent/forgotten receipt never proves that it did not execute.
                await context.WaitForRequestAsync(value.OriginalInputRequestId, ServiceRpcOperation.CompatibilityInput, acceptedLifetime).ConfigureAwait(false);
                lock (gate)
                {
                    var finalized = retired.TryGetValue(value.Connection, out var previous);
                    var exists = connections.TryGetValue(value.Connection, out var entry);
                    var prefix = finalized ? previous.Prefix : exists ? entry!.Connection.LastReceiveSequence : 0;
                    var observed = inputs.TryGetValue((value.Connection, value.OriginalInputRequestId), out var input);
                    if (observed && input.Sequence != value.ReceiveSequence)
                        throw new InvalidDataException("Input resolution changed its original sequence.");
                    var accepted = observed && input.Accepted && (finalized || exists) && prefix >= value.ReceiveSequence;
                    var rejected = !accepted && observed && !input.Accepted;
                    return ArchiveJson.ToElement(new CompatibilityInputResolution(value.Connection, value.ReceiveSequence, accepted,
                        rejected, prefix, finalized, finalized ? 0 : 1));
                }
            }
            case ServiceRpcOperation.CompatibilityClose:
            {
                var value = ArchiveJson.DeserializeValue<CompatibilityCloseRequest>(arguments); RequireRoute(context, value.Connection);
                lock (gate)
                    if (retired.TryGetValue(value.Connection, out var previous))
                    {
                        if (previous.Prefix != value.LastReceiveSequence) throw new InvalidDataException("A retired route cannot change its accepted prefix.");
                        return ArchiveJson.ToElement(previous.Result);
                    }
                var entry = Find(value.Connection); entry.Connection.EndInput(value.LastReceiveSequence);
                await entry.Session.ConfigureAwait(false);
                var finalized = server.ConnectionFinalized(entry.Id);
                var result = new CompatibilityClosed(value.Connection, finalized, finalized ? 0 : 1);
                if (finalized) RecordRetirement(entry, result);
                return ArchiveJson.ToElement(result);
            }
            default: throw new InvalidDataException("The Game endpoint rejects this service operation.");
        }
    }
    private async Task RunSessionAsync(Entry entry, TaskCompletionSource completion, ClientEndpoint endpoint)
    {
        await Task.Yield();
        try { await server.HandleGatewayConnectionAsync(entry.Id, entry.Connection, endpoint, CancellationToken.None).ConfigureAwait(false); completion.TrySetResult(); }
        catch (Exception error) { completion.TrySetException(error); }
    }
    private bool IsAdmitting() { lock (gate) return admitting; }
    private void RecordInput(CompatibilityInputRequest value, Guid request, bool accepted)
    {
        lock (gate)
        {
            var key = (value.Connection, request);
            if (inputs.ContainsKey(key)) return;
            while (inputOrder.Count >= maximumConnections * 8) inputs.Remove(inputOrder.Dequeue());
            inputs.Add(key, (value.ReceiveSequence, accepted)); inputOrder.Enqueue(key);
        }
    }
    private Entry Find(GatewayConnectionIdentity identity)
    { lock (gate) return connections.TryGetValue(identity, out var entry) ? entry : throw new InvalidDataException("The original connection route is unknown."); }
    private static void RequireRoute(ServiceRpcRequestContext context, GatewayConnectionIdentity identity)
    {
        identity.Validate();
        if (identity.Gateway != context.Source || identity.Endpoint is not (ClientEndpoint.World or ClientEndpoint.Zone))
            throw new InvalidDataException("The typed connection differs from its authenticated Gateway and endpoint.");
    }
    internal async Task DrainAsync()
    {
        CloseAdmission();
        Entry[] snapshot; lock (gate) snapshot = connections.Values.ToArray();
        foreach (var endpoint in new[] { ClientEndpoint.Zone, ClientEndpoint.World })
        {
            var entries = snapshot.Where(entry => entry.Connection.Identity.Endpoint == endpoint).ToArray();
            foreach (var entry in entries) entry.Connection.EndInput();
            await Task.WhenAll(entries.Select(entry => entry.Session)).ConfigureAwait(false);
        }
        if (snapshot.Any(entry => !server.ConnectionFinalized(entry.Id)))
            throw new InvalidOperationException("An original role/scene retirement remains unresolved.");
        foreach (var entry in snapshot) RecordRetirement(entry, new(entry.Connection.Identity, true, 0));
    }
    internal void RetireBrokenRoutes()
    {
        Entry[] snapshot; lock (gate) snapshot = connections.Values.ToArray();
        foreach (var entry in snapshot)
            if (!entry.Connection.RouteConnected)
            {
                entry.Connection.EndInput();
                if (entry.Session.IsCompletedSuccessfully && server.ConnectionFinalized(entry.Id))
                    RecordRetirement(entry, new(entry.Connection.Identity, true, 0));
            }
    }
    private void RecordRetirement(Entry entry, CompatibilityClosed result)
    {
        lock (gate)
        {
            var identity = entry.Connection.Identity;
            if (!retired.ContainsKey(identity))
            {
                // Forgotten ancient routes stay unknown, never reopen and do
                // not receive a fabricated successful Close response.
                while (retirementOrder.Count >= maximumConnections * 8)
                {
                    var forgotten = retirementOrder.Dequeue(); retired.Remove(forgotten);
                    retiredFloors[forgotten.Gateway] = Math.Max(retiredFloors[forgotten.Gateway], forgotten.ConnectionId);
                }
                retired.Add(identity, (entry.Connection.LastReceiveSequence, result)); retirementOrder.Enqueue(identity);
            }
            connections.Remove(identity);
        }
    }
}
