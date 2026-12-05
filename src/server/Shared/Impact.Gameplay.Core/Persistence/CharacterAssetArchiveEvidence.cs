using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

// Original native receipts, not success synthesized from Save's version return
// or the current client.State after another connection has replaced the peer.
public sealed record CharacterAssetArchiveSaveEvidence(ArchiveReceipt Receipt, Guid ArchiveInstanceId);
public sealed record CharacterAssetArchiveReleaseEvidence(ArchiveOwnerReceipt Receipt, Guid ArchiveInstanceId);

public interface IVerifiedCharacterAssetPersistence
{
    CharacterAssetArchiveSaveEvidence? CaptureCommittedSave(long character);
    CharacterAssetArchiveReleaseEvidence? CaptureReleasedOwner(long character);
    void ForgetRetiredEvidence(ArchiveOwnerIdentity owner);
}
