using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

internal enum ControlWireKind { Hello = 1, Challenge = 2, Proof = 3, Accepted = 4, Request = 5, Response = 6 }
internal sealed record ControlWirePacket(ControlWireKind Kind, JsonElement Payload);
internal sealed record ControlHello(int Version, Guid SessionId, ServiceControlPrincipalIdentity Principal,
    ServiceKind ExpectedKind, Guid ExpectedDeploymentId, Guid? ExpectedInstanceId, string ClientNonce, int MaximumFrameBytes);
internal sealed record ControlChallenge(int Version, ServiceInstanceIdentity Target, string ServerNonce,
    long ExpiresUtcMilliseconds, string BuildHash, int MaximumFrameBytes);
internal sealed record ControlProof(string Proof);
internal sealed record ControlAccepted(ServiceInstanceIdentity Target, int MaximumFrameBytes, string Proof);
internal sealed record ControlAuthenticated(Guid SessionId, long Sequence, Guid CorrelationId,
    ServiceControlPrincipalIdentity Principal, ServiceInstanceIdentity Target, string PayloadHash, JsonElement Payload, string Proof);
internal sealed record ControlRequest(Guid RequestId, ServiceControlOperation Operation, Guid? OperationId,
    ServiceControlPrincipalIdentity Requester, ServiceInstanceIdentity Target, string CanonicalPayloadHash)
{
    public ServiceManagementRequest? Management { get; init; }
}
internal sealed record ControlResponse(Guid RequestId, string CanonicalPayloadHash,
    ServiceHealthSnapshot? Health, ServiceDrainStatus? Drain, string? Error)
{
    public ServiceManagementResult? Management { get; init; }
}

