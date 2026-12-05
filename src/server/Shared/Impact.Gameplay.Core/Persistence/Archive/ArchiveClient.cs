using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

public sealed record ArchiveClientOptions(string Host, int ControlPort, int DataPort, Guid GameInstanceId,
    string GameBuild, int RequiredSchemaRevision = 0, string? CatalogSha256 = null,
    string? ResourceIndexSha256 = null, string? PolicyVersion = null, int MaxControlFrameBytes = 65536,
    int MaxDataFrameBytes = 1048576, int MaximumInFlight = 512, long MaximumPendingBytes = 134217728,
    int ConnectTimeoutMilliseconds = 5000, int RequestTimeoutMilliseconds = 30000,
    int WriteTimeoutMilliseconds = 10000, int ShutdownTimeoutMilliseconds = 10000)
{
    public Guid DeploymentId { get; init; }
    public int ReservedControlRequests { get; init; } = 64;
    public long ReservedControlBytes { get; init; } = 4L * 1024 * 1024;
    internal void Validate()
    {
        if (!(Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || IPAddress.TryParse(Host, out var address) && IPAddress.IsLoopback(address))
            || ControlPort is < 1 or > 65535 || DataPort is < 1 or > 65535 || DataPort == ControlPort
            || GameInstanceId == Guid.Empty || DeploymentId == Guid.Empty || string.IsNullOrWhiteSpace(GameBuild) || GameBuild.Length > 128
            || MaximumInFlight is < 1 or > 4096 || MaximumPendingBytes is < 1024 or > 512L * 1024 * 1024
            || ReservedControlRequests is < 1 or > 4096 || ReservedControlBytes is < 1024 or > 64L * 1024 * 1024
            || ConnectTimeoutMilliseconds is < 100 or > 60000 || RequestTimeoutMilliseconds is < 100 or > 300000
            || WriteTimeoutMilliseconds is < 100 or > 60000 || ShutdownTimeoutMilliseconds is < 100 or > 60000)
            throw new ArgumentOutOfRangeException(nameof(ArchiveClientOptions));
        new ArchiveProtocolLimits(MaximumFrameBytes: MaxControlFrameBytes).Validate();
        new ArchiveProtocolLimits(MaximumFrameBytes: MaxDataFrameBytes).Validate();
    }
}

public sealed class ArchiveRemoteFailureException(ArchiveFailure failure) : IOException(failure.Diagnostic)
{
    public ArchiveFailureCode Code { get; } = failure.Code;
}
public sealed class ArchiveTransportUnavailableException(string message, bool mayHaveExecuted, Exception? inner = null)
    : IOException(message, inner)
{
    public bool MayHaveExecuted { get; } = mayHaveExecuted;
}

// Native v2 authenticates the exact responding Archive process instance. It
// does not advertise a five-service DeploymentId; callers must not invent one.
public sealed record ArchiveVerifiedResponse<T>(T Response, Guid ArchiveInstanceId);

public sealed class ArchiveClient : IAsyncDisposable
{
    private sealed class Pending(Connection connection, ArchiveEnvelope request, ArchiveMessageKind expected, int bytes, long deadline)
    {
        public Connection Connection { get; } = connection;
        public ArchiveEnvelope Request { get; } = request;
        public ArchiveMessageKind Expected { get; } = expected;
        public int Bytes { get; } = bytes;
        public long Deadline { get; } = deadline;
        public int Started;
        public TaskCompletionSource<ArchiveEnvelope> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private readonly ArchiveClientOptions options;
    private readonly byte[] key;
    private readonly ConcurrentDictionary<Guid, Pending> pending = new();
    private readonly object budgetGate = new();
    private readonly SemaphoreSlim connecting = new(1, 1);
    private readonly SemaphoreSlim serializing = new(2, 2);
    private readonly SemaphoreSlim controlSerializing = new(2, 2);
    private readonly CancellationTokenSource stopping = new();
    private readonly Task maintenance;
    private readonly Task heartbeat;
    private Connection? control;
    private Connection? data;
    private long retainedBytes;
    private long retainedDataBytes;
    private int dataRequests;
    private int disposed;

