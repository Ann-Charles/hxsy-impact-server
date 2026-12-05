namespace Impact.Server.Domain;

public sealed record CandidateOrdinaryMeleeAttacker(
    byte Level, int FinalAttack, int FinalCritical, int FinalCriticalDamagePercent,
    int FinalHitRatePercent, int Wave)
{
    public int CriticalDamageLimit { get; init; } = 300;
    public float CriticalChanceBonus { get; init; }
    public int CriticalDamageBonus { get; init; }
}

// Level feeds the rate denominators. ValidLevel separately feeds the physical
// level offset. The caller must map these final player attributes explicitly.
public sealed record CandidateOrdinaryMeleeTarget(
    byte Level, short ValidLevel, int FinalDefence, int FinalDodge)
{
    public float DodgeRateExtra { get; init; }
    public float DodgeCapExtra { get; init; }
    public float DodgeOverflowDivisor { get; init; }
}

public enum CandidateOrdinaryMeleeBranch
{
    Unknown,
    OrdinaryMobToPlayerEmptyCombatEffects,
    BiologyToBiologyQualifiedPhysicalCandidate
}

public enum CandidateOrdinaryMeleeTargetState
{
    Unknown,
    NormalNonAwakenedNonImmune
}

public sealed record CandidateOrdinaryMeleeEligibility(
    CandidateOrdinaryMeleeBranch Branch, CandidateOrdinaryMeleeTargetState TargetState);

public sealed record CandidateOrdinaryMeleeParameters(
    float BaseHitPercent, float DefenceOverflowCap, float DefenceOverflowStep,
    float AwakeningLevelThreshold)
{
    // V15 S_Parameter: P12=100, P834=5, P835=3.5, P915=100.
    // The current data has no P12; this is an explicit reference policy.
    public static CandidateOrdinaryMeleeParameters V15Defaults { get; } = new(100, 5, 3.5f, 100);

    public string Interpretation =>
        "V15 candidate P12/P834/P835/P915; formulas 0x985B70/0x9854E0/0x988230. Not a confirmed Impact damage formula.";
}

public interface ICandidateOrdinaryMeleeRandom
{
    // A server-supplied bounded draw, never a damage or roll from a client.
    int Next(int exclusiveUpperBound);
}

// These business outcomes are not current wire flags or the V15 result mask.
public enum CandidateOrdinaryMeleeOutcome
{
    Miss,
    Hit,
    Critical
}

public sealed record CandidateOrdinaryMeleeRates(
    float AttackerDemand, float TargetDemand, float DodgePercent,
    int HitThreshold, short SignedHitThreshold, float CriticalPercent,
    int CriticalThreshold, short SignedCriticalThreshold,
    float DefenceReducePercent, float LevelOffset, int CriticalDamageFactor);

public sealed record CandidateOrdinaryMeleeDamageResult(
    CandidateOrdinaryMeleeOutcome Outcome, int ResolvedDamage, int PhysicalDamage,
    CandidateOrdinaryMeleeRates Rates, int HitRoll, int? MinimumDamageRoll, int? CriticalRoll);

