using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

public sealed record ArchiveCheckpointCompletion(long PersistedSequence, long AssetVersion);

// This adapter freezes existing results. It is not a second asset planner,
// persistence implementation, or permission to enable remote PG execution.
public static class ArchiveAssetBatchAdapter
{
    public static FrozenArchiveRequest Freeze(Guid producerGameInstanceId, CharacterAssetBatch batch,
        long persistedSequence, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (CharacterAssetCoordinator.MemoryOperation || SceneMemoryProfileCommit.IsActive)
            throw new InvalidOperationException("Serialize checkpoints outside character/scene memory commits.");
        if (persistedSequence < 0 || batch.LastSequence <= persistedSequence)
            throw new ArgumentOutOfRangeException(nameof(persistedSequence),
                "A checkpoint must contain a nonempty prefix after its committed baseline.");

        var owner = new ArchiveOwnerIdentity(batch.AccountId, batch.CharacterId,
            batch.OwnerToken, batch.OwnerEpoch);
        var identity = new ArchiveRequestIdentity(ArchiveOperationKind.SnapshotBatch,
            producerGameInstanceId, owner, batch.Id, null, batch.ExpectedVersion,
            checked(persistedSequence + 1), batch.LastSequence);
        return FrozenArchiveRequest.Create(identity, ArchiveDomainJson.Encode(batch, limits), limits);
    }

    // Received/Queued/Unknown never advance a role's saved baseline. The caller
    // still checks its current owner and applies this completion to the exact
    // retained batch; no inventory/profile state is returned to overwrite live data.
    public static bool TryConfirm(FrozenArchiveRequest retained, ArchiveReceipt receipt,
        out ArchiveCheckpointCompletion? completion)
    {
        ArgumentNullException.ThrowIfNull(retained);
        ArgumentNullException.ThrowIfNull(receipt);
        completion = null;
        if (receipt.Identity != retained.Identity
            || !StringComparer.Ordinal.Equals(receipt.CanonicalPayloadHash, retained.CanonicalPayloadHash))
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict,
                "Checkpoint completion differs from the retained request identity or payload hash.");
        if (!receipt.IsDurablyCommitted) return false;
        if (receipt.LastSequence != retained.Identity.LastSequence
            || receipt.AssetVersion is not { } version || version <= retained.Identity.ExpectedAssetVersion)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,
                "Committed checkpoint has an invalid sequence or database version.");
        completion = new(receipt.LastSequence.Value, version);
        return true;
    }
}
