using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

internal static class MapGatewayPresentationRetirementTests
{
    internal static async Task AcceptedInputAfterPresentationLoss()
    {
        var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway); var game = Identity(ServiceKind.Game);
        var binding = new MapRouteBinding(new(new(1, 1), game, 1, "presentation-fixture"),
            new(new("presentation-fixture", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid()),
            new(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone), 1, map, Guid.NewGuid());
        var type = typeof(MapRuntime).Assembly.GetType("Impact.Map.MapGatewayConnection", throwOnError: true)!;
        IGameConnection? connection = null;
        var writeEntered = Signal(); var releaseWrite = Signal();
        var abortNotified = Signal();
        var delayedHop = Signal(); var resumeHop = Signal();
        var blockWrite = false;
        var delivered = new List<byte[]>(); var batches = new List<(long Sequence, int Count)>();
        var serverHandler = new Handler((context, operation, _, _) =>
        {
            if (operation == ServiceRpcOperation.BusinessHealth) return Task.FromResult(ArchiveJson.ToElement(true));
            if (operation != ServiceRpcOperation.MapRouteOpen) throw new InvalidOperationException("Unexpected Map fixture operation.");
            connection = (IGameConnection)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, args: [binding, context], culture: null)!;
            return Task.FromResult(ArchiveJson.ToElement(true));
        });
        var gatewayHandler = new Handler(async (_, operation, _, arguments) =>
        {
            if (operation == ServiceRpcOperation.MapRouteOutput)
            {
                var output = ArchiveJson.DeserializeValue<MapRouteOutputRequest>(arguments);
                if (!blockWrite)
                {
                    if (output.PlaintextFrames is [var only] && only[0] == 8)
                    { delayedHop.TrySetResult(); await resumeHop.Task; }
                    batches.Add((output.SendSequence, output.PlaintextFrames.Length));
                    delivered.AddRange(output.PlaintextFrames);
                    return ArchiveJson.ToElement(new MapRouteOutputResult(output.Binding, output.SendSequence, true, true));
                }
                writeEntered.TrySetResult(); await releaseWrite.Task;
                return ArchiveJson.ToElement(new MapRouteOutputResult(output.Binding, output.SendSequence, true, false));
            }
            if (operation == ServiceRpcOperation.MapRouteFlush)
            {
                var flush = ArchiveJson.DeserializeValue<MapRouteFlushRequest>(arguments);
                return ArchiveJson.ToElement(new MapRouteFlushResult(flush.Binding, flush.LastSendSequence, true));
            }
            if (operation == ServiceRpcOperation.MapRouteAbort)
            {
                Require(ArchiveJson.DeserializeValue<MapRouteAbortRequest>(arguments).Binding == binding,
                    "Presentation abort targeted another native route.");
                abortNotified.TrySetResult(); return ArchiveJson.ToElement(true);
            }
            return ArchiveJson.ToElement(41);
        });
        var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start();
        var port = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var key = RandomNumberGenerator.GetBytes(32); var hash = new string('a', 64);
        await using var server = new ServiceRpcServer(new()
        {
            Identity = map, BuildHash = hash, Address = IPAddress.Loopback, Port = port, Key = key,
            AllowedPeers = [new(ServiceKind.Gateway, gateway.DeploymentId, gateway.InstanceId, hash)]
        }, serverHandler);
        await using var client = new ServiceRpcClient(new()
        {
            Identity = gateway, BuildHash = hash, Host = "127.0.0.1", Port = port, Key = key,
            ExpectedKind = ServiceKind.Map, ExpectedDeploymentId = map.DeploymentId, ExpectedInstanceId = map.InstanceId,
            RequestTimeoutMilliseconds = 3000
        }, gatewayHandler);
        await server.StartAsync(); await client.ConnectAsync();
        try
        {
            await client.InvokeAsync<object, bool>(ServiceRpcOperation.MapRouteOpen, Guid.NewGuid(), new { });
            var actual = connection ?? throw new InvalidOperationException("Real authenticated Map connection was not constructed.");
            type.GetMethod("Accept", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(actual, [2L, new byte[] { 1, 0 }]);
            type.GetMethod("Accept", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(actual, [3L, new byte[] { 2, 0 }]);
            actual.EnableReceiveQueue();
            var burst = Enumerable.Range(0, 120).Select(index => new byte[] { 7, 0, (byte)index }).ToArray();
            await actual.SendBatchAsync(burst, CancellationToken.None);
            await actual.FlushAsync();
            Require(batches.SequenceEqual(new[] { (1L, 64), (2L, 56) })
                && delivered.Count == burst.Length && delivered.Zip(burst).All(pair => pair.First.SequenceEqual(pair.Second)),
                "The real service hop did not preserve bounded native batches, exact FIFO frames and send-prefix flush.");
            await actual.SendAsync(new byte[] { 8, 0 }, CancellationToken.None);
            await delayedHop.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await actual.SendAsync(new byte[] { 9, 0 }, CancellationToken.None);
            Require(await client.InvokeAsync<object, bool>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new { }),
                "A delayed route publication blocked unrelated control on the shared service transport.");
            await Task.Delay(2100); // Distinguish service-hop age from the native socket's old 2s policy.
            resumeHop.TrySetResult(); await actual.FlushAsync();
            Require(!actual.IsClosed && delivered[^2][0] == 8 && delivered[^1][0] == 9,
                "A bounded service-hop delay retired a draining client or reordered its queued native prefix.");
            await VerifyFaultedSessionRetirementGate(binding, actual, closed: false);
            blockWrite = true;
            await actual.SendAsync(new byte[] { 3, 0 }, CancellationToken.None);
            await writeEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            // Gateway's actual peer-close announcement ends delivery while the
            // original publication RPC remains pending. Do not drain business
            // input by disposing its queue or await that impossible client write.
            type.GetMethod("RetirePresentation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(actual, [null]);
            await abortNotified.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Require(actual.IsClosed && (await actual.ReceiveAsync(CancellationToken.None))!.SequenceEqual(new byte[] { 1, 0 })
                && (await actual.ReceiveAsync(CancellationToken.None))!.SequenceEqual(new byte[] { 2, 0 })
                && await actual.ReceiveAsync(CancellationToken.None) is null,
                "Presentation retirement discarded or reordered the original accepted input FIFO.");
            await VerifyFaultedSessionRetirementGate(binding, actual, closed: true);
            try { await actual.FlushAsync(); throw new InvalidOperationException("Undeliverable output was falsely reported written."); }
            catch (IOException error)
            { Require(error.GetType().Name == "MapPresentationUnavailableException", "Lost presentation was confused with an unresolved business operation."); }
            releaseWrite.TrySetResult();
            // Peer-close is per native route, not the authenticated interservice
            // link. Another route/control operation must still complete there.
            Require(await client.InvokeAsync<object, bool>(ServiceRpcOperation.BusinessHealth, Guid.NewGuid(), new { }),
                "Native presentation loss closed the shared authenticated Map transport.");
            await VerifyRetainedCloseReplay(binding, actual);
            await actual.DisposeAsync();
            if (!ReferenceEquals(connection, actual)) await connection!.DisposeAsync();
            connection = null;
            Console.WriteLine("VERIFIED Map Gateway presentation retirement: actual authenticated RPC output in flight, peer-close preserves accepted FIFO, failed delivery stays failed, shared service transport survives.");
        }
        finally
        {
            resumeHop.TrySetResult();
            releaseWrite.TrySetResult();
            if (connection is not null) await connection.DisposeAsync();
        }
    }
    private static async Task VerifyFaultedSessionRetirementGate(MapRouteBinding binding, IGameConnection connection, bool closed)
    {
        var type = typeof(MapRuntime).Assembly.GetType("Impact.Map.MapCommonRpcHandler", true)!;
        var routeType = type.GetNestedType("Route", BindingFlags.NonPublic)!;
        var route = Activator.CreateInstance(routeType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [binding, connection], null)!;
        var session = routeType.GetField("Session", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var awaitSession = type.GetMethod("AwaitSettledNativeSessionAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        var failure = new InvalidDataException("fixture native input qualification failed");
        var ended = Task.FromException(failure);
        session.SetValue(route, ended);
        var settled = (Task)awaitSession.Invoke(null, [route])!;
        if (closed) await settled.WaitAsync(TimeSpan.FromSeconds(2));
        else
        {
            try
            {
                await settled.WaitAsync(TimeSpan.FromSeconds(2));
                throw new InvalidOperationException("An open native output treated its failed input session as retired.");
            }
            catch (InvalidDataException error) { Require(ReferenceEquals(error, failure), "Native retirement lost its actual input fault."); }
        }
        Require(ended.IsFaulted && ReferenceEquals(ended.Exception!.InnerException, failure)
            && connection.IsClosed == closed, "Retirement fabricated a successful session or changed actual presentation ownership.");
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.SetValue(route, pending.Task);
        settled = (Task)awaitSession.Invoke(null, [route])!;
        Require(!settled.IsCompleted, "A closed native output skipped its still-pending accepted input work.");
        pending.TrySetResult(); await settled.WaitAsync(TimeSpan.FromSeconds(2));
        if (closed)
        {
            session.SetValue(route, Task.FromCanceled(new CancellationToken(canceled: true)));
            try
            {
                await ((Task)awaitSession.Invoke(null, [route])!).WaitAsync(TimeSpan.FromSeconds(2));
                throw new InvalidOperationException("Output close changed an unresolved cancelled native session into successful retirement.");
            }
            catch (OperationCanceledException) { }
        }
    }
    private static async Task VerifyRetainedCloseReplay(MapRouteBinding binding, IGameConnection connection)
    {
        // Target the exact handler state after actor-confirm removal but before
        // its retained Close completes. No fresh actor/runtime may be consulted.
        var type = typeof(MapRuntime).Assembly.GetType("Impact.Map.MapCommonRpcHandler", true)!;
        var routeType = type.GetNestedType("Route", BindingFlags.NonPublic)!;
        var route = Activator.CreateInstance(routeType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [binding, connection], null)!;
        var closing = new TaskCompletionSource<MapRouteClosed>(TaskCreationOptions.RunContinuationsAsynchronously);
        routeType.GetField("Closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(route, closing.Task);
        var routesType = typeof(System.Collections.Concurrent.ConcurrentDictionary<,>).MakeGenericType(typeof(MapRouteBinding), routeType);
        var retained = Activator.CreateInstance(routesType)!;
        Require((bool)routesType.GetMethod("TryAdd")!.Invoke(retained, [binding, route])!, "Could not retain the exact closing route fixture.");
        var handler = RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("routes", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(handler, retained);
        var close = type.GetMethod("CloseBoundRouteAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var replay = (Task<MapRouteClosed>)close.Invoke(handler, [new MapRouteCloseRequest(binding, 3, true)])!;
        Require(ReferenceEquals(replay, closing.Task) && !replay.IsCompleted,
            "Known close replay consulted a removed live actor, created a fresh close or falsely declared completion.");
        try
        {
            close.Invoke(handler, [new MapRouteCloseRequest(binding, 4, true)]);
            throw new InvalidOperationException("A retained close replay changed its exact accepted prefix.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException) { }
        var original = new MapRouteClosed(binding, 3, false, 1, null);
        closing.TrySetResult(original);
        Require(ReferenceEquals(await replay, original), "Known close replay replaced its original unresolved outcome.");
    }
    private sealed class Handler(Func<ServiceRpcRequestContext, ServiceRpcOperation, Guid, JsonElement, Task<JsonElement>> call) : IServiceRpcHandler
    {
        public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
            Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime) => await call(context, operation, requestId, arguments);
    }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Require(bool value, string diagnostic) { if (!value) throw new InvalidOperationException(diagnostic); }
}
