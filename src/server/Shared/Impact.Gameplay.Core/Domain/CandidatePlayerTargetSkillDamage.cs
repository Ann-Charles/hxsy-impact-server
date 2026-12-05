namespace Impact.Server.Domain;

public sealed record CandidatePlayerSkillAttacker(byte Level, short ValidLevel, int FinalMagicDamage,
    int FinalCritical, int FinalCriticalDamagePercent, int FinalHitRatePercent, short HitRateExtension);

// Names describe the V15 business inputs. The caller must independently map
// each current Spell/Formula field and qualify the selected learned reference.
public sealed record CandidatePlayerSkillDamageInputs(short AttackOffset, ushort Damage,
    int OnceDamage, short InaccuracyRate, short Attribute, short HitRateRevision,
    short CriticalRateRevision, ushort AttrPlus, ushort AttrPlusRate)
{
    public int CriticalDamageLimit { get; init; } = 300;
    public byte SkillAspect { get; init; }
    public uint SkillWeaponMask { get; init; }
    internal float ReceivedWeaponSkillRate { get; init; }
    internal float AspectDamageBonus { get; init; }
    internal float AspectDamageReduction { get; init; }
    public CandidatePlayerSkillElementModifiers? ElementModifiers { get; init; }
    public CandidatePlayerOutgoingDamage? OutgoingDamage { get; init; }
    public CandidatePlayerSkillBaseDamageModifiers? BaseDamageModifiers { get; init; }
    public CombatAttributeReadStamp? AttributeStamp { get; internal init; }
    public CombatAttributeReadStamp? TargetAttributeStamp { get; internal init; }
    internal PlayerIncomingConditionalAttributes? TargetIncoming { get; init; }
    public float CriticalChanceBonus { get; internal init; }
    public int CriticalDamageBonus { get; internal init; }
    public int? CompiledMagicDamage { get; internal init; }
    public PlayerOffensiveCacheSnapshot? CompiledOffensive { get; internal init; }
    public int? CompiledCriticalDamage { get; internal init; }
    public int ReceivedSpellGroupRate { get; init; }
    public int SpellGroupDamageRate { get; init; }
    public bool BackAttack { get; init; }
    public CombatElementSelection? ElementSelection { get; init; }
}

public enum CandidatePlayerTargetSkillBranch
{
    Unknown,
    NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
    NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
    NormalPlayerToOrdinaryBiologyQualifiedBaseDamage,
    OrdinaryBiologyToNormalPlayerEmptyCombatEffects,
    OrdinaryBiologyToNormalPlayerQualifiedElementEffects
}

public sealed record CandidatePlayerTargetSkillDamageResult(CandidateOrdinaryMeleeOutcome Outcome,
    int ResolvedDamage, int NonCriticalDamage, float BaseDamage, float FluctuatedDamage,
    float DefenceReducePercent, float LevelOffset, int HitThreshold, short SignedHitThreshold,
    int CriticalThreshold, int CriticalDamageFactor, int HitRoll, int? InaccuracyRoll,
    int? MinimumDamageRoll, int? CriticalRoll)
{
    public CandidatePlayerSkillDamageInputs? Inputs { get; internal init; }
    public bool BackAttack { get; init; }
}

// V15 985B80 -> 9878D0 -> 985E60/986890/97EA40 -> 984FA0/982970.
// Other combat-effect arrays/groups and normal low-level player/mob types are
// explicit branch qualifications, never inferred from an unknown field being 0.
// The qualified base branch replaces group kind2/element flat identities only;
// post-defence groups, hit modifiers and other effect stages remain separate.
// No resource, cooldown, target geometry or HP mutation takes place here.
internal static class CandidatePlayerTargetSkillDamage
{
    public static CandidatePlayerTargetSkillDamageResult Resolve(CandidatePlayerSkillAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerSkillDamageInputs spell,
        CandidatePlayerTargetSkillBranch branch, CandidatePlayerMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random) => ResolveCore(attacker, target, spell, branch, parameters, random, true);

