using Impact.Service.Contracts;

namespace Impact.Persistence.Contracts;

// Explicit value projections only: existing Archive v2 DTOs, canonicalization,
// authentication, frames and batch/receipt roots are not changed or replaced.
public static class ArchiveServiceIdentityAdapter
{
    public static CharacterOwnerIdentity ToServiceOwner(ArchiveOwnerIdentity owner, ServiceInstanceIdentity originalProducerGame)
    {
        ArchiveValidation.ValidateOwner(owner); originalProducerGame.RequireKind(ServiceKind.Game);
        return new(new(owner.AccountId, owner.CharacterId), originalProducerGame, owner.OwnerEpoch, owner.OwnerToken);
    }

    public static ServicePayloadIdentity ToServicePayload(FrozenArchiveRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new("impact.archive.fixed-request.v1", request.Identity.PayloadSchemaVersion,
            request.Identity.CanonicalizationVersion, request.CanonicalPayloadHash, request.CanonicalPayloadByteCount);
    }

    public static DurableCommitReference ToDurableCommit(ArchiveReceipt receipt,
        ServiceInstanceIdentity originalProducerGame, ServiceInstanceIdentity respondingArchive)
    {
        ArgumentNullException.ThrowIfNull(receipt); ArchiveValidation.ValidateIdentity(receipt.Identity);
        ArchiveValidation.RequireSha256(receipt.CanonicalPayloadHash);
        originalProducerGame.RequireKind(ServiceKind.Game); respondingArchive.RequireKind(ServiceKind.Archive);
        if (receipt.Identity.OperationKind != ArchiveOperationKind.DurableOperation
            || receipt.Identity.ProducerGameInstanceId != originalProducerGame.InstanceId
            || receipt.Status != ArchiveReceiptStatus.Committed
            || receipt.AssetVersion is null || receipt.AssetVersion < receipt.Identity.ExpectedAssetVersion
            || receipt.LastSequence != receipt.Identity.LastSequence)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,
                "Only the original strict request's exact Committed prefix may become a common durable reference.");
        return new(new("archive-operation:durable", receipt.Identity.OperationId!, receipt.CanonicalPayloadHash),
            ToServiceOwner(receipt.Identity.Owner, originalProducerGame), respondingArchive);
    }

    public static DurableCommitReference ToDurableCommit(ArchiveBusinessCall original, ArchiveBusinessResult result,
        ArchiveOwnerIdentity participatingOwner, ServiceInstanceIdentity originalProducerGame, ServiceInstanceIdentity respondingArchive)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(result);
        ArchiveValidation.ValidateOwner(participatingOwner); originalProducerGame.RequireKind(ServiceKind.Game);
        respondingArchive.RequireKind(ServiceKind.Archive); ArchiveValidation.RequireSha256(original.CanonicalPayloadHash);
        ArchiveValidation.RequireSha256(result.CanonicalPayloadHash);
        if (!Enum.IsDefined(original.Operation) || original.OperationId == Guid.Empty
            || original.ProducerGameInstanceId != originalProducerGame.InstanceId
            || original.Participants is null || !original.Participants.Contains(participatingOwner)
            || result.Operation != original.Operation || result.OperationId != original.OperationId
            || result.CanonicalPayloadHash != original.CanonicalPayloadHash || result.Status != ArchiveBusinessStatus.Committed)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,
                "A business durable reference requires its exact original owner, operation, semantic hash and Committed result.");
        return new(new($"archive-business:{original.Operation}", original.OperationId.ToString("D"), original.CanonicalPayloadHash),
            ToServiceOwner(participatingOwner, originalProducerGame), respondingArchive);
    }
}
