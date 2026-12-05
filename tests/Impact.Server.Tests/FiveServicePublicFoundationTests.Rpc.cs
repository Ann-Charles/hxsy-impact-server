using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Transport;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task RpcCapacityAndDisconnect()
    {
        FrozenJsonBoundaries();
        RpcHashBoundAuthentication();
        await OrderedReceivePreprocessor();
        await SaturateRpc(clientMaximum: 8, serverMaximum: 4);
        await SaturateRpc(clientMaximum: 4, serverMaximum: 8);
        await UnknownRpcReplay();
        await LostConfirmCleanupReconnectReplay();
        await LostIncomingReply();
        Console.WriteLine("RPC: real authenticated 64KiB TCP, incoming/outgoing saturation, Completion reserve, disconnect replay and lost replies passed.");
    }

    private static void RpcHashBoundAuthentication()
    {
        // Exercise the actual closed wire codec without making its internal
        // frame types a second public protocol/API just for this fixture.
        var assembly = typeof(ServiceRpcClient).Assembly;
        var wire = assembly.GetType("Impact.Service.Transport.ServiceRpcWire")!;
        var kindType = assembly.GetType("Impact.Service.Transport.RpcWireKind")!;
        var packetType = assembly.GetType("Impact.Service.Transport.RpcPacket")!;
        var helloType = assembly.GetType("Impact.Service.Transport.RpcHello")!;
        var requestKind = Enum.Parse(kindType, "Request");
        var responseKind = Enum.Parse(kindType, "Response");
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var session = Guid.NewGuid(); var correlation = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(32); var limits = new ArchiveProtocolLimits();
        const string binding = "test-authenticated-session-binding";
        var payload = ArchiveJson.ToElement(new { requestId = Guid.NewGuid(), message = new string('x', 8192) });
        string HashOf(JsonElement body) => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(body, limits))).ToLowerInvariant();
        var payloadHash = HashOf(payload);
        var signed = wire.GetMethod("Sign")!.Invoke(null,
            [requestKind, session, 1L, correlation, game, map, payload, binding, key, limits, payloadHash])!;
        var signedValue = ArchiveJson.ToElement(signed, limits);
        var proof = signedValue.GetProperty("proof").GetString()!;
        object Packet(object kind, JsonElement body, string hash, string signature, Guid? changedCorrelation = null,
            ServiceInstanceIdentity? changedSource = null, ServiceInstanceIdentity? changedTarget = null)
            => Activator.CreateInstance(packetType, kind, ArchiveJson.ToElement(new
            { sessionId = session, sequence = 1L, correlationId = changedCorrelation ?? correlation,
                source = changedSource ?? game, target = changedTarget ?? map, payloadHash = hash, payload = body, proof = signature }, limits))!;
        void Verify(object packet, long expectedSequence = 1, Guid? expectedSession = null, string expectedBinding = binding)
        {
            object?[] arguments = [packet, expectedSession ?? session, expectedSequence, game, map, expectedBinding, key, limits, null];
            wire.GetMethod("Verify")!.Invoke(null, arguments);
        }
        void Refused(Action check)
        {
            try { check(); throw new InvalidOperationException("Tampered or old RPC authentication was accepted."); }
            catch (TargetInvocationException error) when (error.InnerException is ServiceRpcException) { }
        }
        Verify(Packet(requestKind, payload, payloadHash, proof));
        foreach (var kind in new[] { responseKind, Enum.Parse(kindType, "Confirm") })
        {
            var signedOther = wire.GetMethod("Sign")!.Invoke(null,
                [kind, session, 1L, correlation, game, map, payload, binding, key, limits, payloadHash])!;
            Verify(Packet(kind, payload, payloadHash, ArchiveJson.ToElement(signedOther).GetProperty("proof").GetString()!));
        }
        var tampered = ArchiveJson.ToElement(new { requestId = Guid.NewGuid(), message = "changed" }, limits);
        Refused(() => Verify(Packet(requestKind, tampered, payloadHash, proof)));
        Refused(() => Verify(Packet(requestKind, tampered, HashOf(tampered), proof)));
        Refused(() => Verify(Packet(responseKind, payload, payloadHash, proof)));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof, Guid.NewGuid())));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof, changedSource: Identity(ServiceKind.Game))));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof, changedTarget: Identity(ServiceKind.Map))));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof), expectedSequence: 2));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof), expectedSession: Guid.NewGuid()));
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, proof), expectedBinding: "different-authenticated-link"));
        var oldContext = ArchiveJson.Canonicalize(ArchiveJson.ToElement(new
        {
            domain = "impact.service.rpc.message.v1", kind = requestKind, binding,
            message = new { sessionId = session, sequence = 1L, correlationId = correlation,
                source = game, target = map, payloadHash, payload, proof = "" }
        }, limits), limits);
        Refused(() => Verify(Packet(requestKind, payload, payloadHash, TransportMessageAuthentication.CreateProof(oldContext, key))));
        var version = (int)wire.GetField("Version")!.GetRawConstantValue()!;
        Require(version == 2, "Changed authentication context requires an explicit version fence.");
        var context = (byte[])wire.GetMethod("Context", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,
            [requestKind, signed, binding, limits])!;
        Require(context.Length < 2048 && payload.GetProperty("message").GetString()!.Length > context.Length * 4,
            "Hash-bound HMAC context unexpectedly retained the full business payload.");
        object Hello(int protocol) => Activator.CreateInstance(helloType, protocol, game, Hash, map.Kind,
            map.DeploymentId, map.InstanceId, session, TransportMessageAuthentication.CreateNonce(), 65536)!;
        wire.GetMethod("ValidateHello")!.Invoke(null, [Hello(version)]);
        Refused(() => wire.GetMethod("ValidateHello")!.Invoke(null, [Hello(1)]));
        Console.WriteLine("RPC v2 authenticates full payload hash and exact kind/session/sequence/correlation/peers; changed body/hash/context and v1 are refused.");
    }

    private static async Task SaturateRpc(int clientMaximum, int serverMaximum)
    {
        var entered = Signal(); var release = Signal(); var dataCalls = 0; var completions = 0;
        var handler = new RpcHandler(async (_, operation, _, arguments) =>
        {
            if (operation == ServiceRpcOperation.GameZoneBusiness)
            {
                if (Interlocked.Increment(ref dataCalls) == 3) entered.TrySetResult();
                await release.Task; return JsonSerializer.SerializeToElement(arguments.GetProperty("id").GetInt32());
            }
            Interlocked.Increment(ref completions); return JsonSerializer.SerializeToElement(99);
        });
        var (server, client) = await CreateRpc(handler, clientMaximum, serverMaximum);
        var pending = new List<Task<int>>();
        try
        {
            for (var i = 0; i < 3; i++) pending.Add(client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, Guid.NewGuid(), new { id = i }));
            await entered.Task.WaitAsync(Bound);
            var refusal = await ExpectAsync<ServiceRpcException>(() => client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness,
                Guid.NewGuid(), new { id = 4 }));
            Require(!refusal.MayHaveExecuted && dataCalls == 3, "Saturated RPC executed a refused data operation.");
            var dataPrepare = await ExpectAsync<ServiceRpcException>(() => client.InvokeAsync<object, int>(ServiceRpcOperation.CommonPrepare,
                Guid.NewGuid(), new { plan = new { capacityClass = "Data" } }));
            Require(!dataPrepare.MayHaveExecuted && completions == 0, "Ordinary Prepare borrowed positive Completion reserve.");
            var result = await client.InvokeAsync<object, int>(ServiceRpcOperation.CommonPrepare, Guid.NewGuid(),
                new { plan = new { capacityClass = "Completion" } }).WaitAsync(Bound);
            Require(result == 99 && completions == 1 && pending.All(task => !task.IsCompleted),
                "Real Completion request failed to pass saturated unrelated data work.");
            release.TrySetResult(); Require((await Task.WhenAll(pending).WaitAsync(Bound)).SequenceEqual([0, 1, 2]), "RPC responses changed source order/identity.");
            await Eventually(() => server.RetainedRequests == 0);
            await server.StopAsync().WaitAsync(Bound);
            await Eventually(() => !client.IsConnected);
            await client.DisposeAsync().AsTask().WaitAsync(Bound);
            Require(server.ResourcesRetired && client.ResourcesRetired, "A fully written closed RPC link failed normal cleanup.");
        }
        finally
        {
            release.TrySetResult();
            try { await Task.WhenAll(pending).WaitAsync(Bound); } catch { }
            await QuietDispose(client); await QuietDispose(server);
        }
    }

    private static async Task UnknownRpcReplay()
    {
        var entered = Signal(); var release = Signal(); var executed = 0;
        var (server, client) = await CreateRpc(new RpcHandler(async (_, _, _, _) =>
        {
            Interlocked.Increment(ref executed); entered.TrySetResult(); await release.Task; return JsonSerializer.SerializeToElement(77);
        }));
        try
        {
            var root = Guid.NewGuid(); var first = client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, root, new { id = 1 });
            await entered.Task.WaitAsync(Bound); CloseClientSocket(client);
            var unknown = await ExpectAsync<ServiceRpcException>(() => first);
            Require(unknown.MayHaveExecuted, "Physical loss converted an accepted RPC into before-admission rejection.");
            release.TrySetResult();
            var replay = await client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, root, new { id = 1 }).WaitAsync(Bound);
            Require(replay == 77 && executed == 1, "Reconnection re-executed or lost the original accepted RPC root.");
            await Eventually(() => server.RetainedRequests == 0);
        }
        finally { release.TrySetResult(); await QuietDispose(client); await QuietDispose(server); }
    }

    private static async Task LostIncomingReply()
    {
        var entered = Signal(); var release = Signal();
        var callback = new RpcHandler(async (_, _, _, _) =>
        { entered.TrySetResult(); await release.Task; return JsonSerializer.SerializeToElement(11); });
        var main = new RpcHandler(async (context, _, _, _) =>
        {
            try { return JsonSerializer.SerializeToElement(await context.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, Guid.NewGuid(), new { id = 9 })); }
            catch (ServiceRpcException) { return JsonSerializer.SerializeToElement(-1); }
        });
        var (server, client) = await CreateRpc(main, incoming: callback);
        try
        {
            var call = client.InvokeAsync<object, int>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new { id = 1 });
            await entered.Task.WaitAsync(Bound); CloseClientSocket(client);
            await ExpectAsync<ServiceRpcException>(() => call);
            // The reply has not reached outbox admission yet. Client cleanup
            // must still retain its genuine accepted handler obligation.
            var disposing = client.DisposeAsync().AsTask();
            Require(!disposing.IsCompleted, "Disposal erased an accepted handler before its actual completion.");
            release.TrySetResult();
            var failure = await ExpectAsync<ServiceRpcException>(() => disposing);
            Require(failure.MayHaveExecuted && client.ResourcesRetired, "Unpublished accepted reply became a successful clean close.");
        }
        finally { release.TrySetResult(); await QuietDispose(client); await QuietDispose(server); }
    }

    private static async Task<(ServiceRpcServer Server, ServiceRpcClient Client)> CreateRpc(IServiceRpcHandler handler,
        int clientMaximum = 8, int serverMaximum = 8, IServiceRpcHandler? incoming = null,
        ServiceKind serverKind = ServiceKind.Map, ServiceKind clientKind = ServiceKind.Game)
    {
        var game = Identity(clientKind); var map = Identity(serverKind); var key = RandomNumberGenerator.GetBytes(32);
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var server = new ServiceRpcServer(new()
        {
            Identity = map, BuildHash = Hash, Address = IPAddress.Loopback, Port = port, Key = key,
            AllowedPeers = [new(clientKind, game.DeploymentId, game.InstanceId, Hash)],
            MaximumPendingRequests = serverMaximum, MaximumRetainedBytes = 1024 * 1024, MaximumFrameBytes = 65536
        }, handler);
        var client = new ServiceRpcClient(new()
        {
            Identity = game, BuildHash = Hash, Host = "127.0.0.1", Port = port, Key = key,
            ExpectedKind = serverKind, ExpectedDeploymentId = map.DeploymentId, ExpectedInstanceId = map.InstanceId,
            MaximumPendingRequests = clientMaximum, MaximumRetainedBytes = 1024 * 1024, MaximumFrameBytes = 65536,
            RequestTimeoutMilliseconds = 5000
        }, incoming);
        await server.StartAsync(); await client.ConnectAsync().WaitAsync(Bound);
        return (server, client);
    }
    private static void CloseClientSocket(ServiceRpcClient client)
    {
        var peer = typeof(ServiceRpcClient).GetField("peer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(client)!;
        var socket = (TcpClient)peer.GetType().GetField("socket", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(peer)!;
        socket.Dispose();
    }
    private static async Task QuietDispose(IAsyncDisposable value)
    { try { await value.DisposeAsync().AsTask().WaitAsync(Bound); } catch { } }
    private sealed class RpcHandler(Func<ServiceRpcRequestContext, ServiceRpcOperation, Guid, JsonElement, Task<JsonElement>> execute) : IServiceRpcHandler
    {
        public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation, Guid requestId,
            JsonElement arguments, CancellationToken acceptedLifetime) => await execute(context, operation, requestId, arguments);
    }
}