    // CEC_Damage AE8D34 calls CalculateMagicSkillDamage directly, then rolls
    // critical. Its already-qualified effect target has no second hit roll.
    public static CandidatePlayerTargetSkillDamageResult ResolveEffectDamage(CandidatePlayerSkillAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerSkillDamageInputs effect,
        CandidatePlayerTargetSkillBranch branch, CandidatePlayerMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random) => ResolveCore(attacker, target, effect, branch, parameters, random, false);

    private static CandidatePlayerTargetSkillDamageResult ResolveCore(CandidatePlayerSkillAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerSkillDamageInputs spell,
        CandidatePlayerTargetSkillBranch branch, CandidatePlayerMeleeParameters parameters,
        ICandidateOrdinaryMeleeRandom random, bool performHitCheck)
    {
        Validate(attacker, target, spell, branch, parameters, random);
        var biology = branch is CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerEmptyCombatEffects
            or CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerQualifiedElementEffects;
        // Effect damage uses the native null-Spell path. Spell-only additions
        // must not leak into it through a copied skill input snapshot.
        if (!performHitCheck && (spell.BaseDamageModifiers is not null || spell.AttrPlus != 0 || spell.AttrPlusRate != 0
            || spell.ReceivedSpellGroupRate != 0))
            throw new InvalidOperationException("Null-Spell effect damage cannot carry Spell-only base additions.");
        float level = biology ? target.Level : Math.Min(attacker.ValidLevel, target.ValidLevel);
        float demand = Math.Clamp((level * level + 30f) / 20f, 0f, 280f);
        float dodge = CandidateDodgeRate.Resolve(target.FinalDodge, demand, target.DodgeRateExtra,
            target.DodgeCapExtra, target.DodgeOverflowDivisor);
        float hitBase = parameters.BaseHitPercent + attacker.FinalHitRatePercent;
        float revisedHit = hitBase + spell.HitRateRevision;
        float afterDodge = revisedHit - dodge;
        float extendedHit = afterDodge + attacker.HitRateExtension;
        // Empty group kind13 and target AttrRate25: both native identities.
        int hitThreshold = CandidateHitRatePolicy.Threshold(extendedHit);
        short signedHit = unchecked((short)hitThreshold);
        var criticalDemand = biology ? Math.Clamp((attacker.Level * attacker.Level + 30f) / 20f, 0f, 280f) : demand;
        float criticalBase = Math.Clamp(attacker.FinalCritical / criticalDemand, 0f, 100f);
        float revisedCritical = criticalBase + spell.CriticalRateRevision + spell.CriticalChanceBonus;
        if (spell.ElementModifiers is { } criticalElement && (spell.Attribute is >= 1 and <= 6 || criticalElement.AdditionalElementalIdentity))
            revisedCritical += criticalElement.SpellElementCriticalRate;
        int criticalThreshold = Math.Clamp(Round(100f * revisedCritical), 0, 10000);
        int criticalFactor = checked(attacker.FinalCriticalDamagePercent + spell.CriticalDamageBonus);
        if (spell.ElementModifiers is { } damageElement && (spell.Attribute is >= 1 and <= 6 || damageElement.AdditionalElementalIdentity))
            criticalFactor = checked(criticalFactor + damageElement.SpellElementCriticalDamagePercent);
        // V15 cap-before-floor. Empty Attr19/targetAttr16/weapon/group/element.
        if (criticalFactor > Math.Max(100, spell.CriticalDamageLimit)) criticalFactor = Math.Max(100, spell.CriticalDamageLimit);
        else if (criticalFactor <= 99) criticalFactor = 100;
        int hitRoll = performHitCheck ? Draw(random, 10000) : -1;
        if (performHitCheck && signedHit <= hitRoll)
            return new(CandidateOrdinaryMeleeOutcome.Miss, 0, 0, 0, 0, 0, 0,
                hitThreshold, signedHit, criticalThreshold, criticalFactor, hitRoll, null, null, null);

        float formulaProduct = spell.Damage * (float)spell.OnceDamage;
        float formulaTerm = formulaProduct / 100f;
        float attackProduct = spell.AttackOffset * (float)attacker.FinalMagicDamage;
        float attackTerm = attackProduct / 100f;
        float baseDamage = formulaTerm + attackTerm;
        if (spell.BaseDamageModifiers is { } baseModifiers)
            baseDamage = CandidatePlayerSkillBaseDamage.Apply(baseDamage, attacker, spell, baseModifiers);
        int? inaccuracyRoll = null;
        float inaccuracyRandom = 0;
        if (spell.InaccuracyRate != 0)
        {
            var bound = checked(spell.InaccuracyRate * 10000);
            inaccuracyRoll = Draw(random, bound);
            // Native random remainder is double/x87 before narrowing to f32.
            // The existing server RNG contract supplies the bounded remainder;
            // native PRNG distribution is not claimed to be reproduced.
            inaccuracyRandom = (float)(inaccuracyRoll.Value / 10000d);
        }
        float twiceRandom = inaccuracyRandom + inaccuracyRandom;
        float afterInaccuracy = twiceRandom - spell.InaccuracyRate;
        float fluctuationFactor = afterInaccuracy + 100f;
        float fluctuatedDamage = fluctuationFactor * baseDamage / 100f;
        float defenceReduce = CombatDamageMath.DefenceReduction(target.FinalDefence, demand, parameters);
        float levelOffset = biology ? (attacker.Level < target.ValidLevel
            ? Math.Clamp((attacker.Level - target.ValidLevel) * .5f, -40f, -1f) : 0f)
            : Math.Clamp((attacker.ValidLevel - target.ValidLevel) * .25f, -10f, 10f);
        float afterDefence = 100f - defenceReduce;
        float doubledLevel = levelOffset + levelOffset;
        float defendedFactor = MathF.Max(25f, afterDefence + doubledLevel);
        // Keep 987AFC mulss(0.0001) -> factor -> 100; do not simplify /100.
        float scaled = .0001f * fluctuatedDamage;
        float defended = scaled * defendedFactor;
        int damage = biology ? Round(defendedFactor * fluctuatedDamage * 100f / 10000f) : Round(defended * 100f);
        // Empty group1/group18/group0 skip their conditional bodies. Attribute0
        // 985E60 still returns lroundf(f32(damage)); 986890 default returns same;
        // ordinary player->biology PVP is identity. Weapon effect0 still rounds
        // f32(damage)*0.01*100, even when no matching equipped weapon exists.
        damage = CandidateSpellGroupDamage.Apply(damage, spell.SpellGroupDamageRate, biology);
        damage = CandidateSpellGroupDamage.Apply(damage, spell.ReceivedSpellGroupRate, biology);
        damage = Round((float)damage);
        if (spell.ElementModifiers is { } element)
            damage = CandidatePlayerSkillElementDamage.Apply(damage, spell.Attribute, element);
        if (!biology) damage = Round((float)damage * .01f * 100f);
        int? minimumRoll = null;
        if (biology ? damage == 0 : damage <= 4)
        {
            minimumRoll = Draw(random, 5);
            damage = minimumRoll.Value + 1;
        }
        int criticalRoll = Draw(random, 10000);
        if (criticalThreshold <= criticalRoll)
            return new(CandidateOrdinaryMeleeOutcome.Hit, spell.OutgoingDamage?.Apply(damage) ?? damage, damage, baseDamage, fluctuatedDamage,
                defenceReduce, levelOffset, hitThreshold, signedHit, criticalThreshold, criticalFactor,
                hitRoll, inaccuracyRoll, minimumRoll, criticalRoll);
        int resolved = Math.Max(0, Round((float)damage * criticalFactor / 100f));
        resolved = spell.OutgoingDamage?.Apply(resolved) ?? resolved;
        return new(CandidateOrdinaryMeleeOutcome.Critical, resolved, damage, baseDamage, fluctuatedDamage,
            defenceReduce, levelOffset, hitThreshold, signedHit, criticalThreshold, criticalFactor,
            hitRoll, inaccuracyRoll, minimumRoll, criticalRoll);
    }

