namespace Impact.Server.Domain;

// Captured at the native post-damage effect phase. The basis is the resolved
// whole attack total before hit allocation/HP clamping, not remaining HP.
public sealed record CandidateEffectAttackContext(CombatEffectEntity Caster, CombatEffectEntity Target,
    int ResolvedDamage, CandidateOrdinaryMeleeOutcome Outcome, uint HpAfter)
{
    public bool CanReceiveDamage { get; init; } = true;
    // Optional separate hit receipt; multi-stroke retains ResolvedDamage.
    public int? ActualDamage { get; init; }
    // Optional producer-owned cut identity. No caller invents a wire field
    // when its attack source does not expose a cast/slice receipt.
    public uint? CastId { get; init; }
    public int? SliceIndex { get; init; }
    public CurrentTargetedSkillDefinition? SpellSource { get; init; }
    internal CandidateGeneratedBiologySpellCast? GeneratedBiologySpell { get; init; }
    public CandidateEffectSkillOrigin? SkillOrigin { get; init; }
    public ushort ReferenceLevel { get; init; }
    // Only outgoing proc re-entry is suppressed. Incoming protections retain
    // their normal committed-hit hook at every depth.
    public int OutgoingProcDepth { get; init; }
}
public sealed record CandidateMultiStrokePart(ushort ProbabilityPercent, double DamagePercent);
public sealed record MultiStrokeDamageRequest(int ResolvedDamage, ushort Stack,
    IReadOnlyList<CandidateMultiStrokePart> Parts) : CombatDamageRequest<IEnumerable<int>>;

internal static class CandidateMultiStrokeDamage
{
    // V15 B1B91E..B1BA80: strict probability, cascading failure, float32
    // coefficient and truncation. A successful zero-damage part is retained.
    internal static IEnumerable<int> Resolve(MultiStrokeDamageRequest request, ICandidateOrdinaryMeleeRandom random)
    {
        if (request.ResolvedDamage < 0 || request.Stack is 0 or > (ushort)short.MaxValue
            || request.Parts.Count != 3 || request.Parts.Any(p => p.ProbabilityPercent > 100
                || !double.IsFinite(p.DamagePercent) || p.DamagePercent is < 0 or > 999))
            throw new InvalidDataException("multi-stroke-damage-inputs-invalid");
        foreach (var part in request.Parts)
        {
            var roll = random.Next(100);
            if (roll is < 0 or >= 100) throw new InvalidDataException("multi-stroke-random-out-of-range");
            var probability = unchecked((short)(part.ProbabilityPercent * request.Stack));
            if (probability <= roll) break;
            var coefficient = (float)(part.DamagePercent / 100d);
            var amount = request.ResolvedDamage * coefficient;
            if (!float.IsFinite(amount) || amount >= 2147483648f)
                throw new InvalidDataException("multi-stroke-damage-overflow");
            yield return checked((int)amount);
        }
    }
}
