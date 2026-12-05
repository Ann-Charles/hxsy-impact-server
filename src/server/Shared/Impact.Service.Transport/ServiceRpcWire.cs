using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

internal enum RpcWireKind { Hello = 1, Challenge = 2, Proof = 3, Accepted = 4, Request = 5, Response = 6, Confirm = 7 }
internal sealed record RpcPacket(RpcWireKind Kind, JsonElement Payload);
internal readonly record struct RpcReadMeasurements(RpcPacket Packet, int FrameBytes,
    double ReadWaitMilliseconds, double DecodeMilliseconds);
internal readonly record struct RpcVerificationMeasurements(double DecodeMilliseconds,
    double HashMilliseconds, double ProofMilliseconds);
internal sealed record RpcHello(int Version, ServiceInstanceIdentity Source, string SourceBuildHash, ServiceKind ExpectedKind,
    Guid ExpectedDeploymentId, Guid? ExpectedInstanceId, Guid SessionId, string Nonce, int MaximumFrameBytes);
internal sealed record RpcChallenge(int Version, ServiceInstanceIdentity Target, string TargetBuildHash, string Nonce, int MaximumFrameBytes);
internal sealed record RpcProof(string Proof);
internal sealed record RpcAccepted(ServiceInstanceIdentity Target, string Proof);
internal sealed record RpcAuthenticated(Guid SessionId, long Sequence, Guid CorrelationId,
    ServiceInstanceIdentity Source, ServiceInstanceIdentity Target, string PayloadHash, JsonElement Payload, string Proof);
internal sealed record RpcCall(Guid RequestId, ServiceRpcOperation Operation, JsonElement Arguments, string CallHash)
{
    [JsonIgnore] internal ArchiveJson.FrozenValue? FrozenArguments { get; init; }
}
internal sealed record RpcResponse(Guid RequestId, string CallHash, JsonElement Value, bool Accepted, string? Failure)
{
    [JsonIgnore] internal ArchiveJson.FrozenValue? FrozenValue { get; init; }
}
internal sealed record RpcConfirm(Guid RequestId, string CallHash);

