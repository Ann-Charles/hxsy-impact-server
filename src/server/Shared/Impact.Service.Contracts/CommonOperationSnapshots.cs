namespace Impact.Service.Contracts;

// A receipt is evidence only after the calling adapter has authenticated the
// original service and matched its real local executor's result.
public sealed record CommonAbortedReceipt(CommonOperationIdentity Identity,
    CommonParticipantIdentity Participant, Guid DecisionId);

public sealed record CommonCompletionConfirmedReceipt(CommonCompletionProof Completion,
    CommonParticipantIdentity Participant);

public sealed record CommonParticipantSnapshot(CommonOperationPlan Plan,
    CommonParticipantIdentity Participant, long OwnerSubmitSequence,
    CommonPreparedReceipt Prepared, CommonDecisionReceipt? Decision,
    CommonAppliedReceipt? Applied, CommonFinalizeDecision? Finalize,
    CommonFinalizedReceipt? Finalized, CommonAbortedReceipt? Aborted,
    CommonCompletionProof? Completion);

public sealed record CommonCoordinatorSnapshot(CommonOperationPlan Plan,
    long OwnerSubmitSequence, CommonOperationProgress Progress,
    IReadOnlyList<CommonPreparedReceipt> Prepared, CommonDecisionReceipt? Decision,
    IReadOnlyList<CommonAppliedReceipt> Applied, CommonFinalizeDecision? Finalize,
    IReadOnlyList<CommonFinalizedReceipt> Finalized,
    IReadOnlyList<CommonAbortedReceipt> Aborted, CommonCompletionProof? Completion,
    IReadOnlyList<CommonCompletionConfirmedReceipt> CompletionConfirmed);

public sealed record CommonOwnerCapture(CharacterOwnerIdentity Owner,
    long AdmittedPrefix, long CommonCompletedPrefix, long ArchiveSavedPrefix,
    IReadOnlyList<CommonCoordinatorSnapshot> Operations);

// Closure of an acquired owner whose actor never published: every proposal has
// actual both-participant Abort and the native asset writer really Released.
// This is not a substitute for retirement of a committed/live scene actor.
public sealed record CommonRejectedOwnerRelease(CommonOwnerCapture Capture, CommonGameFenceEvidence AssetWriterRelease);

public sealed record CommonParticipantCapture(CommonParticipantIdentity Participant,
    IReadOnlyList<CommonParticipantSnapshot> Operations,
    IReadOnlyList<CommonUnpreparedAbortSnapshot>? RejectedBeforePrepare = null);

public sealed record CommonUnpreparedAbortSnapshot(CommonOperationPlan Plan,
    CommonParticipantIdentity Participant, long OwnerSubmitSequence, CommonAbortedReceipt Aborted);

// The adapter obtains this value from the actual matching Archive Committed
// fixed-save receipt. A constructed DTO alone does not prove persistence.
public sealed record CommonSavedPrefixReceipt
{
    public CharacterOwnerIdentity Owner { get; }
    public long CommonCompletedPrefix { get; }
    public long AssetRevision { get; }
    public DurableRootIdentity SaveRoot { get; }
    public ServiceInstanceIdentity Archive { get; }
    public CommonSavedPrefixReceipt(CharacterOwnerIdentity owner, long commonCompletedPrefix,
        long assetRevision, DurableRootIdentity saveRoot, ServiceInstanceIdentity archive)
    {
        ArgumentNullException.ThrowIfNull(owner); ArgumentNullException.ThrowIfNull(saveRoot);
        owner.Validate(); archive.RequireKind(ServiceKind.Archive);
        ContractValue.Require(commonCompletedPrefix >= 0 && assetRevision >= 0,
            "A confirmed common/save prefix and asset revision cannot be negative.");
        Owner = owner; CommonCompletedPrefix = commonCompletedPrefix;
        AssetRevision = assetRevision; SaveRoot = saveRoot; Archive = archive;
    }
}

public sealed record CommonRetirementIdentity
{
    public Guid RetirementId { get; }
    public CharacterOwnerIdentity Owner { get; }
    public SceneActorIdentity Actor { get; }
    public long RouteGeneration { get; }
    public CommonRetirementIdentity(Guid retirementId, CharacterOwnerIdentity owner,
        SceneActorIdentity actor, long routeGeneration)
    {
        ContractValue.Guid(retirementId); ArgumentNullException.ThrowIfNull(owner);
        owner.Validate(); actor.Validate(); ContractValue.Require(routeGeneration > 0,
            "Retirement is bound to its exact acknowledged route generation.");
        RetirementId = retirementId; Owner = owner; Actor = actor; RouteGeneration = routeGeneration;
    }
}

