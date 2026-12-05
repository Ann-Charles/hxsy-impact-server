namespace Impact.Server.Domain;

// HP is still uncommitted while the adapter qualifies the complete graph.
// HpAfter is the state at the native post-damage effect phase, including zero
// on a lethal cut. Admission for that state remains the adapter's obligation.
public sealed record ScenePlayerSkillEffectContext(ScenePlayerTargetSkillPlan Plan,
    int SliceIndex, TimeSpan At, uint HpBefore, uint HpAfter)
{
    public bool ApplyCasterDisplacement { get; init; } = true;
}

// V15 OnHitLife AA2565 precedes OnHitLfeEffect AA25C7; the exact-name
// hitkey flag, not the independent first-cut flag, controls this phase.
// Prepare must only stage a runtime proposal, without persistence or transport.
// AreaBatchQualified explicitly qualifies this existing planner's pre-resolved
// per-target damage and separate effect RNG order. Native NotifyHitToOthers
// interleaves targets; source-changing effects or a shared random stream need
// an ordered executor before that qualification can be supplied in production.
public sealed record ScenePlayerSkillEffectSource(
    Func<IReadOnlyList<ScenePlayerSkillEffectContext>, CandidateEffectBatchProposal?> Prepare,
    string Provenance, bool AreaBatchQualified = false);

public static class CandidatePlayerSkillEffectTiming
{
    // V15 D0DF90 compares exact hit/hit_l/hit_r/fhit strings. D0E1EA
    // points one byte inside "_fhit", so "_fhit" itself is not this key.
    // The current Motion name is preserved; the V15 control is a candidate.
    public static bool IsEffectKey(string name) => name is "hit" or "hit_l" or "hit_r" or "fhit";
}