internal static class CandidateOrdinaryMeleeDamage
{
    public static CandidateOrdinaryMeleeDamageResult Resolve(
        CandidateOrdinaryMeleeAttacker attacker, CandidateOrdinaryMeleeTarget target,
        CandidateOrdinaryMeleeEligibility eligibility, CandidateOrdinaryMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random)
    {
        Validate(attacker, target, eligibility, parameters, random);
        float attackerDemand = Demand(attacker.Level);
        float targetDemand = Demand(target.Level);
        float dodge = CandidateDodgeRate.Resolve(target.FinalDodge, targetDemand, target.DodgeRateExtra,
            target.DodgeCapExtra, target.DodgeOverflowDivisor);
        float hitBeforeDodge = parameters.BaseHitPercent + (float)attacker.FinalHitRatePercent;
        float hitPercent = hitBeforeDodge - dodge;
        int hitThreshold = CandidateHitRatePolicy.Threshold(hitPercent);
        short signedHit = unchecked((short)hitThreshold);
        float criticalPercent = Math.Clamp((float)attacker.FinalCritical / attackerDemand, 0f, 100f);
        criticalPercent += attacker.CriticalChanceBonus;
        float criticalUnits = criticalPercent * 100f;
        int criticalThreshold = Math.Clamp(LroundToInt32(criticalUnits), 0, 10000);
        short signedCritical = unchecked((short)criticalThreshold);

        float defenceRatio = (float)target.FinalDefence / targetDemand;
        float reduce = Math.Clamp(defenceRatio, 0f, 75f);
        if (defenceRatio >= 75f)
        {
            float thresholdDefence = targetDemand * 75f;
            float step = MathF.Max(parameters.DefenceOverflowStep, 1f);
            float overflowDenominator = targetDemand * step;
            float excessDefence = (float)target.FinalDefence - thresholdDefence;
            float overflow = excessDefence / overflowDenominator;
            float extraReduce = MathF.Min(parameters.DefenceOverflowCap, MathF.Max(0f, overflow));
            reduce = 75f + extraReduce;
        }
        int levelDifference = attacker.Level - target.ValidLevel;
        float levelOffset = levelDifference >= 0 ? 0f : Math.Clamp((float)levelDifference * .5f, -40f, -1f);
        int criticalFactor = Math.Clamp(checked(attacker.FinalCriticalDamagePercent + attacker.CriticalDamageBonus), 100, Math.Max(100, attacker.CriticalDamageLimit));
        var rates = new CandidateOrdinaryMeleeRates(attackerDemand, targetDemand, dodge,
            hitThreshold, signedHit, criticalPercent, criticalThreshold, signedCritical,
            reduce, levelOffset, criticalFactor);

        int hitRoll = Draw(random, 10000);
        // CBiology::Attack 0x93D804 compares signed words with jge, including
        // equality. A zero critical threshold can likewise win against roll 0.
        if (signedHit < hitRoll)
            return new(CandidateOrdinaryMeleeOutcome.Miss, 0, 0, rates, hitRoll, null, null);

        // Wave == 0 is the confirmed 0x9882B3 branch. Do not replace an unknown
        // or nonzero wave with zero; Validate rejects it before consuming RNG.
        float waveMultiplier = 100f;
        float attackProduct = waveMultiplier * (float)attacker.FinalAttack;
        float baseDamage = attackProduct / 100f;
        float afterReduce = 100f - reduce;
        float doubledOffset = levelOffset + levelOffset;
        float percentage = MathF.Max(25f, afterReduce + doubledOffset);
        float scaledBase = .000099999997f * baseDamage;
        float reduced = scaledBase * percentage;
        float physicalUnits = reduced * 100f;
        int physicalDamage = LroundToInt32(physicalUnits);
        int? minimumRoll = null;
        if (physicalDamage <= 4)
        {
            minimumRoll = Draw(random, 4);
            physicalDamage = minimumRoll.Value + 1;
        }
        // PhysicalAttributeDamage and PVPDamageReduce return the input for
        // mob11 -> player7. Biology-to-biology reuses this bounded physical
        // algebra as an explicit candidate; PVP/awakening remain excluded.
        int criticalRoll = Draw(random, 10000);
        if (signedCritical < criticalRoll)
            return new(CandidateOrdinaryMeleeOutcome.Hit, physicalDamage, physicalDamage,
                rates, hitRoll, minimumRoll, criticalRoll);

        // 0x97FD2C sign-extends damage; 0x97FD2F uses signed 64-bit imul.
        // Convert that product to float32, divide by 100, then __lroundf.
        long criticalNumerator = (long)physicalDamage * criticalFactor;
        float floatNumerator = criticalNumerator;
        float criticalDamage = floatNumerator / 100f;
        int resolved = LroundToInt32(criticalDamage);
        return new(CandidateOrdinaryMeleeOutcome.Critical, resolved, physicalDamage,
            rates, hitRoll, minimumRoll, criticalRoll);
    }

    private static float Demand(byte level)
    {
        float floatLevel = level;
        float square = floatLevel * floatLevel;
        float biased = square + 30f;
        float ratio = biased / 20f;
        return Math.Clamp(ratio, 0f, 280f);
    }

    private static int LroundToInt32(float value)
        => CombatDamageMath.Round(value);

    private static int Draw(ICandidateOrdinaryMeleeRandom random, int bound)
        => CombatDamageMath.Draw(random, bound);

    private static void Validate(CandidateOrdinaryMeleeAttacker attacker, CandidateOrdinaryMeleeTarget target,
        CandidateOrdinaryMeleeEligibility eligibility, CandidateOrdinaryMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(eligibility);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(random);
        if (eligibility.Branch is not (CandidateOrdinaryMeleeBranch.OrdinaryMobToPlayerEmptyCombatEffects
            or CandidateOrdinaryMeleeBranch.BiologyToBiologyQualifiedPhysicalCandidate)
            || eligibility.TargetState != CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune)
            throw new InvalidOperationException("Unknown or complex effects, entity types, awakening and immunity are unsupported.");
        if (attacker.Wave != 0)
            throw new InvalidOperationException("Nonzero damage wave needs its native random/FPREM input mapping.");
        if (!float.IsFinite(parameters.BaseHitPercent) || parameters.BaseHitPercent < 0
            || !float.IsFinite(parameters.DefenceOverflowCap) || parameters.DefenceOverflowCap < 0
            || !float.IsFinite(parameters.DefenceOverflowStep)
            || !float.IsFinite(parameters.AwakeningLevelThreshold)
            || parameters.AwakeningLevelThreshold is < 1 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Finite supported candidate parameters are required.");
        int threshold = (int)parameters.AwakeningLevelThreshold;
        if (attacker.Level is < 1 or > 100 || target.Level is < 1 or > 100
            || target.ValidLevel is < 1 or > 100 || attacker.Level > threshold || target.Level > threshold)
            throw new InvalidOperationException("The first candidate supports only mapped ordinary levels without awakening demand.");
        if (attacker.FinalAttack is < 0 or > 99999999 || attacker.FinalCritical is < 0 or > 99999
            || attacker.FinalHitRatePercent is < 0 or > CandidateHitRatePolicy.MaximumFinalHitRate)
            throw new ArgumentOutOfRangeException(nameof(attacker), "Explicit final biology attributes must be in their native ordinary ranges.");
        if (target.FinalDefence < 0 || target.FinalDodge < 0 || !float.IsFinite(target.DodgeRateExtra))
            throw new ArgumentOutOfRangeException(nameof(target), "Explicit final player defence and dodge cannot be negative.");
    }
}
