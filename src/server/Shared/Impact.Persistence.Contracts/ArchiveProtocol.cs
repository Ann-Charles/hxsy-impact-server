using System.Text.Json;
using System.Text.Json.Serialization;

namespace Impact.Persistence.Contracts;

public static class ArchiveProtocol
{
    public const int CurrentVersion = 4;
    public const int CurrentPayloadSchemaVersion = 1;
    public const int CurrentCanonicalizationVersion = 1;
    // This is a wire shape constant. Value validation must not depend on the
    // authentication implementation or its transport assembly.
    public const int AuthenticationNonceBytes = 32;
}

public enum ArchiveMessageKind
{
    Hello, HelloChallenge, HelloProof, HelloAccepted, HealthRequest, HealthResponse,
    Failure, SubmitBatch, ResolveReceipt, Receipt, OwnerRequest, OwnerReceipt,
    ColdRead, TypedOperation, RpcResult, ConfirmReceipt, ConfirmedReceipt, PayloadChunk
}

public enum ArchiveChannel { Control, Data }
public enum ArchiveCapability
{
    Handshake, Health, TypedBatchContracts, SaveBatch, ResolveReceipt, OwnerLifecycle,
    ColdReads, TypedOperations, ConfirmReceipts, ChunkedPayloads
}
public enum ArchiveFailureCode { Unauthorized, Incompatible, Unsupported, NotReady, InvalidRequest, Busy, Conflict }
public enum ArchiveOperationKind { SnapshotBatch, FinalCheckpoint, DurableOperation }
public enum ArchiveReceiptStatus
{
    Received, Queued, Processing, Busy, Committed, NotStarted, RejectedBeforeExecution,
    CommitUnknown, OwnerLost, Conflict, Incompatible
}
public enum ArchiveOwnerAction { Acquire, Resume, Renew, Release, Resolve }
public enum ArchiveOwnerStatus { Granted, Renewed, Released, Busy, OwnerLost, Unknown, Rejected }

// A connection envelope is deliberately excluded from the durable semantic hash.
// RecoveryGameInstanceId describes the caller; it never replaces the producer in Identity.
public sealed record ArchiveEnvelope(int ContractVersion, ArchiveMessageKind Kind, Guid CorrelationId,
    Guid GameInstanceId, Guid TransportSessionId, JsonElement Payload)
{
    [JsonIgnore] public int RetainedPayloadBytes { get; init; }
    public Guid? ArchiveInstanceId { get; init; }
    public Guid? RecoveryGameInstanceId { get; init; }

    public static ArchiveEnvelope Create<T>(ArchiveMessageKind kind, Guid correlationId,
        Guid gameInstanceId, Guid sessionId, T payload, Guid? archiveInstanceId = null,
        Guid? recoveryGameInstanceId = null, ArchiveProtocolLimits? limits = null)
        => new(ArchiveProtocol.CurrentVersion, kind, correlationId, gameInstanceId, sessionId,
            ArchiveJson.ToElement(payload, limits))
        { ArchiveInstanceId = archiveInstanceId, RecoveryGameInstanceId = recoveryGameInstanceId };
}

public sealed record ArchiveHello(string GameBuild, ArchiveChannel Channel, int[] SupportedContractVersions,
    int RequiredSchemaRevision = 0, string? CatalogSha256 = null, string? ResourceIndexSha256 = null,
    string? PolicyVersion = null)
{
    // Stable deployment authorization is distinct from a fresh process producer.
    public Guid DeploymentId { get; init; }
}
public sealed record ArchiveHelloChallenge(Guid ArchiveInstanceId, string ArchiveBuild,
    int NegotiatedContractVersion, string Nonce, long ExpiresUtcMilliseconds);
public sealed record ArchiveHelloProof(string Proof);
public sealed record ArchiveHelloAccepted(string ArchiveBuild, Guid ArchiveInstanceId,
    int NegotiatedContractVersion, ArchiveCapability[] Capabilities, bool PersistenceReady,
    string ReadinessReason, int SchemaRevision = 0)
{
    public string AuthenticationProof { get; init; } = "";
}
public sealed record ArchiveHealthRequest;
public sealed record ArchiveHealthResponse(Guid ArchiveInstanceId, bool PersistenceReady,
    string ReadinessReason, ArchiveCapability[] Capabilities, int SchemaRevision = 0);
