namespace Impact.Service.Contracts;

public enum CommonConsistency { OrdinaryMemory = 1, StrictCommitted = 2 }
public enum CommonParticipantKind { Character = 1, SceneActor = 2 }
public enum CommonDecisionKind { Commit = 1, Abort = 2 }
public enum CommonOperationPhase
{
    Admitted = 1, Preparing = 2, Prepared = 3, CommitDecided = 4, AppliedBoth = 5,
    FinalizeDecided = 6, Finalized = 7, AbortDecided = 8, Aborted = 9, Resolving = 10
}

// Only a reference/projection of an existing Archive strict request root. It
// contains no new batch, payload, hash algorithm, transaction or durable log.
public sealed record DurableRootIdentity
{
    public string Kind { get; }
    public string StableId { get; }
    public string CanonicalPayloadHash { get; }
    public DurableRootIdentity(string kind, string stableId, string canonicalPayloadHash)
    {
        ContractValue.Identifier(kind); ContractValue.Identifier(stableId); ContractValue.Sha256(canonicalPayloadHash);
        Kind = kind; StableId = stableId; CanonicalPayloadHash = canonicalPayloadHash;
    }
}

// The trusted adapter must first verify the original Archive Committed receipt.
// Parsing/construction alone never proves PG success or sender authorization.
public sealed record DurableCommitReference
{
    public DurableRootIdentity Root { get; }
    public CharacterOwnerIdentity Owner { get; }
    public ServiceInstanceIdentity Archive { get; }
    public DurableCommitReference(DurableRootIdentity root, CharacterOwnerIdentity owner, ServiceInstanceIdentity archive)
    {
        ArgumentNullException.ThrowIfNull(root); ArgumentNullException.ThrowIfNull(owner);
        owner.Validate(); archive.RequireKind(ServiceKind.Archive); Root = root; Owner = owner; Archive = archive;
    }
    public bool SameDecisionAs(DurableCommitReference candidate)
        => candidate is not null && Root == candidate.Root && Owner == candidate.Owner
            && Archive.DeploymentId == candidate.Archive.DeploymentId;
    // A verified receipt resolved after Archive restarts may have another
    // response InstanceId; it never changes this original semantic decision.
}

public sealed record CommonParticipantIdentity
{
    public CommonParticipantKind Kind { get; }
    public CharacterOwnerIdentity? Owner { get; }
    public SceneActorIdentity? Actor { get; }
    public CommonParticipantIdentity(CommonParticipantKind kind, CharacterOwnerIdentity? owner, SceneActorIdentity? actor)
    {
        ContractValue.Enum(kind); owner?.Validate(); actor?.Validate();
        ContractValue.Require(kind == CommonParticipantKind.Character ? owner is not null && actor is null
            : owner is null && actor.HasValue, "A participant has exactly one real character owner or scene actor.");
        Kind = kind; Owner = owner; Actor = actor;
    }
    public static CommonParticipantIdentity ForCharacter(CharacterOwnerIdentity owner) => new(CommonParticipantKind.Character, owner, null);
    public static CommonParticipantIdentity ForActor(SceneActorIdentity actor) => new(CommonParticipantKind.SceneActor, null, actor);
}

public sealed record CommonOperationIdentity
{
    public Guid OperationId { get; }
    public Guid CommandId { get; }
    public CharacterOwnerIdentity Owner { get; }
    public SceneActorIdentity Actor { get; }
    public ServicePayloadIdentity FixedProposal { get; }
    public CommonConsistency Consistency { get; }
    public DurableRootIdentity? DurableRoot { get; }
    public CommonOperationIdentity(Guid operationId, Guid commandId, CharacterOwnerIdentity owner,
        SceneActorIdentity actor, ServicePayloadIdentity fixedProposal, CommonConsistency consistency, DurableRootIdentity? durableRoot)
    {
        ContractValue.Guid(operationId); ContractValue.Guid(commandId); ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(fixedProposal); owner.Validate(); actor.Validate(); ContractValue.Enum(consistency);
        ContractValue.Require((consistency == CommonConsistency.StrictCommitted) == (durableRoot is not null),
            "Strict operations require their original durable root; ordinary operations cannot claim it.");
        OperationId = operationId; CommandId = commandId; Owner = owner; Actor = actor;
        FixedProposal = fixedProposal; Consistency = consistency; DurableRoot = durableRoot;
    }
    public void RequireSame(CommonOperationIdentity candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ContractValue.Require(this == candidate, "The common operation's stable identity, proposal, owner or incarnation changed.", ServiceContractError.IdentityConflict);
    }
    internal void RequireCommit(DurableCommitReference? committed)
    {
        if (Consistency == CommonConsistency.StrictCommitted)
            ContractValue.Require(committed is not null && committed.Root == DurableRoot && committed.Owner == Owner,
                "Strict Commit requires the exact owner/root's verified Archive Committed reference.", ServiceContractError.InvalidTransition);
        else ContractValue.Require(committed is null, "An ordinary memory decision is not an Archive durable decision.");
    }
}

