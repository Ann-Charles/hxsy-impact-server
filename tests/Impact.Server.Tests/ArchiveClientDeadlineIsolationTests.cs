using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

internal static class ArchiveClientDeadlineIsolationTests
{
    internal static async Task SharedChannelAndCanonicalSets()
    {
        CanonicalBoundaries();
        var first = SceneKnownEnchantState.KnownEmpty with
        { RuntimeSpellGroupEffects = new HashSet<uint> { 31, 17, 2 }, RuntimeShieldEffects = new HashSet<uint> { 43, 1 } };
        var second = first with
        { RuntimeSpellGroupEffects = new HashSet<uint> { 2, 17, 31 }, RuntimeShieldEffects = new HashSet<uint> { 1, 43 } };
        var encoded = ArchiveJson.Canonicalize(ArchiveJson.ToElement(first));
        Require(encoded.AsSpan().SequenceEqual(ArchiveJson.Canonicalize(ArchiveJson.ToElement(second)))
            && encoded.AsSpan().SequenceEqual(ArchiveJson.Canonicalize(ArchiveJson.ToElement(
                ArchiveJson.DeserializeValue<SceneKnownEnchantState>(ArchiveJson.ToElement(first))))),
            "Equivalent read-only set insertion/frozen iteration orders changed the fixed Game/Map hash.");

        var key = RandomNumberGenerator.GetBytes(32);
        await using var server = new ScriptedArchive(key);
        await using var client = new ArchiveClient(new("127.0.0.1", server.ControlPort, server.DataPort,
            Guid.NewGuid(), "deadline-isolation", RequestTimeoutMilliseconds: 700,
            ShutdownTimeoutMilliseconds: 1000) { DeploymentId = Guid.NewGuid() }, key);
        await client.ConnectAsync().WaitAsync(TimeSpan.FromSeconds(3));
        var slowA = client.CallAsync<ArchivePersistenceCall, ArchivePersistenceResult>(ArchiveMessageKind.ColdRead,
            Call(client.GameInstanceId, 1), ArchiveMessageKind.RpcResult);
        await server.FirstReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        // B shares the same physical data channel, but its own deadline starts
        // later. The server deliberately holds both until A alone expires.
        await Task.Delay(450);
        var laterB = client.CallAsync<ArchivePersistenceCall, ArchivePersistenceResult>(ArchiveMessageKind.ColdRead,
            Call(client.GameInstanceId, 2), ArchiveMessageKind.RpcResult);
        await server.SecondReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        ArchiveTransportUnavailableException? unknown = null;
        try { await slowA.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (ArchiveTransportUnavailableException error) { unknown = error; }
        Require(unknown is { MayHaveExecuted: true } && !laterB.IsCompleted && client.PendingRequests == 1,
            "A response timeout aborted B's accepted shared-channel completion or lost A's unknown obligation.");
        server.ReleaseReplies.TrySetResult();
        var replyB = await laterB.WaitAsync(TimeSpan.FromSeconds(2));
        Require(replyB.Status == ArchivePersistenceCallStatus.Committed
            && replyB.Result.GetProperty("character").GetInt64() == 2,
            "B's original admitted completion did not survive A's independent deadline.");
        // The server writes A's late reply too. A new C request must still use
        // this authenticated channel, and the orphan correlation is ignored.
        var replyC = await client.CallAsync<ArchivePersistenceCall, ArchivePersistenceResult>(ArchiveMessageKind.ColdRead,
            Call(client.GameInstanceId, 3), ArchiveMessageKind.RpcResult).WaitAsync(TimeSpan.FromSeconds(2));
        Require(replyC.Result.GetProperty("character").GetInt64() == 3 && server.DataConnections == 1
            && client.PendingRequests == 0, "A late response reset the shared link or damaged C's exact result.");
        Console.WriteLine("VERIFIED Archive client: authenticated shared TCP channel, A-only timeout unknown, B completion, ignored late A, C reuse; equivalent read-only sets retain identical canonical hashes.");
    }

    private static ArchivePersistenceCall Call(Guid producer, long character)
    {
        var call = new ArchivePersistenceCall(ArchivePersistenceCallKind.CharacterLoad,
            ArchiveJson.ToElement(new ArchiveCharacterLoadRequest(1, character, "deadline-" + character, 0)))
        { OperationId = Guid.NewGuid(), ProducerGameInstanceId = producer, AccountId = 1, CharacterId = character };
        return call with { CanonicalPayloadHash = ArchivePersistenceCallIdentity.Hash(call) };
    }

    private sealed class ScriptedArchive : IAsyncDisposable
    {
        private readonly TcpListener control = new(IPAddress.Loopback, 0), data = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stopping = new();
        private readonly Guid identity = Guid.NewGuid();
        private readonly byte[] key;
        private readonly Task controlWork, dataWork;
        private TcpClient? controlSocket, dataSocket;
        private int dataConnections;
        internal readonly TaskCompletionSource FirstReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource SecondReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource ReleaseReplies = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int ControlPort => ((IPEndPoint)control.LocalEndpoint).Port;
        internal int DataPort => ((IPEndPoint)data.LocalEndpoint).Port;
        internal int DataConnections => Volatile.Read(ref dataConnections);
        internal ScriptedArchive(byte[] key)
        {
            this.key = key;
            control.Start(); data.Start();
            controlWork = Serve(ArchiveChannel.Control); dataWork = Serve(ArchiveChannel.Data);
        }
        private async Task Serve(ArchiveChannel channel)
        {
            var listener = channel == ArchiveChannel.Control ? control : data;
            var socket = await listener.AcceptTcpClientAsync(stopping.Token);
            if (channel == ArchiveChannel.Control) controlSocket = socket;
            else { dataSocket = socket; Interlocked.Increment(ref dataConnections); }
            socket.NoDelay = true;
            var stream = socket.GetStream();
            var limits = new ArchiveProtocolLimits(MaximumFrameBytes: channel == ArchiveChannel.Control ? 65536 : 1048576);
            var helloEnvelope = await Read(stream, limits);
            var hello = ArchiveJson.Deserialize<ArchiveHello>(helloEnvelope.Payload);
            Require(hello.Channel == channel, "Archive fixture received the wrong authenticated channel.");
            var challenge = new ArchiveHelloChallenge(identity, "deadline-fixture", ArchiveProtocol.CurrentVersion,
                ArchiveAuthentication.CreateChallengeNonce(), DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds());
            await Reply(stream, limits, helloEnvelope, ArchiveMessageKind.HelloChallenge, challenge);
            var proofEnvelope = await Read(stream, limits);
            var proof = ArchiveJson.Deserialize<ArchiveHelloProof>(proofEnvelope.Payload);
            Require(ArchiveAuthentication.VerifyProof(hello, challenge, helloEnvelope.GameInstanceId,
                helloEnvelope.TransportSessionId, key, proof.Proof), "Archive fixture peer proof was invalid.");
            var accepted = new ArchiveHelloAccepted("deadline-fixture", identity, ArchiveProtocol.CurrentVersion,
                [ArchiveCapability.Handshake, ArchiveCapability.Health, ArchiveCapability.ColdReads], true, "ready");
            accepted = accepted with { AuthenticationProof = ArchiveAuthentication.CreateServiceProof(hello, challenge,
                accepted, helloEnvelope.GameInstanceId, helloEnvelope.TransportSessionId, key) };
            await Reply(stream, limits, proofEnvelope, ArchiveMessageKind.HelloAccepted, accepted);
            if (channel == ArchiveChannel.Control)
            {
                while (!stopping.IsCancellationRequested)
                {
                    var request = await Read(stream, limits);
                    await Reply(stream, limits, request, ArchiveMessageKind.HealthResponse,
                        new ArchiveHealthResponse(identity, true, "ready", accepted.Capabilities));
                }
            }
            else
            {
                var a = await Read(stream, limits); FirstReceived.TrySetResult();
                var b = await Read(stream, limits); SecondReceived.TrySetResult();
                await ReleaseReplies.Task.WaitAsync(stopping.Token);
                await ReplyCold(stream, limits, b); await ReplyCold(stream, limits, a);
                var c = await Read(stream, limits); await ReplyCold(stream, limits, c);
                await Task.Delay(Timeout.Infinite, stopping.Token);
            }
        }
        private async Task ReplyCold(Stream stream, ArchiveProtocolLimits limits, ArchiveEnvelope envelope)
        {
            Require(envelope.Kind == ArchiveMessageKind.ColdRead, "Archive fixture expected a fixed cold request.");
            var call = ArchiveJson.Deserialize<ArchivePersistenceCall>(envelope.Payload);
            ArchivePersistenceCallIdentity.Validate(call, envelope.GameInstanceId);
            await Reply(stream, limits, envelope, ArchiveMessageKind.RpcResult,
                new ArchivePersistenceResult(call.Kind, ArchiveJson.ToElement(new { character = call.CharacterId }))
                { OperationId = call.OperationId, CanonicalPayloadHash = call.CanonicalPayloadHash, Status = ArchivePersistenceCallStatus.Committed });
        }
        private async Task<ArchiveEnvelope> Read(Stream stream, ArchiveProtocolLimits limits)
            => await ArchiveFrameCodec.ReadAsync(stream, limits, stopping.Token)
                ?? throw new IOException("Authenticated Archive fixture closed unexpectedly.");
        private async Task Reply<T>(Stream stream, ArchiveProtocolLimits limits, ArchiveEnvelope request,
            ArchiveMessageKind kind, T value)
            => await ArchiveFrameCodec.WriteAsync(stream, ArchiveEnvelope.Create(kind, request.CorrelationId,
                request.GameInstanceId, request.TransportSessionId, value, identity, request.RecoveryGameInstanceId, limits), limits, stopping.Token);
        public async ValueTask DisposeAsync()
        {
            stopping.Cancel(); control.Stop(); data.Stop(); controlSocket?.Dispose(); dataSocket?.Dispose();
            try { await Task.WhenAll(controlWork, dataWork).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException) { }
            finally { stopping.Dispose(); }
        }
    }

    private static void CanonicalBoundaries()
    {
        using var exact = JsonDocument.Parse("{\"z\":[1000,-0,18446744073709551615,1.2500,1e3,-0.0,1e-3],\"a\":true}");
        Require(Encoding.UTF8.GetString(ArchiveJson.Canonicalize(exact.RootElement))
            == "{\"a\":true,\"z\":[1000,0,18446744073709551615,1.25,1000,0,0.001]}",
            "Single-pass canonical encoding changed exact IDs, ordering or decimal/exponent normalization.");
        Invalid("{\"x\":0,\"x\":1}");
        Invalid("\"\\uD800\"");
        Invalid("[[[0]]]", new(MaximumJsonDepth: 2));
        Invalid("[0,1]", new(MaximumArrayLength: 1));
        Invalid("{\"x\":0,\"y\":1}", new(MaximumObjectProperties: 1));
        Invalid("[" + string.Join(",", Enumerable.Repeat("0", 16)) + "]", new(MaximumJsonNodes: 16));
        Invalid("\"" + new string('x', 129) + "\"", new(MaximumStringBytes: 128));
        Invalid("123456789012345678901234567890123", new(MaximumNumberCharacters: 32));
        Invalid("1e33", new(MaximumAbsoluteNumberExponent: 32));

        static void Invalid(string json, ArchiveProtocolLimits? limits = null)
        {
            using var parsed = JsonDocument.Parse(json);
            try { ArchiveJson.Canonicalize(parsed.RootElement, limits); }
            catch (ArchiveProtocolException error) when (error.Code == ArchiveFailureCode.InvalidRequest) { return; }
            throw new InvalidOperationException("Canonical encoding bypassed an existing wire validation boundary.");
        }
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
