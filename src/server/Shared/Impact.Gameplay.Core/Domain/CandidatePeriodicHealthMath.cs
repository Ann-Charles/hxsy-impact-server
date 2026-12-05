namespace Impact.Server.Domain;

public sealed record CandidatePeriodicHealthResult(int SignedChange, bool Critical)
{
    public int? CasterRecovery { get; init; }
    public CombatPeriodicElementSkillBonus? ElementSkillBonus { get; init; }
}

// V15 B086C0/B08D28: original5 formula * short(rate*stack) /100,
// lroundf each endpoint, inclusive range, then negative-only critical.
// Attack basis is selected/qualified by the common combat entry, never here.
internal static class CandidatePeriodicHealthMath
{
    public static CandidatePeriodicHealthResult Resolve(CandidateEffectPeriodicHealthAction command,
        int critical, short validLevel, short targetLevel, float criticalDamagePercent,
        float healingPercent, short spellCriticalRevision, short elementCriticalRate,
        short elementCriticalDamage, ICandidateOrdinaryMeleeRandom random,
        float conditionalCriticalRate = 0, int conditionalCriticalDamage = 0, int? attackBasis = null, int criticalDamageLimit = 300,
        int spellGroupPeriodicRate = 0, float healingFlat = 0)
    {
        if (command.Stack == 0 || validLevel <= 0 || targetLevel <= 0 || command.FormulaBasis < 0
            || !float.IsFinite(healingPercent) || healingPercent < 0 || !float.IsFinite(criticalDamagePercent)
            || !float.IsFinite(conditionalCriticalRate) || !float.IsFinite(healingFlat))
            throw new InvalidDataException("periodic-health-input-domain-unavailable");
        if (command.FixedDamageAmount is { } fixedDamage)
        {
            if (fixedDamage <= 0 || command.FixedHealthAmount is not null || command.MinimumRate != 0
                || command.MaximumRate != 0 || command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0
                || command.UsesTargetMaxHp || command.CasterRecoveryRate is not null)
                throw new InvalidDataException("fixed-hp-damage-input-domain-unavailable");
            var amount = checked(fixedDamage * command.Stack);
            _ = CombatDamageMath.Draw(random, 1);
            var fixedCritical = CriticalFactor(critical, validLevel, targetLevel, criticalDamagePercent,
                spellCriticalRevision, elementCriticalRate, elementCriticalDamage, conditionalCriticalRate,
                conditionalCriticalDamage, random, criticalDamageLimit);
            return new(fixedCritical.Critical
                ? -Math.Max(0, CombatDamageMath.Round((float)amount * fixedCritical.Factor / 100f)) : -amount,
                fixedCritical.Critical);
        }
        if (command.FixedHealthAmount is { } fixedRecovery)
        {
            if (fixedRecovery < 0 || command.MinimumRate != 0 || command.MaximumRate != 0
                || command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0
                || command.UsesTargetMaxHp || command.CasterRecoveryRate is not null)
                throw new InvalidDataException("fixed-hp-recovery-input-domain-unavailable");
            // Native HP uses an inclusive range draw even when min == max.
            _ = CombatDamageMath.Draw(random, 1);
            return new(Recovery(checked(fixedRecovery * command.Stack), healingFlat, healingPercent), false);
        }
        if (command.CasterRecoveryRate is { } recovery)
        {
            if (recovery < 0 || command.MinimumRate >= 0 || command.MinimumRate != command.MaximumRate
                || command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0 || command.UsesTargetMaxHp)
                throw new InvalidDataException("periodic-siphon-input-domain-unavailable");
            // B37B73 applies HurtType16 to B5 before its signed coefficient.
            // The caller supplies that selected basis. One critical draw;
            // no range draw, no HOT multiplier on the recovery operation.
            float amount = (float)command.FormulaBasis * command.MinimumRate / 100f * command.Stack;
            var roll = CriticalFactor(critical, validLevel, targetLevel, criticalDamagePercent,
                spellCriticalRevision, elementCriticalRate, elementCriticalDamage, conditionalCriticalRate,
                conditionalCriticalDamage, random, criticalDamageLimit);
            if (roll.Critical)
                amount = -Math.Max(0, CombatDamageMath.Round(-(float)checked((int)amount) * roll.Factor / 100f));
            return new(CombatDamageMath.Round(amount), roll.Critical)
                { CasterRecovery = Math.Max(0, CombatDamageMath.Round(-amount * recovery / 100f)) };
        }
        var candidateNegativeEndpoints = !command.UsesTargetMaxHp
            && CanOrderCandidateNegativeEndpoints(command.EffectKind, command.MinimumRate,
                command.MaximumRate, command.MinimumAttackRate, command.MaximumAttackRate);
        int change = Range(command.FormulaBasis, command.MinimumRate, command.MaximumRate, command.Stack, random,
            candidateNegativeEndpoints);
        if (command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0)
        {
            if (command.MinimumAttackRate == 0 || command.MaximumAttackRate == 0 || attackBasis is null or < 0)
                throw new InvalidDataException("periodic-health-attack-basis-unavailable");
            // Native B08B1B skips the second draw when the basis is zero.
            if (attackBasis > 0) change = checked(change + Range(attackBasis.Value,
                command.MinimumAttackRate, command.MaximumAttackRate, command.Stack, random));
        }
        // V15 B08BCE/B08BFF precedes the critical branch at B08C61.
        // Group17 changes the combined signed range with integer division,
        // independently of direct damage and received HurtType16.
        change = checked(change + (int)((long)change * spellGroupPeriodicRate / 100));
        if (change >= 0) return new(Recovery(change, healingFlat, healingPercent), false);
        var resolved = CriticalFactor(critical, validLevel, targetLevel, criticalDamagePercent,
            spellCriticalRevision, elementCriticalRate, elementCriticalDamage, conditionalCriticalRate,
            conditionalCriticalDamage, random, criticalDamageLimit);
        return resolved.Critical
            ? new(-Math.Max(0, CombatDamageMath.Round(-(float)change * resolved.Factor / 100f)), true)
            : new(change, false);
    }

