namespace Impact.Server.Domain;

public enum CandidateBiologyAttributeBranch
{
    Unknown,
    OrdinaryLowLevelEmptyCombatEffects
}

public sealed record CandidateBiologyAttributeParameters(
    float DefaultTemplateCriticalDamagePercent, float DefaultTemplateHitRatePercent)
{
    // V15 GetAllMonsterTemplate 0x8832CB/0x8832F9 reads P10=130/P11=0.
    // Equal current parameter values do not prove the current final formula.
    public static CandidateBiologyAttributeParameters V15Defaults { get; } = new(130f, 0f);
}

public sealed record CandidateBiologyAttributes(
    CandidateBiologyCombatDefinition Source, ushort Level,
    int FinalAttack, int FinalCritical, int FinalCriticalDamagePercent,
    int FinalHitRatePercent, int FinalRecover, int FinalDefence);

public static class CandidateBiologyAttributeCalculator
{
    public static CandidateBiologyAttributes Calculate(CandidateBiologyCombatDefinition source,
        ushort level, CandidateBiologyAttributeBranch branch, CandidateBiologyAttributeParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(parameters);
        if (branch != CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects)
            throw new InvalidOperationException("The caller must establish the ordinary empty combat-effects branch.");
        if (source.BiologyClientId == 0 || !source.SupportsOrdinaryTemplate)
            throw new InvalidOperationException("A mapped ordinary biology template is required.");
        // These getters do not scale bases by level. This first adaptation is
        // confined to the same low-level ordinary branch as melee and timing.
        if (level is < 1 or > 100)
            throw new InvalidOperationException("The candidate requires an explicit ordinary level in 1..100.");
        if (!float.IsFinite(parameters.DefaultTemplateCriticalDamagePercent)
            || !float.IsFinite(parameters.DefaultTemplateHitRatePercent))
            throw new ArgumentOutOfRangeException(nameof(parameters), "Finite explicit candidate defaults are required.");

        int attack = EmptyEffectBase(source.AttackBaseRaw, 99999999);
        int critical = EmptyEffectBase(source.CriticalRaw, 99999);
        int recover = EmptyEffectBase(source.RecoverRaw, 99999);
        int defence = EmptyEffectBase(source.DefenceBaseRaw, 99999);
        // The native template loader tests the parsed word, not whether the
        // original token was empty. Explicit zero and empty zero both default.
        float templateCriticalDamage = source.CriticalDamageRaw == 0
            ? parameters.DefaultTemplateCriticalDamagePercent : source.CriticalDamageRaw;
        float templateHit = source.HitRaw == 0
            ? parameters.DefaultTemplateHitRatePercent : source.HitRaw;
        int criticalDamage = EmptyEffectPercent(templateCriticalDamage, 300);
        int hit = EmptyEffectPercent(templateHit, 75);
        return new(source, level, attack, critical, criticalDamage, hit, recover, defence);
    }

    private static int EmptyEffectBase(uint raw, int maximum)
    {
        // Native getters and cvtsi2ss use signed32. The catalog's uint is a
        // storage-width contract, not permission to wrap a business input.
        if (raw > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(raw), "The base does not fit the native signed input.");
        float nativeBase = (int)raw;
        float effectRate = 0f;
        float multiplier = effectRate + 1000f;
        float product = nativeBase * multiplier;
        float scaled = product / 1000f;
        // 0x980D30..0x980D52 and equivalent Critical/Recover/Defence windows:
        // f32 conversion, mulss, divss, __lroundf, then the final signed clamp.
        int rounded = LroundToInt32(scaled);
        return Math.Clamp(rounded, 0, maximum);
    }

    private static int EmptyEffectPercent(float template, int maximum)
    {
        // Hit 0x981413/0x981432; CriticalDamage 0x98189C/0x9818C4.
        // Preserve template + effect then integer equipment + that float.
        float effectContribution = 0f;
        float templateAndEffect = template + effectContribution;
        float equipment = 0f;
        float final = equipment + templateAndEffect;
        return Math.Clamp(LroundToInt32(final), 0, maximum);
    }

    private static int LroundToInt32(float value)
    {
        float rounded = MathF.Round(value, MidpointRounding.AwayFromZero);
        // Native __lroundf returns a signed long before a low32 narrowing.
        // This adaptation explicitly rejects that overflow branch instead of
        // silently wrapping a catalog uint or an out-of-domain float result.
        if (!float.IsFinite(rounded) || rounded < -2147483648f || rounded >= 2147483648f)
            throw new ArgumentOutOfRangeException(nameof(value), "The candidate rounded result does not fit signed32.");
        return (int)rounded;
    }
}