public sealed record ArchiveFailure(ArchiveFailureCode Code, string Diagnostic);

public sealed record ArchiveOwnerIdentity(long AccountId, long CharacterId, string OwnerToken, long OwnerEpoch);

// These identifiers and watermarks belong to the original fixed request, across reconnects.
public sealed record ArchiveRequestIdentity(ArchiveOperationKind OperationKind, Guid ProducerGameInstanceId,
    ArchiveOwnerIdentity Owner, string? BatchId, string? OperationId, long ExpectedAssetVersion,
    long FirstSequence, long LastSequence, int PayloadSchemaVersion = ArchiveProtocol.CurrentPayloadSchemaVersion,
    int CanonicalizationVersion = ArchiveProtocol.CurrentCanonicalizationVersion);

// FixedResults is a versioned, inert JSON value. A host must explicitly implement its schema;
// possessing this DTO does not authorize SQL, planning, state modification or PG completion.
public sealed record ArchiveSubmitBatch(ArchiveRequestIdentity Identity, JsonElement FixedResults,
    string CanonicalPayloadHash);
public sealed record ArchiveResolveReceipt(ArchiveRequestIdentity Identity, string CanonicalPayloadHash);
public sealed record ArchiveReceipt(ArchiveRequestIdentity Identity, string CanonicalPayloadHash,
    ArchiveReceiptStatus Status, long? AssetVersion = null, long? LastSequence = null, string? Diagnostic = null)
{
    [JsonIgnore] public bool IsDurablyCommitted => Status == ArchiveReceiptStatus.Committed;
}
public sealed record ArchiveOwnerRequest(ArchiveOwnerAction Action, ArchiveOwnerIdentity Owner,
    long ExpectedAssetVersion, long LastCommittedSequence);
public sealed record ArchiveOwnerReceipt(ArchiveOwnerIdentity Owner, ArchiveOwnerStatus Status,
    long? AssetVersion = null, long? LastCommittedSequence = null, long? LeaseUntilUtcMilliseconds = null,
    string? Diagnostic = null);

// Limits are configuration inputs. The codec has no hardcoded listening address or pool policy.
public sealed record ArchiveProtocolLimits(int MaximumFrameBytes = 1024 * 1024,
    int MaximumPayloadBytes = 32 * 1024 * 1024, int MaximumJsonDepth = 32,
    int MaximumJsonNodes = 1_000_000, int MaximumArrayLength = 131072,
    int MaximumObjectProperties = 4096, int MaximumStringBytes = 8 * 1024 * 1024,
    int MaximumIdentifierLength = 128, int MaximumDiagnosticLength = 2048,
    int MaximumNumberCharacters = 128, int MaximumAbsoluteNumberExponent = 128)
{
    public void Validate()
    {
        if (MaximumFrameBytes < 1024 || MaximumFrameBytes > 64 * 1024 * 1024
            || MaximumPayloadBytes < MaximumFrameBytes || MaximumPayloadBytes > 128 * 1024 * 1024
            || MaximumJsonDepth < 2 || MaximumJsonDepth > 128
            || MaximumJsonNodes < 16 || MaximumJsonNodes > 4_000_000
            || MaximumArrayLength < 1 || MaximumArrayLength > 1_000_000
            || MaximumObjectProperties < 1 || MaximumObjectProperties > 65536
            || MaximumStringBytes < 128 || MaximumStringBytes > MaximumPayloadBytes
            || MaximumIdentifierLength < 32 || MaximumIdentifierLength > 1024
            || MaximumDiagnosticLength < 64 || MaximumDiagnosticLength > 8192
            || MaximumNumberCharacters < 32 || MaximumNumberCharacters > 1024
            || MaximumAbsoluteNumberExponent < 32 || MaximumAbsoluteNumberExponent > 1024)
            throw new ArgumentOutOfRangeException(nameof(ArchiveProtocolLimits), "Archive protocol limits are inconsistent or outside supported bounds.");
    }
}

public sealed class ArchiveProtocolException : IOException
{
    public ArchiveProtocolException(ArchiveFailureCode code, string message, Exception? inner = null)
        : base(message, inner) => Code = code;
    public ArchiveFailureCode Code { get; }
}