internal static class ServiceRpcWire
{
    public const int Version = 2;
    public static JsonElement Null { get; } = JsonSerializer.SerializeToElement((object?)null);
    public static ArchiveProtocolLimits Limits(int bytes)
    {
        Require(bytes is >= 65536 and <= 8 * 1024 * 1024, "Service RPC frame budget is invalid.");
        return new(bytes, bytes, 32, 262144, 16384, 128, Math.Min(bytes, 2 * 1024 * 1024), 128, 2048);
    }
    public static void Require(bool condition, string message)
    { if (!condition) throw new ServiceRpcException(message); }
    public static string Hash(JsonElement value, ArchiveProtocolLimits limits)
        => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(value, limits))).ToLowerInvariant();
    public static string CallHash(RpcCall call, ServiceInstanceIdentity source, ServiceInstanceIdentity target, ArchiveProtocolLimits limits)
        => ArchiveJson.ComposeObject(limits,
            ("domain", ArchiveJson.Freeze("impact.service.rpc.call.v1", limits)),
            ("version", ArchiveJson.Freeze(Version, limits)), ("source", ArchiveJson.Freeze(source, limits)),
            ("target", ArchiveJson.Freeze(target, limits)), ("requestId", ArchiveJson.Freeze(call.RequestId, limits)),
            ("operation", ArchiveJson.Freeze(call.Operation, limits)),
            ("arguments", call.FrozenArguments ?? ArchiveJson.FreezeElement(call.Arguments, limits))).Sha256;
    public static T Decode<T>(JsonElement value, ArchiveProtocolLimits limits)
        => Decode<T>(ArchiveJson.FreezeElement(value, limits));
    internal static T Decode<T>(ArchiveJson.FrozenValue frozen)
    {
        var value = frozen.Element;
        Require(value.ValueKind == JsonValueKind.Object, "Service RPC requires a declared object.");
        string[] fields = typeof(T) switch
        {
            var type when type == typeof(RpcPacket) => ["kind", "payload"],
            var type when type == typeof(RpcHello) => ["version", "source", "sourceBuildHash", "expectedKind", "expectedDeploymentId", "expectedInstanceId", "sessionId", "nonce", "maximumFrameBytes"],
            var type when type == typeof(RpcChallenge) => ["version", "target", "targetBuildHash", "nonce", "maximumFrameBytes"],
            var type when type == typeof(RpcProof) => ["proof"],
            var type when type == typeof(RpcAccepted) => ["target", "proof"],
            var type when type == typeof(RpcAuthenticated) => ["sessionId", "sequence", "correlationId", "source", "target", "payloadHash", "payload", "proof"],
            var type when type == typeof(RpcCall) => ["requestId", "operation", "arguments", "callHash"],
            var type when type == typeof(RpcResponse) => ["requestId", "callHash", "value", "accepted", "failure"],
            var type when type == typeof(RpcConfirm) => ["requestId", "callHash"],
            _ => throw new ServiceRpcException("Service RPC wire decoder requires its closed message registry.")
        };
        foreach (var field in fields) Require(value.TryGetProperty(field, out _), "A required service RPC wire field is missing.");
        foreach (var property in value.EnumerateObject())
            Require(Array.IndexOf(fields, property.Name) >= 0, "An undeclared service RPC wire field was supplied.");
        // The payload-bearing closed wrappers must not deserialize their entire
        // JsonElement again at every layer. The factory already validated the
        // whole owned tree; decode only the small declared metadata and retain
        // the exact immutable payload subtree. DTO required/unmapped/enum/number
        // checks remain in force, including nested source/target identities.
        U Field<U>(string name) => frozen.Property(name).DeserializeValue<U>();
        object decoded = typeof(T) switch
        {
            var type when type == typeof(RpcPacket) => new RpcPacket(Field<RpcWireKind>("kind"), value.GetProperty("payload")),
            var type when type == typeof(RpcAuthenticated) => new RpcAuthenticated(Field<Guid>("sessionId"), Field<long>("sequence"),
                Field<Guid>("correlationId"), Field<ServiceInstanceIdentity>("source"), Field<ServiceInstanceIdentity>("target"),
                Field<string>("payloadHash"), value.GetProperty("payload"), Field<string>("proof")),
            var type when type == typeof(RpcCall) => new RpcCall(Field<Guid>("requestId"), Field<ServiceRpcOperation>("operation"),
                value.GetProperty("arguments"), Field<string>("callHash")),
            var type when type == typeof(RpcResponse) => new RpcResponse(Field<Guid>("requestId"), Field<string>("callHash"),
                value.GetProperty("value"), Field<bool>("accepted"),
                value.GetProperty("failure").ValueKind == JsonValueKind.Null ? null : Field<string>("failure")),
            _ => frozen.DeserializeValue<T>()!
        };
        return (T)decoded;
    }
    public static async Task<RpcPacket> ReadAsync(Stream stream, ArchiveProtocolLimits limits, CancellationToken token)
        => (await ReadMeasuredAsync(stream, limits, token).ConfigureAwait(false)).Packet;
    internal static async Task<RpcReadMeasurements> ReadMeasuredAsync(Stream stream, ArchiveProtocolLimits limits, CancellationToken token)
    {
        var started = ServicePerformanceDiagnostics.Timestamp();
        var bytes = await LengthPrefixedFrameCodec.ReadAsync(stream, limits.MaximumFrameBytes, token).ConfigureAwait(false)
            ?? throw new ServiceRpcException("Service RPC peer closed its connection.");
        var readMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        var decodeStarted = ServicePerformanceDiagnostics.Timestamp();
        var packet = Decode<RpcPacket>(ArchiveJson.ParseFrozen(bytes, limits));
        Require(Enum.IsDefined(packet.Kind) && packet.Payload.ValueKind == JsonValueKind.Object, "Unknown service RPC wire phase.");
        return new(packet, bytes.Length, readMs, ServicePerformanceDiagnostics.ElapsedMilliseconds(decodeStarted));
    }
    public static Task WriteAsync<T>(Stream stream, RpcWireKind kind, T value, ArchiveProtocolLimits limits, CancellationToken token)
        => LengthPrefixedFrameCodec.WriteAsync(stream, Encode(kind, value, limits), limits.MaximumFrameBytes, token).AsTask();
    internal static byte[] Encode<T>(RpcWireKind kind, T value, ArchiveProtocolLimits limits)
        => Encode(kind, ArchiveJson.Freeze(value, limits), limits);
    internal static byte[] Encode(RpcWireKind kind, ArchiveJson.FrozenValue value, ArchiveProtocolLimits limits)
        => ArchiveJson.ComposeObject(limits, ("kind", ArchiveJson.Freeze(kind, limits)), ("payload", value)).CopyEncodedBytes();

    internal static ArchiveJson.FrozenValue FreezePayload<T>(T value, ArchiveProtocolLimits limits)
        => value switch
        {
            RpcCall call => ArchiveJson.ComposeObject(limits,
                ("requestId", ArchiveJson.Freeze(call.RequestId, limits)), ("operation", ArchiveJson.Freeze(call.Operation, limits)),
                ("arguments", call.FrozenArguments ?? ArchiveJson.FreezeElement(call.Arguments, limits)),
                ("callHash", ArchiveJson.Freeze(call.CallHash, limits))),
            RpcResponse response => ArchiveJson.ComposeObject(limits,
                ("requestId", ArchiveJson.Freeze(response.RequestId, limits)), ("callHash", ArchiveJson.Freeze(response.CallHash, limits)),
                ("value", response.FrozenValue ?? ArchiveJson.FreezeElement(response.Value, limits)),
                ("accepted", ArchiveJson.Freeze(response.Accepted, limits)), ("failure", ArchiveJson.Freeze(response.Failure, limits))),
            _ => ArchiveJson.Freeze(value, limits)
        };
    public static byte[] AuthenticationContext(string domain, RpcHello hello, RpcChallenge challenge,
        ArchiveProtocolLimits limits) => ArchiveJson.Freeze(new { Domain = domain, Hello = hello, Challenge = challenge }, limits).CopyCanonicalBytes();
    public static string Binding(RpcHello hello, RpcChallenge challenge, ArchiveProtocolLimits limits)
        => Convert.ToHexString(SHA256.HashData(AuthenticationContext("impact.service.rpc.binding.v1", hello, challenge, limits))).ToLowerInvariant();
    public static RpcAuthenticated Sign(RpcWireKind kind, Guid session, long sequence, Guid correlation,
        ServiceInstanceIdentity source, ServiceInstanceIdentity target, JsonElement payload, string binding,
        byte[] key, ArchiveProtocolLimits limits, string frozenPayloadHash)
    {
        // RpcOutput computes this from its frozen JsonElement before admission.
        // The unique writer still assigns/authenticates the actual wire
        // sequence and the receiver independently hashes and verifies the body.
        var value = new RpcAuthenticated(session, sequence, correlation, source, target, frozenPayloadHash, payload, "");
        return value with { Proof = TransportMessageAuthentication.CreateProof(Context(kind, value, binding, limits), key) };
    }
    internal static ArchiveJson.FrozenValue Sign(RpcWireKind kind, Guid session, long sequence, Guid correlation,
        ServiceInstanceIdentity source, ServiceInstanceIdentity target, ArchiveJson.FrozenValue payload, string binding,
        byte[] key, ArchiveProtocolLimits limits)
    {
        // Only metadata is new at the unique writer. The immutable body/hash
        // are copied into closed wrappers without another DTO serialization.
        var metadata = new RpcAuthenticated(session, sequence, correlation, source, target, payload.Sha256, Null, "");
        var proof = TransportMessageAuthentication.CreateProof(Context(kind, metadata, binding, limits), key);
        return ArchiveJson.ComposeObject(limits,
            ("sessionId", ArchiveJson.Freeze(session, limits)), ("sequence", ArchiveJson.Freeze(sequence, limits)),
            ("correlationId", ArchiveJson.Freeze(correlation, limits)), ("source", ArchiveJson.Freeze(source, limits)),
            ("target", ArchiveJson.Freeze(target, limits)), ("payloadHash", ArchiveJson.Freeze(payload.Sha256, limits)),
            ("payload", payload), ("proof", ArchiveJson.Freeze(proof, limits)));
    }
    private static byte[] Context(RpcWireKind kind, RpcAuthenticated value, string binding, ArchiveProtocolLimits limits)
        // The receiver independently hashes the entire bounded payload before
        // verifying this proof. Authenticate that hash and every routing/replay
        // field once; rebuilding the full payload tree inside HMAC made the
        // unique reader repeat expensive canonicalization for every role.
        => ArchiveJson.Freeze(new { Domain = "impact.service.rpc.message.v2", Version,
            Kind = kind, Binding = binding, value.SessionId, value.Sequence, value.CorrelationId,
            value.Source, value.Target, value.PayloadHash }, limits).CopyCanonicalBytes();
    public static RpcAuthenticated Verify(RpcPacket packet, Guid session, long sequence, ServiceInstanceIdentity source,
        ServiceInstanceIdentity target, string binding, byte[] key, ArchiveProtocolLimits limits,
        out RpcVerificationMeasurements measurements)
    {
        var authenticated = ArchiveJson.FreezeElement(packet.Payload, limits);
        return Verify(packet.Kind, authenticated, authenticated.Property("payload"), session, sequence,
            source, target, binding, key, limits, out measurements);
    }
    internal static RpcAuthenticated Verify(RpcWireKind kind, ArchiveJson.FrozenValue authenticated,
        ArchiveJson.FrozenValue payload, Guid session, long sequence, ServiceInstanceIdentity source,
        ServiceInstanceIdentity target, string binding, byte[] key, ArchiveProtocolLimits limits,
        out RpcVerificationMeasurements measurements)
    {
        measurements = default;
        Require(kind is RpcWireKind.Request or RpcWireKind.Response or RpcWireKind.Confirm, "Unexpected service RPC phase.");
        var started = ServicePerformanceDiagnostics.Timestamp();
        var value = Decode<RpcAuthenticated>(authenticated);
        var decodeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        Require(value.SessionId == session && value.Sequence == sequence && value.Sequence > 0 && value.CorrelationId != Guid.Empty
            && value.Source == source && value.Target == target,
            "Service RPC identity, sequence, content or authentication changed.");
        started = ServicePerformanceDiagnostics.Timestamp();
        Require(value.PayloadHash == payload.Sha256, "Service RPC identity, sequence, content or authentication changed.");
        var hashMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        started = ServicePerformanceDiagnostics.Timestamp();
        Require(TransportMessageAuthentication.VerifyProof(Context(kind, value, binding, limits), key, value.Proof),
            "Service RPC identity, sequence, content or authentication changed.");
        measurements = new(decodeMs, hashMs, ServicePerformanceDiagnostics.ElapsedMilliseconds(started));
        return value;
    }
    public static void ValidateHello(RpcHello hello)
    {
        hello.Source.Validate(); ServiceControlWire.Sha256(hello.SourceBuildHash);
        Require(hello.Version == Version && hello.SessionId != Guid.Empty && Enum.IsDefined(hello.ExpectedKind)
            && hello.ExpectedDeploymentId != Guid.Empty && hello.ExpectedInstanceId != Guid.Empty, "Invalid service RPC identity.");
        ServiceControlWire.Nonce(hello.Nonce); _ = Limits(hello.MaximumFrameBytes);
    }
}