    // Current2038 supplies a fixed amount, independently of2039 percentage.
    // This is a local arithmetic-stage candidate: no damage/siphon branch calls
    // it, and a negative adjustment can reduce recovery only as far as zero.
    internal static int Recovery(int amount, float flat, float percent)
        => CombatDamageMath.Round(Math.Max(0f, amount + flat) * percent / 100f);

    private static (bool Critical, int Factor) CriticalFactor(int critical, short validLevel, short targetLevel,
        float criticalDamagePercent, short spellCriticalRevision, short elementCriticalRate,
        short elementCriticalDamage, float conditionalCriticalRate, int conditionalCriticalDamage,
        ICandidateOrdinaryMeleeRandom random, int criticalDamageLimit)
    {
        float level = Math.Min(validLevel, targetLevel);
        float demand = Math.Clamp((level * level + 30f) / 20f, 0f, 280f);
        float rate = Math.Clamp(critical / demand, 0f, 100f) + spellCriticalRevision + elementCriticalRate + conditionalCriticalRate;
        var threshold = Math.Clamp(CombatDamageMath.Round(rate * 100f), 0, 10000);
        var isCritical = threshold > CombatDamageMath.Draw(random, 10000);
        if (!isCritical) return (false, 100);
        int factor = checked((int)criticalDamagePercent + elementCriticalDamage + conditionalCriticalDamage);
        if (factor > Math.Max(100, criticalDamageLimit)) factor = Math.Max(100, criticalDamageLimit);
        else if (factor <= 99) factor = 100;
        return (true, factor);
    }

    // Current3001 has repeated negative endpoint vectors such as(-100,-200),
    // with zero attack/extra terms. This local candidate admits that complete
    // damage category without rewriting source values or changing their sign.
    // The decoder separately retains its positive-period and extra-term gates.
    internal static bool CanOrderCandidateNegativeEndpoints(uint effectKind, short first, short second,
        short attackFirst, short attackSecond)
        => effectKind == 2 && first < 0 && second < first && attackFirst == 0 && attackSecond == 0;

    private static int Range(int basis, short lower, short upper, ushort stack, ICandidateOrdinaryMeleeRandom random,
        bool orderCandidateNegativeEndpoints = false)
    {
        if (lower < 0 && upper > 0)
            throw new InvalidDataException("periodic-health-signed-range-unqualified");
        var minimum = CombatDamageMath.Round((float)basis * checked((short)(lower * stack)) / 100f);
        var maximum = CombatDamageMath.Round((float)basis * checked((short)(upper * stack)) / 100f);
        if (orderCandidateNegativeEndpoints && maximum < minimum) (minimum, maximum) = (maximum, minimum);
        if (maximum < minimum || maximum - (long)minimum > short.MaxValue)
            throw new InvalidDataException("periodic-health-range-overflow-unqualified");
        return checked(minimum + CombatDamageMath.Draw(random, checked(maximum - minimum + 1)));
    }
}