    private static void Validate(CandidatePlayerSkillAttacker attacker, CandidatePlayerMeleeTarget target,
        CandidatePlayerSkillDamageInputs spell, CandidatePlayerTargetSkillBranch branch,
        CandidatePlayerMeleeParameters parameters, ICandidateOrdinaryMeleeRandom random)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(random);
        spell.OutgoingDamage?.Validate();
        var qualifiedElements = branch == CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects
            && spell.ElementModifiers is not null && spell.Attribute is >= 0 and <= 6;
        var qualifiedEmpty = branch == CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects
            && spell.Attribute == 0 && spell.ElementModifiers is null && spell.BaseDamageModifiers is null;
        var qualifiedBase = branch == CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedBaseDamage
            && spell.Attribute == 0 && spell.ElementModifiers is null && spell.BaseDamageModifiers is not null;
        var qualifiedBiology = branch == CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerEmptyCombatEffects
            && spell.Attribute is >= 0 and <= 6 && spell.ElementModifiers is null && spell.BaseDamageModifiers is null;
        qualifiedBiology |= branch == CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerQualifiedElementEffects
            && spell.Attribute is >= 0 and <= 6 && spell.ElementModifiers is not null && spell.BaseDamageModifiers is null;
        if ((!qualifiedElements && !qualifiedEmpty && !qualifiedBase && !qualifiedBiology)
            || spell.BaseDamageModifiers is null && spell.AttrPlusRate != 0)
            throw new InvalidOperationException("Normal player/biology and the complete effect/element branch must be qualified.");
        if (spell.BaseDamageModifiers is { } baseModifiers) CandidatePlayerSkillBaseDamage.Validate(spell, baseModifiers);
        if (spell.ElementModifiers is { } elements) CandidatePlayerSkillElementDamage.Validate(spell.Attribute, elements);
        if (attacker.Level is < 1 or > 100 || attacker.ValidLevel is < 1 or > 100
            || target.Level is < 1 or > 100 || target.ValidLevel is < 1 or > 100
            || attacker.FinalMagicDamage is < 0 or > 99999999 || attacker.FinalCritical is < 0 or > 99999
            || attacker.FinalHitRatePercent is < -50 or > CandidateHitRatePolicy.MaximumFinalHitRate
            || target.FinalDefence is < 0 or > 99999 || target.FinalDodge is < 0 or > 99999 || !float.IsFinite(target.DodgeRateExtra)
            || spell.AttackOffset < 0 || spell.InaccuracyRate < 0 || spell.OnceDamage < 0)
            throw new ArgumentOutOfRangeException(nameof(attacker), "Explicit supported final attributes and nonnegative spell inputs are required.");
        if (!float.IsFinite(parameters.BaseHitPercent) || parameters.BaseHitPercent < 0
            || !float.IsFinite(parameters.DefenceOverflowCap) || parameters.DefenceOverflowCap < 0
            || !float.IsFinite(parameters.DefenceOverflowStep)
            || !float.IsFinite(parameters.AwakeningLevelThreshold) || parameters.AwakeningLevelThreshold < 100)
            throw new ArgumentException("Explicit finite low-level candidate parameters are required.", nameof(parameters));
    }

    private static int Round(float value)
        => CombatDamageMath.Round(value);

    private static int Draw(ICandidateOrdinaryMeleeRandom random, int bound)
        => CombatDamageMath.Draw(random, bound);
}