internal static class ServiceControlWire
{
    public const int Version = 2;
    public static ArchiveProtocolLimits Limits(int maximumFrameBytes)
    {
        Require(maximumFrameBytes is >= 64 * 1024 and <= 1024 * 1024, "Management frame limit must be between 64KiB and 1MiB.");
        return new(maximumFrameBytes, maximumFrameBytes, 16, 16384, 512, 128, 8192, 128, 2048);
    }
    public static void Require(bool condition, string message)
    { if (!condition) throw new ServiceControlException(message); }
    public static void Sha256(string? value)
    { Require(value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'), "Invalid management content hash."); }
    public static void Nonce(string? value)
    {
        Span<byte> decoded = stackalloc byte[32];
        Require(value is { Length: 44 } && Convert.TryFromBase64String(value, decoded, out var count) && count == 32,
            "Management handshake requires a complete fresh 32-byte nonce.");
    }
    public static string Hash(JsonElement value, ArchiveProtocolLimits limits)
        => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(value, limits))).ToLowerInvariant();
    public static T Value<T>(JsonElement value, ArchiveProtocolLimits limits)
    {
        Require(value.ValueKind == JsonValueKind.Object, "Management values must be declared objects.");
        string[] fields = typeof(T) switch
        {
            var t when t == typeof(ControlWirePacket) => ["kind", "payload"],
            var t when t == typeof(ControlHello) => ["version", "sessionId", "principal", "expectedKind", "expectedDeploymentId", "expectedInstanceId", "clientNonce", "maximumFrameBytes"],
            var t when t == typeof(ControlChallenge) => ["version", "target", "serverNonce", "expiresUtcMilliseconds", "buildHash", "maximumFrameBytes"],
            var t when t == typeof(ControlProof) => ["proof"],
            var t when t == typeof(ControlAccepted) => ["target", "maximumFrameBytes", "proof"],
            var t when t == typeof(ControlAuthenticated) => ["sessionId", "sequence", "correlationId", "principal", "target", "payloadHash", "payload", "proof"],
            var t when t == typeof(ControlRequest) => ["requestId", "operation", "operationId", "requester", "target", "canonicalPayloadHash"],
            var t when t == typeof(ControlResponse) => ["requestId", "canonicalPayloadHash", "health", "drain", "error"],
            _ => throw new ServiceControlException("Management decoder accepts only its closed control DTO registry.")
        };
        foreach (var field in fields) Require(value.TryGetProperty(field, out _), "A management wire field is missing.");
        return ArchiveJson.DeserializeValue<T>(value, limits);
    }
    public static byte[] Encode<T>(ControlWireKind kind, T value, ArchiveProtocolLimits limits)
        => ArchiveJson.Serialize(new ControlWirePacket(kind, ArchiveJson.ToElement(value, limits)), limits.MaximumFrameBytes, limits);
    public static async Task WriteAsync<T>(Stream stream, ControlWireKind kind, T value, ArchiveProtocolLimits limits, CancellationToken token)
        => await LengthPrefixedFrameCodec.WriteAsync(stream, Encode(kind, value, limits), limits.MaximumFrameBytes, token).ConfigureAwait(false);
    public static async Task<ControlWirePacket> ReadAsync(Stream stream, ArchiveProtocolLimits limits, CancellationToken token)
    {
        var body = await LengthPrefixedFrameCodec.ReadAsync(stream, limits.MaximumFrameBytes, token).ConfigureAwait(false)
            ?? throw new ServiceControlException("Management peer closed the connection.");
        var packet = Value<ControlWirePacket>(ArchiveJson.Parse(body, limits), limits);
        Require(Enum.IsDefined(packet.Kind) && packet.Payload.ValueKind == JsonValueKind.Object, "Invalid management message kind or payload.");
        return packet;
    }
    public static byte[] AuthenticationContext(string domain, ControlHello hello, ControlChallenge challenge,
        ArchiveProtocolLimits limits, ControlAccepted? accepted = null)
        => ArchiveJson.Canonicalize(ArchiveJson.ToElement(new { Domain = domain, Hello = hello, Challenge = challenge,
            Accepted = accepted is null ? null : accepted with { Proof = "" } }, limits), limits);
    public static string Binding(ControlHello hello, ControlChallenge challenge, ArchiveProtocolLimits limits)
        => Convert.ToHexString(SHA256.HashData(AuthenticationContext("impact.service.control.binding.v1", hello, challenge, limits))).ToLowerInvariant();
    public static ControlAuthenticated Sign(ControlWireKind kind, Guid session, long sequence, Guid correlation,
        ServiceControlPrincipalIdentity principal, ServiceInstanceIdentity target, JsonElement payload,
        string binding, byte[] key, ArchiveProtocolLimits limits)
    {
        var message = new ControlAuthenticated(session, sequence, correlation, principal, target, Hash(payload, limits), payload, "");
        return message with { Proof = TransportMessageAuthentication.CreateProof(MessageContext(kind, message, binding, limits), key) };
    }
    public static ControlAuthenticated Verify(ControlWirePacket packet, ControlWireKind kind, Guid session,
        long expectedSequence, ServiceControlPrincipalIdentity principal, ServiceInstanceIdentity target,
        string binding, byte[] key, ArchiveProtocolLimits limits)
    {
        Require(packet.Kind == kind, "Unexpected management message phase.");
        var message = Value<ControlAuthenticated>(packet.Payload, limits);
        Require(message.SessionId == session && message.Sequence == expectedSequence && message.Sequence > 0
            && message.CorrelationId != Guid.Empty && message.Principal == principal && message.Target == target,
            "Management session, sequence, principal or target changed.");
        Sha256(message.PayloadHash);
        Require(message.PayloadHash == Hash(message.Payload, limits)
            && TransportMessageAuthentication.VerifyProof(MessageContext(kind, message, binding, limits), key, message.Proof),
            "Management message authentication or fixed content hash failed.");
        return message;
    }
    private static byte[] MessageContext(ControlWireKind kind, ControlAuthenticated message, string binding, ArchiveProtocolLimits limits)
        => ArchiveJson.Canonicalize(ArchiveJson.ToElement(new { Domain = "impact.service.control.message.v1", Kind = kind,
            Binding = binding, Message = message with { Proof = "" } }, limits), limits);
    public static ControlRequest Request(ServiceControlOperation operation, Guid? operationId,
        ServiceControlPrincipalIdentity requester, ServiceInstanceIdentity target, ServiceManagementRequest? management = null)
    {
        var request = new ControlRequest(Guid.NewGuid(), operation, operationId, requester, target, "") { Management = management };
        return request with { CanonicalPayloadHash = RequestHash(request) };
    }
    public static string RequestHash(ControlRequest request)
    {
        var limits = Limits(1024 * 1024);
        return Hash(ArchiveJson.ToElement(new { Domain = "impact.service.control.request.v1", Version,
            request.RequestId, request.Operation, request.OperationId, request.Requester, request.Target, request.Management }, limits), limits);
    }
    public static void ValidateRequest(ControlRequest request, ServiceControlPrincipalIdentity currentPrincipal, ServiceInstanceIdentity target)
    {
        request.Requester.Validate(); request.Target.Validate(); Sha256(request.CanonicalPayloadHash);
        Require(Enum.IsDefined(request.Operation) && request.RequestId != Guid.Empty
            && request.Requester.Kind == currentPrincipal.Kind && request.Requester.PrincipalId == currentPrincipal.PrincipalId
            && request.Target == target && request.CanonicalPayloadHash == RequestHash(request), "Management request identity/content changed.");
        Require(request.Operation == ServiceControlOperation.Health ? request.OperationId is null
            : request.OperationId is { } id && id != Guid.Empty, "Management drain operations need their stable original operation ID.");
        Require(request.Operation == ServiceControlOperation.Management
            ? request.Management is { } business && business.RequestId == request.OperationId
                && Enum.IsDefined(business.Operation) && business.Arguments.ValueKind == JsonValueKind.Object
            : request.Management is null, "Operator business must carry its closed operation and stable request root.");
    }
}

internal sealed class ControlOutputFrame(ControlWireKind kind, Guid correlation, JsonElement payload, long retainedBytes) : IFrozenTransportMessage<ControlOutputFrame>
{
    public ControlWireKind Kind { get; } = kind;
    public Guid Correlation { get; } = correlation;
    public JsonElement Payload { get; } = payload;
    public long PayloadBytes => retainedBytes;
    public int FrameCount => 1;
    public ControlOutputFrame Frame(int index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
}