// The frozen payload is the existing typed HP/position/persistent-effect view,
// not a stale CharacterProfile and not an unbounded JSON snapshot in this log.
public sealed record CommonSceneRetirementCapture
{
    public CommonRetirementIdentity Identity { get; }
    public ServicePayloadIdentity FixedState { get; }
    public long AcceptedInputPrefix { get; }
    public long NaturalEventPrefix { get; }
    public CommonParticipantCapture Operations { get; }
    public CommonSceneRetirementCapture(CommonRetirementIdentity identity,
        ServicePayloadIdentity fixedState, long acceptedInputPrefix, long naturalEventPrefix,
        CommonParticipantCapture operations)
    {
        ArgumentNullException.ThrowIfNull(identity); ArgumentNullException.ThrowIfNull(fixedState);
        ArgumentNullException.ThrowIfNull(operations);
        ContractValue.Require(acceptedInputPrefix >= 0 && naturalEventPrefix >= 0,
            "A retirement capture retains exact nonnegative input/event prefixes.");
        ContractValue.Require(operations.Participant == CommonParticipantIdentity.ForActor(identity.Actor),
            "The captured actor must be the actual retired incarnation.", ServiceContractError.IdentityConflict);
        Identity = identity; FixedState = fixedState; AcceptedInputPrefix = acceptedInputPrefix;
        NaturalEventPrefix = naturalEventPrefix; Operations = operations;
    }
}

public enum CommonFenceEvidenceKind { ActorRetired = 1, ConfirmedProcessExit = 2 }

// ProcessExit is supplied by a trusted lifecycle verifier after actual process
// termination and permanent scene-epoch fencing. A network timeout is not it.
public sealed record CommonSceneFenceEvidence
{
    public SceneActorIdentity Actor { get; }
    public CommonFenceEvidenceKind Kind { get; }
    public ServiceInstanceIdentity Verifier { get; }
    public Guid EvidenceId { get; }
    public string EvidenceHash { get; }
    public CommonSceneFenceEvidence(SceneActorIdentity actor, CommonFenceEvidenceKind kind,
        ServiceInstanceIdentity verifier, Guid evidenceId, string evidenceHash)
    {
        actor.Validate(); ContractValue.Enum(kind); verifier.Validate(); ContractValue.Guid(evidenceId);
        ContractValue.Sha256(evidenceHash);
        ContractValue.Require(kind != CommonFenceEvidenceKind.ActorRetired || verifier == actor.Scene.Authority,
            "Live retirement evidence must come from the original Map authority.", ServiceContractError.IdentityConflict);
        Actor = actor; Kind = kind; Verifier = verifier; EvidenceId = evidenceId; EvidenceHash = evidenceHash;
    }
}

public enum CommonRetirementPhase { AwaitingCaptures = 1, RecoveryRequired = 2, Captured = 3, FinalSaved = 4 }
public sealed record CommonRetirementSnapshot(CommonRetirementIdentity Identity,
    CommonRetirementPhase Phase, CommonOwnerCapture? GameCapture,
    CommonSceneRetirementCapture? MapCapture, CommonSceneFenceEvidence? SceneFence,
    CommonSavedPrefixReceipt? FinalSaved, long GameAcceptedNaturalEventPrefix,
    CommonGameFenceEvidence? GameFence);

public enum CommonGameFenceEvidenceKind { ReleasedByArchive = 1, ConfirmedProcessExit = 2 }

// The trusted adapter verifies Archive Release/retirement or actual old Game
// process termination. Unreachable/expired leases are not writer-fence evidence.
public sealed record CommonGameFenceEvidence
{
    public CharacterOwnerIdentity Owner { get; }
    public CommonGameFenceEvidenceKind Kind { get; }
    public ServiceInstanceIdentity Verifier { get; }
    public Guid EvidenceId { get; }
    public string EvidenceHash { get; }
    public CommonGameFenceEvidence(CharacterOwnerIdentity owner, CommonGameFenceEvidenceKind kind,
        ServiceInstanceIdentity verifier, Guid evidenceId, string evidenceHash)
    {
        ArgumentNullException.ThrowIfNull(owner); owner.Validate(); ContractValue.Enum(kind);
        verifier.Validate(); ContractValue.Guid(evidenceId); ContractValue.Sha256(evidenceHash);
        ContractValue.Require(kind != CommonGameFenceEvidenceKind.ReleasedByArchive || verifier.Kind == ServiceKind.Archive,
            "A released asset writer must use its actual Archive release evidence.", ServiceContractError.IdentityConflict);
        Owner = owner; Kind = kind; Verifier = verifier; EvidenceId = evidenceId; EvidenceHash = evidenceHash;
    }
}