    public ArchiveClient(ArchiveClientOptions options, ReadOnlyMemory<byte> authenticationKey)
    {
        options.Validate();
        if (authenticationKey.Length is < 32 or > 128) throw new ArgumentOutOfRangeException(nameof(authenticationKey));
        this.options = options; key = authenticationKey.ToArray();
        maintenance = MaintainAsync(); heartbeat = HeartbeatAsync();
    }

    public Guid GameInstanceId => options.GameInstanceId;
    public ArchiveHelloAccepted? State => Volatile.Read(ref control)?.Accepted;
    public int PendingRequests => pending.Count;

    public async Task<ArchiveHelloAccepted> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var first = await GetConnectionAsync(ArchiveChannel.Control, cancellationToken).ConfigureAwait(false);
        var second = await GetConnectionAsync(ArchiveChannel.Data, cancellationToken).ConfigureAwait(false);
        if (first.Accepted.ArchiveInstanceId != second.Accepted.ArchiveInstanceId)
            throw new ArchiveTransportUnavailableException("Archive control and data are different process generations.", false);
        return first.Accepted;
    }

    public async Task<TResponse> CallAsync<TRequest, TResponse>(ArchiveMessageKind kind, TRequest request,
        ArchiveMessageKind expectedResponse, ArchiveOwnerIdentity? routingOwner = null,
        CancellationToken cancellationToken = default)
        => (await CallVerifiedAsync<TRequest, TResponse>(kind, request, expectedResponse, routingOwner,
            cancellationToken).ConfigureAwait(false)).Response;

