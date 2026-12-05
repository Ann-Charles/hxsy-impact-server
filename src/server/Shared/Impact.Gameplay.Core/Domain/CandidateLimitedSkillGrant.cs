namespace Impact.Server.Domain;

// Current macro2006 input: skill, number of successful uses, four reserved
// zeros. The per-instance budget/refresh/consume policy is a local adaptation.
public sealed record CandidateLimitedSkillGrant(int SourceSlot, ushort SkillId, ushort Uses);
public sealed record CandidateLimitedSkillSource(CombatEffectEntity Owner, Guid Instance, int SourceSlot, ushort SkillId,
    ushort ExpectedRemaining, long BudgetVersion)
{
    public Guid AdmissionOperationId { get; init; }
    public TimeSpan QualifiedAt { get; init; }
}
