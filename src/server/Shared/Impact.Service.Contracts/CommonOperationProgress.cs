namespace Impact.Service.Contracts;

// Pure state constraints reused by the owner/coordinator journals. It neither runs a
// handler nor keeps a decision log; clocks/TTL are deliberately not inputs.
public sealed record CommonOperationProgress
{
    public CommonOperationIdentity Identity { get; }
    public CommonOperationPhase Phase { get; }
    public CommonOperationPhase LastCertainPhase { get; }
    public DurableCommitReference? DurableCommit { get; }

    public CommonOperationProgress(CommonOperationIdentity identity, CommonOperationPhase phase,
        CommonOperationPhase lastCertainPhase, DurableCommitReference? durableCommit)
    {
        ArgumentNullException.ThrowIfNull(identity); ContractValue.Enum(phase); ContractValue.Enum(lastCertainPhase);
        ContractValue.Require(lastCertainPhase != CommonOperationPhase.Resolving
            && (phase == CommonOperationPhase.Resolving || phase == lastCertainPhase)
            && (phase != CommonOperationPhase.Resolving
                || lastCertainPhase is not (CommonOperationPhase.Finalized or CommonOperationPhase.Aborted)),
            "Resolving must retain a nonterminal certain phase.");
        if (durableCommit is not null) identity.RequireCommit(durableCommit);
        if (lastCertainPhase is CommonOperationPhase.CommitDecided or CommonOperationPhase.AppliedBoth
            or CommonOperationPhase.FinalizeDecided or CommonOperationPhase.Finalized) identity.RequireCommit(durableCommit);
        ContractValue.Require(durableCommit is null || lastCertainPhase is not (CommonOperationPhase.AbortDecided or CommonOperationPhase.Aborted),
            "A durable commit cannot be forgotten or declared aborted.", ServiceContractError.InvalidTransition);
        Identity = identity; Phase = phase; LastCertainPhase = lastCertainPhase; DurableCommit = durableCommit;
    }

    public static CommonOperationProgress Admitted(CommonOperationIdentity identity)
        => new(identity, CommonOperationPhase.Admitted, CommonOperationPhase.Admitted, null);

    public CommonOperationProgress Advance(CommonOperationPhase next, DurableCommitReference? observedCommit = null)
    {
        ContractValue.Enum(next);
        if (observedCommit is not null) Identity.RequireCommit(observedCommit);
        ContractValue.Require(DurableCommit is null || observedCommit is null || DurableCommit.SameDecisionAs(observedCommit),
            "The original strict durable decision cannot change.", ServiceContractError.IdentityConflict);
        var committed = DurableCommit ?? observedCommit;
        if (next == CommonOperationPhase.Resolving)
        {
            ContractValue.Require(LastCertainPhase is not (CommonOperationPhase.Finalized or CommonOperationPhase.Aborted),
                "A completed operation cannot regress to an unresolved execution phase.", ServiceContractError.InvalidTransition);
            return new(Identity, next, LastCertainPhase, committed);
        }
        ContractValue.Require(Allowed(LastCertainPhase, next), "The operation would skip qualification or undo a fixed decision.", ServiceContractError.InvalidTransition);
        ContractValue.Require(committed is null || next is not (CommonOperationPhase.AbortDecided or CommonOperationPhase.Aborted),
            "Committed cannot become Abort during timeout/resolution.", ServiceContractError.InvalidTransition);
        if (next == CommonOperationPhase.CommitDecided) Identity.RequireCommit(committed);
        return new(Identity, next, next, committed);
    }

    private static bool Allowed(CommonOperationPhase previous, CommonOperationPhase next)
        => previous == next || ((previous, next) switch
        {
            (CommonOperationPhase.Admitted, CommonOperationPhase.Preparing or CommonOperationPhase.AbortDecided) => true,
            (CommonOperationPhase.Preparing, CommonOperationPhase.Prepared or CommonOperationPhase.AbortDecided) => true,
            (CommonOperationPhase.Prepared, CommonOperationPhase.CommitDecided or CommonOperationPhase.AbortDecided) => true,
            (CommonOperationPhase.CommitDecided, CommonOperationPhase.AppliedBoth) => true,
            (CommonOperationPhase.AppliedBoth, CommonOperationPhase.FinalizeDecided) => true,
            (CommonOperationPhase.FinalizeDecided, CommonOperationPhase.Finalized) => true,
            (CommonOperationPhase.AbortDecided, CommonOperationPhase.Aborted) => true,
            _ => false
        });
}
