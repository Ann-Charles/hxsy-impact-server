using System.Text.Json;

namespace Impact.Persistence.Contracts;

// The schema is a fixed persistence snapshot, never a live planner or runtime
// state. Concrete domain values are decoded only by the authorized executors.
public sealed record ArchiveCharacterLoadRequest(long AccountId, long CharacterId, string OwnerToken,
    int ReserveCount)
{
    // Fixed initialization values share this load's owner acquisition,
    // snapshot and exact durable receipt; never a separate pre-owner write.
    public JsonElement? SessionInitialization { get; init; }
}
public sealed record ArchiveCharacterLoadResponse(JsonElement Snapshot, long AssetVersion, long OwnerEpoch,
    long LeaseUntilUtcMilliseconds, long LastSavedSequence);
public sealed record ArchiveReserveIdentifiersRequest(ArchiveOwnerIdentity Owner, int ItemCount, int GroundCount);
public sealed record ArchiveReserveIdentifiersResponse(long[] ItemIds, long[] GroundIds);
public sealed record ArchiveConfirmReceipt(ArchiveRequestIdentity Identity, string CanonicalPayloadHash,
    long AssetVersion, long LastSequence);
public sealed record ArchiveConfirmedReceipt(ArchiveRequestIdentity Identity, string CanonicalPayloadHash,
    long ConfirmedSequence);

public enum ArchivePersistenceCallKind { CharacterLoad, ReserveIdentifiers, ReleaseOwner }
public enum ArchivePersistenceCallMode { Execute, Resolve, Confirm }
public enum ArchivePersistenceCallStatus { NotStarted, Committed, Confirmed }
public sealed record ArchivePersistenceCall(ArchivePersistenceCallKind Kind, JsonElement Arguments)
{
    public Guid OperationId { get; init; }
    public Guid ProducerGameInstanceId { get; init; }
    public long AccountId { get; init; }
    public long CharacterId { get; init; }
    public string CanonicalPayloadHash { get; init; } = "";
    public ArchivePersistenceCallMode Mode { get; init; }
}
public sealed record ArchivePersistenceResult(ArchivePersistenceCallKind Kind, JsonElement Result)
{
    public Guid OperationId { get; init; }
    public string CanonicalPayloadHash { get; init; } = "";
    public ArchivePersistenceCallStatus Status { get; init; }
}

public static class ArchivePersistenceCallIdentity
{
    public static bool UsesCompletionReserve(ArchivePersistenceCall call)
        => call.Mode != ArchivePersistenceCallMode.Execute || call.Kind == ArchivePersistenceCallKind.ReleaseOwner;
    public static string Hash(ArchivePersistenceCall call)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(new
        {
            schema = 1, call.Kind, call.Arguments, call.OperationId, call.ProducerGameInstanceId, call.AccountId, call.CharacterId
        })))).ToLowerInvariant();
    public static void Validate(ArchivePersistenceCall call, Guid authenticatedProducer)
    {
        if (!Enum.IsDefined(call.Kind) || !Enum.IsDefined(call.Mode) || call.OperationId == Guid.Empty
            || call.ProducerGameInstanceId == Guid.Empty || call.ProducerGameInstanceId != authenticatedProducer
            || call.AccountId <= 0 || call.CharacterId <= 0 || call.Arguments.ValueKind != JsonValueKind.Object)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Cold persistence requires its original bounded root, producer and role.");
        ArchiveValidation.RequireSha256(call.CanonicalPayloadHash);
        if (Hash(call) != call.CanonicalPayloadHash)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Cold persistence changed its fixed original body.");
    }
}
