namespace Impact.Server.Domain;

// FinalMeleeDamage is the qualified main-weapon result, not an arbitrary
// choice between the two current UI weapon caches. No current-profile bridge
// exists until weapon selection, target Dodge and resource policy are mapped.
public sealed record CandidatePlayerMeleeAttacker(byte Level, int FinalMeleeDamage,
    int FinalCritical, int FinalCriticalDamagePercent, int FinalHitRatePercent,
    short HitRateExtension, int EquipmentWave)
{
    public int CriticalDamageLimit { get; init; } = 300;
    public short AgainstTargetRate { get; init; }
    public CandidatePlayerOutgoingDamage? OutgoingDamage { get; init; }
    public float CriticalChanceBonus { get; init; }
    public int CriticalDamageBonus { get; init; }
    public float WeaponDamageRate { get; init; }
}

public sealed record CandidatePlayerMeleeTarget(byte Level, short ValidLevel,
    int FinalDefence, int FinalDodge)
{
    public float DodgeRateExtra { get; init; }
    public float DodgeCapExtra { get; init; }
    public float DodgeOverflowDivisor { get; init; }
}

public enum CandidatePlayerMeleeBranch
{
    Unknown,
    NormalPlayerToOrdinaryBiologyEmptyCombatEffects
}

public sealed record CandidatePlayerMeleeParameters(float BaseHitPercent,
    float DefenceOverflowCap, float DefenceOverflowStep, float AwakeningLevelThreshold)
{
    // V15 P12/P834/P835/P915. P12 is absent from the current reference DB.
    public static CandidatePlayerMeleeParameters V15Defaults { get; } = new(100, 5, 3.5f, 100);
}

public sealed record CandidatePlayerMeleeRates(float SharedDemand, float DodgePercent,
    int HitThreshold, short SignedHitThreshold, float CriticalPercent,
    int CriticalThreshold, short SignedCriticalThreshold, float DefenceReducePercent,
    float LevelOffset, int CriticalDamageFactor);

public sealed record CandidatePlayerMeleeDamageResult(CandidateOrdinaryMeleeOutcome Outcome,
    int ResolvedDamage, int PhysicalDamage, CandidatePlayerMeleeRates Rates,
    int HitRoll, int? MinimumDamageRoll, int? CriticalRoll);

