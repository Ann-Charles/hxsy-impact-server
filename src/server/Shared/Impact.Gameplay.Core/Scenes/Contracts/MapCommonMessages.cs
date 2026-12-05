using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// Closed value contracts. Prepared scene actions remain in their actual Map;
// only their stable identities, fixed requests and receipts cross the link.
public enum MapCommonKind { Admission = 1, AssetCost = 2, Retirement = 3, NaturalReward = 4, GameBusiness = 5 }
public sealed record MapReserveActorRequest(Guid OperationId, MapActorSeed Seed);
public sealed record MapCommonPrepareRequest(CommonOperationPlan Plan, long OwnerSubmitSequence,
    MapCommonKind Kind, MapActorAdmission? Admission = null, MapAssetCostRequest? Cost = null,
    MapAssetView? ProposedAssets = null, MapActorRetirement? Retirement = null,
    MapNaturalDeath? NaturalDeath = null, MapGameBusinessSourceReference? BusinessSource = null)
{
    public MapAssetUpdate? AssetUpdate { get; init; }
}
public sealed record MapCommonPrepareResult(CommonPreparedReceipt? Prepared,
    bool RejectedBeforePreparation, string Diagnostic)
{
    public bool Retryable { get; init; }
    public bool CapacityNotAdmitted { get; init; }
}
public sealed record MapCommonDecisionRequest(CommonDecisionReceipt Decision, CommonParticipantIdentity Participant)
{
    public long OwnerSubmitSequence { get; init; }
    public MapCommonPrepareRequest? OriginalPreparation { get; init; }
}
public sealed record MapCommonDecisionResult(CommonAppliedReceipt? Applied, CommonAbortedReceipt? Aborted);
public sealed record MapCommonFinalizeRequest(CommonFinalizeDecision Finalize, CommonParticipantIdentity Participant);
public sealed record MapCommonConfirmRequest(CommonCompletionProof Completion, CommonParticipantIdentity Participant);
public sealed record MapCommonResolveRequest(CommonOperationIdentity Identity, CommonParticipantIdentity Participant);
public sealed record MapRetirementCaptureRequest(CommonRetirementIdentity Identity, long LastAcceptedInput, long LastOutputSequence);
public sealed record MapRetirementCaptureResult(MapActorRetirement State, CommonSceneRetirementCapture Capture,
    CommonSceneFenceEvidence Fence);
public sealed record GameMapRetireRequest(MapRouteBinding Binding, long LastAcceptedInput, long LastOutputSequence);
public sealed record GameMapRetireResult(CommonCompletionProof Completion, CommonRetirementSnapshot Retirement,
    bool Retired);
public sealed record MapRetirementConfirmRequest(CommonRetirementIdentity Identity, CommonRetirementSnapshot Retirement);
public sealed record GameMapNaturalEventRequest(MapNaturalDeath Event);
public sealed record GameMapNaturalEventResult(Guid SourceId, long Sequence, bool Accepted, CommonCompletionProof? Completion,
    MapAssetView? Assets)
{
    public CharacterOwnerIdentity? Owner { get; init; }
    public long OwnerSequence { get; init; }
}