internal sealed class RpcOutput : IFrozenTransportMessage<RpcOutput>, ITransportDiagnosticIdentity
{
    public RpcWireKind Kind { get; }
    public Guid Correlation { get; }
    public ArchiveJson.FrozenValue Payload { get; }
    public string PayloadHash { get; }
    public long PayloadBytes { get; }
    public string DiagnosticOperation => operation?.ToString() ?? Kind.ToString();
    public Guid DiagnosticRequestId { get; }
    private readonly ServiceRpcOperation? operation;
    public RpcOutput(RpcWireKind kind, Guid correlation, JsonElement payload, ArchiveProtocolLimits limits,
        ServiceRpcOperation? operation = null, Guid requestId = default)
        : this(kind, correlation, ArchiveJson.FreezeElement(payload, limits), operation, requestId) { }
    internal RpcOutput(RpcWireKind kind, Guid correlation, ArchiveJson.FrozenValue payload,
        ServiceRpcOperation? operation = null, Guid requestId = default)
    {
        Kind = kind; Correlation = correlation; Payload = payload; this.operation = operation; DiagnosticRequestId = requestId;
        // Both original-spelling wire bytes and canonical/hash bytes remain
        // owned until write. Account for both instead of widening capacity.
        PayloadBytes = checked(payload.CanonicalLength + (long)payload.EncodedLength + 2048);
        PayloadHash = payload.Sha256;
    }
    public int FrameCount => 1;
    public RpcOutput Frame(int index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
}