// V15 9C6390/985B80/9899D0/97FC40, with independently supplied final inputs.
// This pure candidate performs no cooldown, durability, HP, threat or transport.
internal static class CandidatePlayerMeleeDamage
{
    public static CandidatePlayerMeleeDamageResult Resolve(CandidatePlayerMeleeAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerMeleeBranch branch,
        CandidatePlayerMeleeParameters parameters, ICandidateOrdinaryMeleeRandom random)
    {
        Validate(attacker, target, branch, parameters, random);
        float level = Math.Min(attacker.Level, target.Level);
        float square = level * level;
        float biased = square + 30f;
        float demand = Math.Clamp(biased / 20f, 0f, 280f);
        float dodge = CandidateDodgeRate.Resolve(target.FinalDodge, demand, target.DodgeRateExtra,
            target.DodgeCapExtra, target.DodgeOverflowDivisor);
        float hitBase = parameters.BaseHitPercent + (float)attacker.FinalHitRatePercent;
        float afterDodge = hitBase - dodge;
        float extended = afterDodge + (float)attacker.HitRateExtension;
        int hitThreshold = CandidateHitRatePolicy.Threshold(extended);
        short signedHit = unchecked((short)hitThreshold);
        float criticalPercent = Math.Clamp((float)attacker.FinalCritical / demand, 0f, 100f);
        criticalPercent += attacker.CriticalChanceBonus;
        int criticalThreshold = Math.Clamp(Round(criticalPercent * 100f), 0, 10000);
        short signedCritical = unchecked((short)criticalThreshold);

        float defenceRatio = (float)target.FinalDefence / demand;
        float reduce = Math.Clamp(defenceRatio, 0f, 75f);
        if (defenceRatio >= 75f)
        {
            float thresholdDefence = demand * 75f;
            float denominator = demand * MathF.Max(parameters.DefenceOverflowStep, 1f);
            float excess = (float)target.FinalDefence - thresholdDefence;
            float overflow = excess / denominator;
            reduce = 75f + MathF.Min(parameters.DefenceOverflowCap, MathF.Max(0f, overflow));
        }
        float difference = attacker.Level - target.ValidLevel;
        float offset = Math.Clamp(difference * .25f, -10f, 10f);
        int criticalFactor = Math.Clamp(checked(attacker.FinalCriticalDamagePercent + attacker.CriticalDamageBonus), 100, Math.Max(100, attacker.CriticalDamageLimit));
        var rates = new CandidatePlayerMeleeRates(demand, dodge, hitThreshold, signedHit,
            criticalPercent, criticalThreshold, signedCritical, reduce, offset, criticalFactor);

        int hitRoll = Draw(random, 10000);
        // Character 9C6390 uses signed-word >. Equality misses, including 0.
        if (signedHit <= hitRoll)
            return new(CandidateOrdinaryMeleeOutcome.Miss, 0, 0, rates, hitRoll, null, null);

        // Wave0 retains the f32 100*damage/100 stages. The player overload
        // has no mob max(25, ...) floor and uses a different multiplication order.
        float product = 100f * (float)attacker.FinalMeleeDamage;
        float baseDamage = product / 100f;
        float afterReduce = 100f - reduce;
        float doubledOffset = offset + offset;
        float factor = afterReduce + doubledOffset;
        float scaled = factor * baseDamage;
        float hundred = scaled * 100f;
        int physicalDamage = Round(hundred / 10000f);
        // V15 982760 target-element stage, before minimum/critical; no P440 cap.
        if (attacker.AgainstTargetRate != 0)
        {
            int extra = unchecked(attacker.AgainstTargetRate * physicalDamage);
            physicalDamage = Round((float)physicalDamage + (float)extra / 100f);
        }
        if (attacker.WeaponDamageRate != 0)
            physicalDamage = Round((float)physicalDamage * ((attacker.WeaponDamageRate + 100f) / 100f));
        int? minimumRoll = null;
        if (physicalDamage <= 4)
        {
            minimumRoll = Draw(random, 4);
            physicalDamage = minimumRoll.Value + 1;
        }
        // Explicit empty weapon/attribute/PVP effects and low-level awakening
        // qualify the three remaining native multipliers as identity operations.
        int criticalRoll = Draw(random, 10000);
        if (signedCritical <= criticalRoll)
            return new(CandidateOrdinaryMeleeOutcome.Hit, attacker.OutgoingDamage?.Apply(physicalDamage) ?? physicalDamage, physicalDamage,
                rates, hitRoll, minimumRoll, criticalRoll);

        long numerator = (long)physicalDamage * criticalFactor;
        float floatNumerator = numerator;
        int resolved = Round(floatNumerator / 100f);
        resolved = attacker.OutgoingDamage?.Apply(resolved) ?? resolved;
        return new(CandidateOrdinaryMeleeOutcome.Critical, resolved, physicalDamage,
            rates, hitRoll, minimumRoll, criticalRoll);
    }

    private static int Round(float value)
        => CombatDamageMath.Round(value);

    private static int Draw(ICandidateOrdinaryMeleeRandom random, int bound)
        => CombatDamageMath.Draw(random, bound);

    private static void Validate(CandidatePlayerMeleeAttacker attacker, CandidatePlayerMeleeTarget target,
        CandidatePlayerMeleeBranch branch, CandidatePlayerMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(random);
        attacker.OutgoingDamage?.Validate();
        if (branch != CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects)
            throw new InvalidOperationException("Ordinary player/biology types, empty effects and unprotected normal state must be established.");
        if (attacker.EquipmentWave != 0)
            throw new InvalidOperationException("Nonzero or unknown equipment wave requires its separate random mapping.");
        if (!float.IsFinite(parameters.BaseHitPercent) || parameters.BaseHitPercent < 0
            || !float.IsFinite(parameters.DefenceOverflowCap) || parameters.DefenceOverflowCap < 0
            || !float.IsFinite(parameters.DefenceOverflowStep)
            || !float.IsFinite(parameters.AwakeningLevelThreshold)
            || parameters.AwakeningLevelThreshold is < 1 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Finite explicit candidate parameters are required.");
        int threshold = (int)parameters.AwakeningLevelThreshold;
        if (attacker.Level is < 1 or > 100 || target.Level is < 1 or > 100
            || target.ValidLevel is < 1 or > 100 || attacker.Level > threshold || target.Level > threshold)
            throw new InvalidOperationException("Only explicitly qualified ordinary levels in 1..100 are supported.");
        if (attacker.FinalMeleeDamage is < 0 or > 99999999 || attacker.FinalCritical is < 0 or > 99999
            || attacker.FinalHitRatePercent is < -50 or > CandidateHitRatePolicy.MaximumFinalHitRate)
            throw new ArgumentOutOfRangeException(nameof(attacker), "Final player attributes exceed the supported ordinary ranges.");
        if (target.FinalDefence is < 0 or > 99999 || target.FinalDodge is < 0 or > 99999 || !float.IsFinite(target.DodgeRateExtra))
            throw new ArgumentOutOfRangeException(nameof(target), "Explicit final biology defence and dodge are required.");
    }
}