    public async Task<ArchiveVerifiedResponse<TResponse>> CallVerifiedAsync<TRequest, TResponse>(ArchiveMessageKind kind, TRequest request,
        ArchiveMessageKind expectedResponse, ArchiveOwnerIdentity? routingOwner = null,
        CancellationToken cancellationToken = default)
    {
        if (CharacterAssetCoordinator.MemoryOperation || SceneMemoryProfileCommit.IsActive)
            throw new InvalidOperationException("Archive I/O cannot run within a character/scene memory commit.");
        if (kind is not (ArchiveMessageKind.ColdRead or ArchiveMessageKind.TypedOperation or ArchiveMessageKind.SubmitBatch
            or ArchiveMessageKind.ResolveReceipt or ArchiveMessageKind.OwnerRequest or ArchiveMessageKind.ConfirmReceipt
            or ArchiveMessageKind.HealthRequest)) throw new ArgumentOutOfRangeException(nameof(kind));
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        var typedControl = kind == ArchiveMessageKind.TypedOperation
            && request is ArchiveBusinessCall { Mode: ArchiveBusinessCallMode.Resolve or ArchiveBusinessCallMode.Confirm }
            || kind == ArchiveMessageKind.ColdRead
            && request is ArchivePersistenceCall fixedCall && ArchivePersistenceCallIdentity.UsesCompletionReserve(fixedCall);
        var channel = !typedControl && kind is (ArchiveMessageKind.ColdRead or ArchiveMessageKind.TypedOperation or ArchiveMessageKind.SubmitBatch)
            ? ArchiveChannel.Data : ArchiveChannel.Control;
        var connection = await GetConnectionAsync(channel, cancellationToken).ConfigureAwait(false);
        if (!connection.PersistenceReady && kind != ArchiveMessageKind.HealthRequest)
            throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.NotReady, connection.Accepted.ReadinessReason));
        var capability = kind switch
        {
            ArchiveMessageKind.SubmitBatch => ArchiveCapability.SaveBatch,
            ArchiveMessageKind.ResolveReceipt => ArchiveCapability.ResolveReceipt,
            ArchiveMessageKind.OwnerRequest => ArchiveCapability.OwnerLifecycle,
            ArchiveMessageKind.ConfirmReceipt => ArchiveCapability.ConfirmReceipts,
            ArchiveMessageKind.ColdRead => ArchiveCapability.ColdReads,
            ArchiveMessageKind.TypedOperation => ArchiveCapability.TypedOperations,
            _ => ArchiveCapability.Health
        };
        if (!connection.Accepted.Capabilities.Contains(capability))
            throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.Unsupported, "Archive does not advertise the required operation capability."));
        var serializer = channel == ArchiveChannel.Control ? controlSerializing : serializing;
        await serializer.WaitAsync(cancellationToken).ConfigureAwait(false);
        ArchiveEnvelope envelope; ArchiveFrozenMessage frozen;
        try
        {
            var payload = ArchiveJson.ToElement(request, connection.Limits);
            var hasProducer = payload.TryGetProperty("producerGameInstanceId", out var producer)
                || payload.TryGetProperty("identity", out var identity) && identity.TryGetProperty("producerGameInstanceId", out producer);
            var recovery = hasProducer && producer.GetGuid() != options.GameInstanceId ? options.GameInstanceId : (Guid?)null;
            envelope = new(ArchiveProtocol.CurrentVersion, kind, Guid.NewGuid(), options.GameInstanceId, connection.Session, payload)
            { ArchiveInstanceId = connection.Accepted.ArchiveInstanceId, RecoveryGameInstanceId = recovery };
            frozen = new(envelope, connection.Limits);
            if (frozen.FrameCount > 1 && !connection.Accepted.Capabilities.Contains(ArchiveCapability.ChunkedPayloads))
                throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.Unsupported, "Archive does not advertise complete-payload chunking."));
        }
        finally { serializer.Release(); }
        // Account for canonical bytes, the owned JSON value and decode/response
        // metadata; admission stays bounded while the original completion is retained.
        var reservation = checked(frozen.PayloadBytes * 3 + 4096);
        var operation = new Pending(connection, envelope, expectedResponse, reservation,
            Environment.TickCount64 + options.RequestTimeoutMilliseconds);
        lock (budgetGate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pending.Count >= options.MaximumInFlight || reservation > options.MaximumPendingBytes - retainedBytes)
                throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.Busy, "Archive client has no bounded completion capacity."));
            if (channel == ArchiveChannel.Data)
            {
                var reservedRequests = Math.Min(options.ReservedControlRequests, options.MaximumInFlight / 8);
                var reservedBytes = Math.Min(options.ReservedControlBytes, options.MaximumPendingBytes / 8);
                if (dataRequests >= options.MaximumInFlight - reservedRequests
                    || reservation > options.MaximumPendingBytes - reservedBytes - retainedDataBytes)
                    throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.Busy, "Archive data admission preserves receipt and owner control capacity."));
            }
            if (!pending.TryAdd(envelope.CorrelationId, operation)) throw new InvalidOperationException("Archive correlation collision.");
            if (channel == ArchiveChannel.Data) { dataRequests++; retainedDataBytes += reservation; }
            retainedBytes += reservation;
        }
        var route = routingOwner is null ? RoutingOwner(payload: envelope.Payload, kind)
            : $"character:{routingOwner.AccountId}:{routingOwner.CharacterId}";
        if (!connection.Output.TryEnqueue(frozen, route,
                () => Interlocked.Exchange(ref operation.Started, 1), error => Fail(envelope.CorrelationId, operation, error)))
            Fail(envelope.CorrelationId, operation, new ArchiveTransportUnavailableException("Archive output admission is full.", false));
        // Once admitted, a caller/socket cancellation cannot discard the original
        // completion. Deadline/link failure is Unknown, never a durable rejection.
        var response = await operation.Completion.Task.ConfigureAwait(false);
        return new(ArchiveJson.Deserialize<TResponse>(response.Payload, connection.Limits), connection.Accepted.ArchiveInstanceId);
    }

    private async Task<Connection> GetConnectionAsync(ArchiveChannel channel, CancellationToken token)
    {
        var existing = channel == ArchiveChannel.Control ? Volatile.Read(ref control) : Volatile.Read(ref data);
        if (existing is { IsClosed: false }) return existing;
        await connecting.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            existing = channel == ArchiveChannel.Control ? control : data;
            if (existing is { IsClosed: false }) return existing;
            if (existing is not null) await existing.DisposeAsync().ConfigureAwait(false);
            var connected = await Connection.OpenAsync(this, channel, token).ConfigureAwait(false);
            var other = channel == ArchiveChannel.Control ? data : control;
            if (other is { IsClosed: false } && other.Accepted.ArchiveInstanceId != connected.Accepted.ArchiveInstanceId)
                other.Abort(new IOException("Archive process generation changed; resolve retained operation roots."));
            if (channel == ArchiveChannel.Control) Volatile.Write(ref control, connected); else Volatile.Write(ref data, connected);
            connected.Start();
            return connected;
        }
        finally { connecting.Release(); }
    }

    private void Receive(Connection connection, ArchiveEnvelope envelope)
    {
        if (!pending.TryGetValue(envelope.CorrelationId, out var operation)) return;
        if (!ReferenceEquals(operation.Connection, connection) || envelope.GameInstanceId != options.GameInstanceId
            || envelope.TransportSessionId != connection.Session || envelope.ArchiveInstanceId != connection.Accepted.ArchiveInstanceId
            || envelope.RecoveryGameInstanceId != operation.Request.RecoveryGameInstanceId)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive completion transport identity differs.");
        if (envelope.Kind == ArchiveMessageKind.Failure)
        {
            Fail(envelope.CorrelationId, operation, new ArchiveRemoteFailureException(
                ArchiveJson.Deserialize<ArchiveFailure>(envelope.Payload, connection.Limits)));
            return;
        }
        if (envelope.Kind != operation.Expected)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive completion message type differs.");
        RequireSameRoot(operation.Request.Payload, envelope.Payload);
        if (envelope.Kind == ArchiveMessageKind.HealthResponse)
            connection.SetHealth(ArchiveJson.Deserialize<ArchiveHealthResponse>(envelope.Payload, connection.Limits));
        if (Remove(envelope.CorrelationId, operation)) operation.Completion.TrySetResult(envelope);
    }

    private static void RequireSameRoot(JsonElement request, JsonElement response)
    {
        foreach (var field in new[] { "identity", "canonicalPayloadHash", "operationId", "operation" })
            if (request.TryGetProperty(field, out var original)
                && (!response.TryGetProperty(field, out var result)
                    || !ArchiveJson.Canonicalize(original).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(result))))
                throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Archive completion changed its original stable root.");
    }
    private bool Remove(Guid id, Pending operation)
    {
        lock (budgetGate)
        {
            if (!((ICollection<KeyValuePair<Guid, Pending>>)pending).Remove(new(id, operation))) return false;
            retainedBytes -= operation.Bytes;
            if (operation.Connection.Channel == ArchiveChannel.Data) { dataRequests--; retainedDataBytes -= operation.Bytes; }
            return true;
        }
    }
    private void Fail(Guid id, Pending operation, Exception error)
    {
        if (Remove(id, operation)) operation.Completion.TrySetException(error is ArchiveRemoteFailureException
            or ArchiveTransportUnavailableException ? error : new ArchiveTransportUnavailableException(
                "Archive transport lost its completion; retain the original operation ID and hash.",
                Volatile.Read(ref operation.Started) != 0, error));
    }
    private void ConnectionFailed(Connection connection, Exception error)
    {
        foreach (var entry in pending.Where(pair => ReferenceEquals(pair.Value.Connection, connection)))
            Fail(entry.Key, entry.Value, error);
    }
    private async Task MaintainAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(stopping.Token).ConfigureAwait(false))
                foreach (var operation in pending.Values.Where(value => value.Deadline <= Environment.TickCount64))
                    // An expired response observation is not a broken framed
                    // connection. Its accepted output remains owned by the
                    // outbox; late completion is ignored by correlation, while
                    // unrelated roles keep their own response windows.
                    Fail(operation.Request.CorrelationId, operation, new ArchiveTransportUnavailableException(
                        "Archive completion deadline elapsed; original roots require receipt resolution.", true));
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }
    private async Task HeartbeatAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stopping.Token).ConfigureAwait(false))
            {
                if (Volatile.Read(ref control) is not { IsClosed: false }) continue;
                try { _ = await CallAsync<ArchiveHealthRequest, ArchiveHealthResponse>(ArchiveMessageKind.HealthRequest,
                    new(), ArchiveMessageKind.HealthResponse, cancellationToken: stopping.Token).ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException) { }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }
    private static string RoutingOwner(JsonElement payload, ArchiveMessageKind kind)
    {
        if (payload.TryGetProperty("identity", out var identity) && identity.TryGetProperty("owner", out var owner))
            return $"character:{owner.GetProperty("accountId").GetInt64()}:{owner.GetProperty("characterId").GetInt64()}";
        if (payload.TryGetProperty("owner", out owner))
            return $"character:{owner.GetProperty("accountId").GetInt64()}:{owner.GetProperty("characterId").GetInt64()}";
        if (payload.TryGetProperty("participants", out var participants) && participants.GetArrayLength() != 0)
            return $"character:{participants[0].GetProperty("accountId").GetInt64()}:{participants[0].GetProperty("characterId").GetInt64()}";
        if (payload.TryGetProperty("arguments", out var arguments)
            && arguments.TryGetProperty("accountId", out var account) && arguments.TryGetProperty("characterId", out var character))
            return $"character:{account.GetInt64()}:{character.GetInt64()}";
        return $"service:{kind}";
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stopping.Cancel();
        await connecting.WaitAsync().ConfigureAwait(false);
        connecting.Release();
        control?.Abort(new IOException("Game Archive client stopped; unresolved completions retain their roots."));
        data?.Abort(new IOException("Game Archive client stopped; unresolved completions retain their roots."));
        if (control is not null) await control.DisposeAsync().ConfigureAwait(false);
        if (data is not null) await data.DisposeAsync().ConfigureAwait(false);
        try { await Task.WhenAll(maintenance, heartbeat).WaitAsync(TimeSpan.FromMilliseconds(options.ShutdownTimeoutMilliseconds)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        CryptographicOperations.ZeroMemory(key);
    }

    private sealed class Connection : IAsyncDisposable
    {
        private readonly ArchiveClient owner;
        private readonly TcpClient socket;
        private readonly NetworkStream stream;
        private readonly CancellationTokenSource stopping = new();
        private readonly ArchivePayloadReassembler assembly = new();
        private Task? reading;
        private int closed;
        private ArchiveHealthResponse? health;
        public Guid Session { get; }
        public ArchiveChannel Channel { get; }
        public ArchiveHelloAccepted Accepted { get; }
        public ArchiveProtocolLimits Limits { get; }
        public ArchiveTransportOutbox Output { get; }
        public bool IsClosed => Volatile.Read(ref closed) != 0;
        public bool PersistenceReady => Volatile.Read(ref health)?.PersistenceReady ?? Accepted.PersistenceReady;
        public void SetHealth(ArchiveHealthResponse value) => Volatile.Write(ref health, value);
        private Connection(ArchiveClient owner, TcpClient socket, ArchiveChannel channel, Guid session, ArchiveHelloAccepted accepted,
            ArchiveProtocolLimits limits)
        {
            this.owner = owner; this.socket = socket; stream = socket.GetStream();
            Channel = channel; Session = session; Accepted = accepted; Limits = limits;
            Output = new(limits, (envelope, token) => ArchiveFrameCodec.WriteAsync(stream, envelope, limits, token).AsTask(),
                Abort, owner.options.MaximumInFlight, owner.options.MaximumPendingBytes, owner.options.WriteTimeoutMilliseconds);
        }
        public static async Task<Connection> OpenAsync(ArchiveClient owner, ArchiveChannel channel, CancellationToken token)
        {
            var socket = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, owner.stopping.Token);
            timeout.CancelAfter(owner.options.ConnectTimeoutMilliseconds);
            try
            {
                await socket.ConnectAsync(owner.options.Host, channel == ArchiveChannel.Control
                    ? owner.options.ControlPort : owner.options.DataPort, timeout.Token).ConfigureAwait(false);
                socket.NoDelay = true;
                var stream = socket.GetStream(); var session = Guid.NewGuid(); var correlation = Guid.NewGuid();
                var limits = new ArchiveProtocolLimits(MaximumFrameBytes: channel == ArchiveChannel.Control
                    ? owner.options.MaxControlFrameBytes : owner.options.MaxDataFrameBytes);
                var hello = new ArchiveHello(owner.options.GameBuild, channel, [ArchiveProtocol.CurrentVersion],
                    owner.options.RequiredSchemaRevision, owner.options.CatalogSha256, owner.options.ResourceIndexSha256, owner.options.PolicyVersion)
                { DeploymentId = owner.options.DeploymentId };
                await ArchiveFrameCodec.WriteAsync(stream, ArchiveEnvelope.Create(ArchiveMessageKind.Hello, correlation,
                    owner.options.GameInstanceId, session, hello, limits: limits), limits, timeout.Token).ConfigureAwait(false);
                var challengeEnvelope = await ReadHandshake(stream, limits, timeout.Token).ConfigureAwait(false);
                var challenge = ArchiveJson.Deserialize<ArchiveHelloChallenge>(challengeEnvelope.Payload, limits);
                RequireHandshakeIdentity(challengeEnvelope, correlation, owner.options.GameInstanceId, session);
                if (challengeEnvelope.Kind != ArchiveMessageKind.HelloChallenge || challenge.ExpiresUtcMilliseconds <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                    throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "Archive challenge expired or has an invalid type.");
                var proof = new ArchiveHelloProof(ArchiveAuthentication.CreateProof(hello, challenge, owner.options.GameInstanceId, session, owner.key));
                await ArchiveFrameCodec.WriteAsync(stream, ArchiveEnvelope.Create(ArchiveMessageKind.HelloProof, correlation,
                    owner.options.GameInstanceId, session, proof, challenge.ArchiveInstanceId, limits: limits), limits, timeout.Token).ConfigureAwait(false);
                var acceptedEnvelope = await ReadHandshake(stream, limits, timeout.Token).ConfigureAwait(false);
                RequireHandshakeIdentity(acceptedEnvelope, correlation, owner.options.GameInstanceId, session);
                var accepted = ArchiveJson.Deserialize<ArchiveHelloAccepted>(acceptedEnvelope.Payload, limits);
                if (acceptedEnvelope.Kind != ArchiveMessageKind.HelloAccepted || accepted.ArchiveInstanceId != challenge.ArchiveInstanceId
                    || !ArchiveAuthentication.VerifyServiceProof(hello, challenge, accepted, owner.options.GameInstanceId, session, owner.key))
                    throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "Archive did not prove its service identity.");
                return new(owner, socket, channel, session, accepted, limits);
            }
            catch { socket.Dispose(); throw; }
        }
        private static async Task<ArchiveEnvelope> ReadHandshake(Stream stream, ArchiveProtocolLimits limits, CancellationToken token)
        {
            var envelope = await ArchiveFrameCodec.ReadAsync(stream, limits, token).ConfigureAwait(false)
                ?? throw new IOException("Archive closed during service handshake.");
            if (envelope.Kind == ArchiveMessageKind.Failure)
                throw new ArchiveRemoteFailureException(ArchiveJson.Deserialize<ArchiveFailure>(envelope.Payload, limits));
            return envelope;
        }
        private static void RequireHandshakeIdentity(ArchiveEnvelope envelope, Guid correlation, Guid game, Guid session)
        {
            if (envelope.CorrelationId != correlation || envelope.GameInstanceId != game || envelope.TransportSessionId != session)
                throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "Archive handshake identity changed.");
        }
        public void Start() => reading = ReadAsync();
        private async Task ReadAsync()
        {
            try
            {
                while (true)
                {
                    var frame = await ArchiveFrameCodec.ReadAsync(stream, Limits, stopping.Token).ConfigureAwait(false)
                        ?? throw new IOException("Archive service disconnected.");
                    if (frame.GameInstanceId != owner.options.GameInstanceId || frame.TransportSessionId != Session
                        || frame.ArchiveInstanceId != Accepted.ArchiveInstanceId)
                        throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "Archive frame does not belong to its authenticated session.");
                    var complete = assembly.Accept(frame, Limits);
                    if (complete is not null) owner.Receive(this, complete);
                }
            }
            catch (Exception error) { Abort(error); }
            finally { assembly.Dispose(); }
        }
        public void Abort(Exception error)
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            stopping.Cancel(); Output.Abort(error); socket.Dispose(); owner.ConnectionFailed(this, error);
        }
        public async ValueTask DisposeAsync()
        {
            Abort(new IOException("Archive session retired.")); await Output.DisposeAsync().ConfigureAwait(false);
            if (reading is not null)
                try { await reading.WaitAsync(TimeSpan.FromMilliseconds(owner.options.ShutdownTimeoutMilliseconds)).ConfigureAwait(false); }
                catch (TimeoutException) { }
        }
    }
}