public enum CommonOperationCapacityClass { Data = 0, Completion = 1 }

public sealed record CommonOperationPlan
{
    public CommonOperationIdentity Identity { get; }
    public IReadOnlyList<CommonParticipantIdentity> Participants { get; }
    private CommonOperationCapacityClass capacityClass;
    public CommonOperationCapacityClass CapacityClass
    {
        get => capacityClass;
        init
        {
            ContractValue.Enum(value);
            ContractValue.Require(!IsCharacterOnly || value == CommonOperationCapacityClass.Data,
                "A character-only operation cannot borrow cross-domain completion capacity.");
            capacityClass = value;
        }
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCharacterOnly => Participants.Count == 1;
    public CommonOperationPlan(CommonOperationIdentity identity, IReadOnlyList<CommonParticipantIdentity> participants)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var copy = ContractValue.Freeze(participants, 1, 64);
        ContractValue.Require(copy.Distinct().Count() == copy.Count
            && copy.Contains(CommonParticipantIdentity.ForCharacter(identity.Owner))
            && (copy.Count == 1 || copy.Contains(CommonParticipantIdentity.ForActor(identity.Actor))),
            "An operation requires its unique real character owner and, for joint work, its initiating actor.");
        ContractValue.Require(copy.Count != 1 || identity.Consistency == CommonConsistency.OrdinaryMemory,
            "Character-only gameplay is an ordinary memory operation; strict cross-domain work retains its original participants.");
        // The first deployment supports one Game authority, not automatic
        // multi-Game coordination or independent ownership copied per role.
        ContractValue.Require(copy.Where(p => p.Owner is not null).All(p => p.Owner!.Authority == identity.Owner.Authority),
            "All participating characters must use the admitted single Game authority.");
        Identity = identity; Participants = copy;
    }
}

public sealed record CommonPreparedReceipt
{
    public CommonOperationIdentity Identity { get; }
    public CommonParticipantIdentity Participant { get; }
    public Guid ReservationId { get; }
    public long BeforeRevision { get; }
    public string FixedResultHash { get; }
    public CommonPreparedReceipt(CommonOperationIdentity identity, CommonParticipantIdentity participant,
        Guid reservationId, long beforeRevision, string fixedResultHash)
    {
        ArgumentNullException.ThrowIfNull(identity); ArgumentNullException.ThrowIfNull(participant);
        ContractValue.Guid(reservationId); ContractValue.Require(beforeRevision >= 0, "A prepared revision cannot be negative.");
        ContractValue.Sha256(fixedResultHash);
        Identity = identity; Participant = participant; ReservationId = reservationId;
        BeforeRevision = beforeRevision; FixedResultHash = fixedResultHash;
    }
}

public sealed record CommonDecisionReceipt
{
    public CommonOperationPlan Plan { get; }
    public Guid DecisionId { get; }
    public CommonDecisionKind Decision { get; }
    public IReadOnlyList<CommonPreparedReceipt> Prepared { get; }
    public DurableCommitReference? DurableCommit { get; }
    public CommonDecisionReceipt(CommonOperationPlan plan, Guid decisionId, CommonDecisionKind decision,
        IReadOnlyList<CommonPreparedReceipt> prepared, DurableCommitReference? durableCommit)
    {
        ArgumentNullException.ThrowIfNull(plan); ContractValue.Guid(decisionId); ContractValue.Enum(decision);
        var copy = ContractValue.Freeze(prepared, 0, 64);
        foreach (var receipt in copy)
        { plan.Identity.RequireSame(receipt.Identity); ContractValue.Require(plan.Participants.Contains(receipt.Participant), "Prepared refers to an undeclared participant."); }
        ContractValue.Require(copy.Select(r => r.Participant).Distinct().Count() == copy.Count, "Duplicate participant preparation is invalid.");
        if (decision == CommonDecisionKind.Commit)
        {
            ContractValue.Require(copy.Count == plan.Participants.Count, "Commit requires every declared participant's exact preparation.");
            plan.Identity.RequireCommit(durableCommit);
        }
        else ContractValue.Require(durableCommit is null, "An Archive Committed result cannot be changed to Abort.", ServiceContractError.InvalidTransition);
        Plan = plan; DecisionId = decisionId; Decision = decision; Prepared = copy; DurableCommit = durableCommit;
    }
    public void RequireSame(CommonDecisionReceipt candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate); Plan.Identity.RequireSame(candidate.Plan.Identity);
        ContractValue.Require(DecisionId == candidate.DecisionId && Decision == candidate.Decision
            && Plan.CapacityClass == candidate.Plan.CapacityClass
            && Plan.Participants.Count == candidate.Plan.Participants.Count && Plan.Participants.All(candidate.Plan.Participants.Contains)
            && Prepared.Count == candidate.Prepared.Count && Prepared.All(candidate.Prepared.Contains)
            && (DurableCommit is null ? candidate.DurableCommit is null
                : candidate.DurableCommit is not null && DurableCommit.SameDecisionAs(candidate.DurableCommit)),
            "A replay cannot change the original decision or prepared participants/results.", ServiceContractError.IdentityConflict);
    }
}

public sealed record CommonAppliedReceipt
{
    public CommonPreparedReceipt Prepared { get; }
    public Guid DecisionId { get; }
    public long AppliedRevision { get; }
    public CommonAppliedReceipt(CommonPreparedReceipt prepared, Guid decisionId, long appliedRevision)
    {
        ArgumentNullException.ThrowIfNull(prepared); ContractValue.Guid(decisionId);
        ContractValue.Require(appliedRevision >= prepared.BeforeRevision, "Applied cannot move a participant's revision backward.");
        Prepared = prepared; DecisionId = decisionId; AppliedRevision = appliedRevision;
    }
}

public sealed record CommonFinalizeDecision
{
    public CommonDecisionReceipt Commit { get; }
    public Guid FinalizeId { get; }
    public IReadOnlyList<CommonAppliedReceipt> Applied { get; }
    public CommonFinalizeDecision(CommonDecisionReceipt commit, Guid finalizeId, IReadOnlyList<CommonAppliedReceipt> applied)
    {
        ArgumentNullException.ThrowIfNull(commit); ContractValue.Guid(finalizeId);
        ContractValue.Require(commit.Decision == CommonDecisionKind.Commit, "Finalize requires the original Commit decision.");
        var copy = ContractValue.Freeze(applied, commit.Prepared.Count, commit.Prepared.Count);
        ContractValue.Require(copy.Select(r => r.Prepared.Participant).Distinct().Count() == copy.Count, "Applied participants must be unique.");
        foreach (var receipt in copy)
            ContractValue.Require(receipt.DecisionId == commit.DecisionId && commit.Prepared.Contains(receipt.Prepared),
                "Applied must preserve its exact prepared result, reservation and Commit decision.", ServiceContractError.IdentityConflict);
        Commit = commit; FinalizeId = finalizeId; Applied = copy;
    }
    public void RequireSame(CommonFinalizeDecision candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate); Commit.RequireSame(candidate.Commit);
        ContractValue.Require(FinalizeId == candidate.FinalizeId && Applied.Count == candidate.Applied.Count
            && Applied.All(candidate.Applied.Contains), "A replay cannot change Finalize or its exact applied set.", ServiceContractError.IdentityConflict);
    }
}

public sealed record CommonFinalizedReceipt
{
    public CommonAppliedReceipt Applied { get; }
    public Guid FinalizeId { get; }
    public CommonFinalizedReceipt(CommonAppliedReceipt applied, Guid finalizeId)
    { ArgumentNullException.ThrowIfNull(applied); ContractValue.Guid(finalizeId); Applied = applied; FinalizeId = finalizeId; }
}

// All actual participants, not just two unrelated revisions. The trusted Game
// coordinator must obtain these receipts from authenticated original owners.
// A syntactically valid DTO is not proof that any handler has executed.
public sealed record CommonCompletionProof
{
    public CommonFinalizeDecision Finalize { get; }
    public IReadOnlyList<CommonFinalizedReceipt> Finalized { get; }
    public CommonCompletionProof(CommonFinalizeDecision finalize, IReadOnlyList<CommonFinalizedReceipt> finalized)
    {
        ArgumentNullException.ThrowIfNull(finalize);
        var copy = ContractValue.Freeze(finalized, finalize.Applied.Count, finalize.Applied.Count);
        ContractValue.Require(copy.Select(r => r.Applied.Prepared.Participant).Distinct().Count() == copy.Count, "Finalized participants must be unique.");
        foreach (var receipt in copy)
            ContractValue.Require(receipt.FinalizeId == finalize.FinalizeId && finalize.Applied.Contains(receipt.Applied),
                "Completion requires the exact finalized participant/result set.", ServiceContractError.IdentityConflict);
        Finalize = finalize; Finalized = copy;
    }
}
