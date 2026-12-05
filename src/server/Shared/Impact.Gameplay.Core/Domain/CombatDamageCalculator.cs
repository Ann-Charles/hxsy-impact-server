namespace Impact.Server.Domain;

public enum PlayerSkillDamageAllocation { WholeCastTotal, PerImpact }

public sealed record CombatAttributeReadStamp(uint ActorId, Guid Generation, long Revision);

public sealed record CombatDamageAttributes(PlayerBattleAttributeSnapshot Snapshot,
    AttributeCondition Context, DateTimeOffset At);

// Closed requests preserve different native branches without exposing another
// production calculation entry. The RNG and HP transaction remain scene-owned.
public abstract record CombatDamageRequest<TResult>
{
    private protected CombatDamageRequest() { }
}
public sealed record PlayerMeleeDamageRequest(CandidatePlayerMeleeAttacker Attacker,
    CandidatePlayerMeleeTarget Target, CandidatePlayerMeleeBranch Branch,
    CandidatePlayerMeleeParameters Parameters, CombatDamageAttributes? Attributes = null,
    CombatDamageAttributes? TargetAttributes = null)
    : CombatDamageRequest<CandidatePlayerMeleeDamageResult>;
public sealed record BiologyMeleeDamageRequest(CandidateOrdinaryMeleeAttacker Attacker,
    CandidateOrdinaryMeleeTarget Target, CandidateOrdinaryMeleeEligibility Eligibility,
    CandidateOrdinaryMeleeParameters Parameters, CombatDamageAttributes? TargetAttributes = null,
    CombatDamageAttributes? Attributes = null)
    : CombatDamageRequest<CandidateOrdinaryMeleeDamageResult>;
public sealed record PlayerSkillDamageRequest(CandidatePlayerSkillAttacker Attacker,
    CandidatePlayerMeleeTarget Target, CandidatePlayerSkillDamageInputs Spell,
    CandidatePlayerTargetSkillBranch Branch, CandidatePlayerMeleeParameters Parameters,
    CombatDamageAttributes? Attributes = null, CombatDamageAttributes? TargetAttributes = null)
    : CombatDamageRequest<CandidatePlayerTargetSkillDamageResult>;
public sealed record EffectDamageRequest(CandidatePlayerSkillAttacker Attacker,
    CandidatePlayerMeleeTarget Target, CandidatePlayerSkillDamageInputs Effect,
    CandidatePlayerTargetSkillBranch Branch, CandidatePlayerMeleeParameters Parameters,
    CombatDamageAttributes? Attributes = null)
    : CombatDamageRequest<CandidatePlayerTargetSkillDamageResult>
{
    public CombatDamageAttributes? TargetAttributes { get; init; }
}
public sealed record BiologySkillDamageRequest(CandidatePlayerSkillAttacker Attacker,
    CandidatePlayerMeleeTarget Target, CandidatePlayerSkillDamageInputs Spell,
    CombatDamageAttributes TargetAttributes, CombatDamageAttributes? Attributes = null)
    : CombatDamageRequest<CandidatePlayerTargetSkillDamageResult>;
public sealed record ReceivedMeleeDamageRequest(int Damage, CandidateFuryReceivedRates Rates,
    CandidateFuryIncomingBranch Branch, CombatDamageAttributes? Attributes = null)
    : CombatDamageRequest<CandidateFuryReceivedDamageResult>;
public sealed record PeriodicHealthDamageRequest(CandidateEffectPeriodicHealthAction Command,
    short TargetLevel, CombatDamageAttributes Attributes, CombatDamageAttributes? TargetAttributes = null)
    : CombatDamageRequest<CandidatePeriodicHealthResult>
{
    public CandidatePlayerMeleeTarget? TargetCombat { get; init; }
    public uint? TargetMaxHp { get; init; }
}

public static partial class CombatDamageCalculator
{
    public static TResult Resolve<TResult>(CombatDamageRequest<TResult> request, ICandidateOrdinaryMeleeRandom random)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(random);
        object result = (object)request switch
        {
            PlayerMeleeDamageRequest p => ResolveMelee(p, random),
            BiologyMeleeDamageRequest p => ResolveBiology(p, random),
            BiologySkillDamageRequest p => ResolveBiologySkill(p, random),
            PlayerSkillDamageRequest p => ResolveSkill(p.Attacker, p.Target, p.Spell, p.Branch, p.Parameters, p.Attributes, p.TargetAttributes, random, effect: false),
            EffectDamageRequest p => ResolveSkill(p.Attacker, p.Target, p.Effect, p.Branch, p.Parameters, p.Attributes, p.TargetAttributes, random, effect: true),
            ReceivedMeleeDamageRequest p => ResolveReceived(p),
            PeriodicHealthDamageRequest p => ResolvePeriodic(p, random),
            MultiStrokeDamageRequest p => CandidateMultiStrokeDamage.Resolve(p, random),
            _ => throw new InvalidOperationException("Unregistered combat calculation request.")
        };
        return (TResult)result;
    }

    // Split a captured total only once. Later cuts keep that total and RNG;
    // received-per-cut channels are selected separately at impact.
    public static int[] Split(int damage, int count)
    {
        if (damage < 0 || count <= 0) throw new ArgumentOutOfRangeException(nameof(damage));
        var cuts = new int[count];
        Array.Fill(cuts, damage / count);
        cuts[^1] += damage % count;
        return cuts;
    }

    // Formula output can represent one full impact or an animation's whole
    // damage budget. Keep that unit explicit before committing individual HP cuts.
    public static int[] AllocateSkillHits(int damage, int count, PlayerSkillDamageAllocation allocation)
    {
        if (damage < 0 || count <= 0) throw new ArgumentOutOfRangeException(nameof(damage));
        if (allocation == PlayerSkillDamageAllocation.WholeCastTotal) return Split(damage, count);
        if (allocation != PlayerSkillDamageAllocation.PerImpact) throw new ArgumentOutOfRangeException(nameof(allocation));
        var cuts = new int[count];
        Array.Fill(cuts, damage);
        return cuts;
    }

    private static CandidatePlayerMeleeDamageResult ResolveMelee(PlayerMeleeDamageRequest p, ICandidateOrdinaryMeleeRandom random)
    {
        var selected = SelectAdditionalElements(0, p.Attributes, p.TargetAttributes);
        p = p with { Attributes = selected.Source, TargetAttributes = selected.Target };
        var attacker = p.Attacker;
        if (p.Attributes is { } attributes)
        {
            attributes = WithPerceivedTargetAttribute(attributes);
            ValidatePlayerMeleeAttributes(attributes);
            if (attributes.Snapshot.Core?.PanelProfile?.AttributeBuildPlan is not null)
            {
                var core = attributes.Snapshot.Offensive!;
                attacker = attacker with { FinalMeleeDamage = core.WeaponDamage1, FinalCritical = core.Critical,
                    FinalCriticalDamagePercent = checked((int)attributes.Snapshot.Core!.CriticalDamagePercent!.Value), FinalHitRatePercent = checked((int)core.HitRatePercent) };
            }
            attacker = attacker with
            {
                AgainstTargetRate = ReadRole(attributes, CombatAttributeRole.AgainstTargetRate),
                OutgoingDamage = ReadOutgoingDamage(attributes, CombatAttributeRole.PhysicalDamageRate)
            };
            var conditional = attributes.Snapshot.ConditionalCombat.Outgoing(attributes.Context, attributes.Snapshot.Core?.MainWeaponType);
            attacker = attacker with { CriticalDamageLimit = CriticalLimit(attributes.Snapshot), WeaponDamageRate = conditional.WeaponDamageRate,
                CriticalChanceBonus = conditional.CriticalChance, CriticalDamageBonus = conditional.CriticalDamage };
        }
        var target = PrepareTarget(p.Target, p.TargetAttributes);
        if (p.TargetAttributes is { } received)
        {
            ValidateIncomingAttributes(received);
            var conditional = received.Snapshot.ConditionalCombat.Incoming(received.Context);
            attacker = attacker with { CriticalChanceBonus = attacker.CriticalChanceBonus + conditional.CriticalChance,
                CriticalDamageBonus = checked(attacker.CriticalDamageBonus + conditional.CriticalDamage) };
        }
        var result = CandidatePlayerMeleeDamage.Resolve(attacker, target, p.Branch, DefenceParameters(p.Parameters, p.TargetAttributes), random);
        return result with { ResolvedDamage = ApplyToughness(ApplyIncomingDamage(
            ApplyAttackElementIdentity(result.ResolvedDamage, selected.Selection, p.Attributes, againstAlreadyConsumed: true),
            0, p.TargetAttributes), p.Attributes, p.TargetAttributes) };
    }

    // Preflight before a request commits durability/resources. Resolving again
    // after a committed core change still uses this same validator and formula.
    internal static void ValidatePlayerMeleeAttributes(CombatDamageAttributes attributes, CombatDamageAttributes? target = null)
    {
        var selected = SelectAdditionalElements(0, attributes, target);
        attributes = selected.Source!;
        target = selected.Target;
        ValidateFrame(attributes, offensive: true);
        RequireNoUnconsumedChannels(attributes, incoming: false, allowPassiveDamage: true);
        RequirePassiveClockAndPenetrationOwner(attributes);
        _ = ReadOutgoingDamage(attributes, CombatAttributeRole.PhysicalDamageRate);
        _ = ReadRole(attributes, CombatAttributeRole.AgainstTargetRate);
        _ = attributes.Snapshot.ConditionalCombat.Outgoing(attributes.Context, attributes.Snapshot.Core?.MainWeaponType);
        if (target is not null) ValidateIncomingAttributes(target);
    }

    private static CandidateOrdinaryMeleeDamageResult ResolveBiology(BiologyMeleeDamageRequest p, ICandidateOrdinaryMeleeRandom random)
    {
        var selected = SelectAdditionalElements(0, p.Attributes, p.TargetAttributes);
        p = p with { Attributes = selected.Source, TargetAttributes = selected.Target };
        if (p.TargetAttributes is { } attributes)
        {
            ValidateFrame(attributes, offensive: false);
            RequireNoUnconsumedChannels(attributes, incoming: true);
        }
        var target = p.Target;
        if (p.TargetAttributes is { } dodgeFrame) target = target with { DodgeRateExtra = dodgeFrame.Snapshot.Modifiers.DodgeRateExtra,
            DodgeCapExtra = dodgeFrame.Snapshot.Modifiers.DodgeCapExtra, DodgeOverflowDivisor = dodgeFrame.Snapshot.Modifiers.DodgeOverflowDivisor };
        if (p.TargetAttributes?.Snapshot.Core?.PanelProfile?.AttributeBuildPlan is not null)
            target = target with { FinalDefence = p.TargetAttributes.Snapshot.Defensive!.Defence, FinalDodge = p.TargetAttributes.Snapshot.Defensive.Dodge };
        if (p.Eligibility.Branch == CandidateOrdinaryMeleeBranch.BiologyToBiologyQualifiedPhysicalCandidate
            && p.TargetAttributes?.Snapshot.Core?.Biology is { } biology)
            target = target with { FinalDefence = biology.Defence, FinalDodge = biology.Dodge };
        var attacker = p.Attacker;
        if (p.Attributes is { } outgoing)
        {
            ValidatePlayerMeleeAttributes(outgoing);
            if (outgoing.Snapshot.Core?.Biology is { } source)
                attacker = attacker with { FinalAttack = source.Attack, FinalCritical = source.Critical,
                    FinalCriticalDamagePercent = source.CriticalDamage, FinalHitRatePercent = source.HitRate };
            var conditional = outgoing.Snapshot.ConditionalCombat.Outgoing(outgoing.Context, 0);
            attacker = attacker with { CriticalDamageLimit = CriticalLimit(outgoing.Snapshot), CriticalChanceBonus = conditional.CriticalChance, CriticalDamageBonus = conditional.CriticalDamage };
        }
        if (p.TargetAttributes is { } frame)
        {
            var conditional = frame.Snapshot.ConditionalCombat.Incoming(frame.Context);
            attacker = attacker with { CriticalChanceBonus = attacker.CriticalChanceBonus + conditional.CriticalChance,
                CriticalDamageBonus = checked(attacker.CriticalDamageBonus + conditional.CriticalDamage) };
        }
        var parameters = p.Parameters;
        if (p.TargetAttributes is { } defenceFrame)
        {
            var overflow = DefenceOverflow(defenceFrame, parameters.DefenceOverflowCap, parameters.DefenceOverflowStep);
            parameters = parameters with { DefenceOverflowCap = overflow.Cap, DefenceOverflowStep = overflow.Divisor };
        }
        var result = CandidateOrdinaryMeleeDamage.Resolve(attacker, target, p.Eligibility, parameters, random);
        var rate = p.Attributes is { } attackFrame ? ReadOutgoingDamage(attackFrame, CombatAttributeRole.PhysicalDamageRate) : null;
        return result with { ResolvedDamage = ApplyAttackElementIdentity(rate?.Apply(result.ResolvedDamage) ?? result.ResolvedDamage,
            selected.Selection, p.Attributes, againstAlreadyConsumed: false) };
    }

    private static CandidateFuryReceivedDamageResult ResolveReceived(ReceivedMeleeDamageRequest p)
    {
        ArgumentNullException.ThrowIfNull(p.Rates);
        if (p.Branch != CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly || p.Rates.AttributeIndex != 0)
            throw new InvalidOperationException("Received melee branch/channel must be qualified.");
        var rates = p.Rates;
        if (p.Attributes is { } attributes)
        {
            ValidateFrame(attributes, offensive: false);
            RequireNoUnconsumedChannels(attributes, incoming: true);
            var conditional = attributes.Snapshot.ConditionalCombat.Incoming(attributes.Context);
            return new(p.Damage, conditional.GlobalDamageRate, checked((short)Math.Max(-75, (int)conditional.GlobalDamageRate)),
                ApplyPhysicalReceived(conditional.Apply(p.Damage), 0, attributes.Snapshot.Modifiers.ReceivedPhysicalRate));
        }
        return CandidateFuryReceivedDamage.ApplyOrdinaryMobCut(p.Damage, rates, p.Branch);
    }

    private static int ApplyPhysicalReceived(int damage, short attribute, int percent)
        => attribute != 0 || percent == 0 ? damage : Math.Max(0,
            CombatDamageMath.Round((float)damage * (100f + Math.Max(-75, percent)) / 100f));

    // V15 987130 biology magic damage shares hit/critical and defence algebra,
    // but has negative-only level adjustment, floor25 and zero-only minimum.
    private static CandidatePlayerTargetSkillDamageResult ResolveBiologySkill(BiologySkillDamageRequest p,
        ICandidateOrdinaryMeleeRandom random)
    {
        var selected = SelectAdditionalElements(p.Spell.Attribute, p.Attributes, p.TargetAttributes);
        p = p with { Attributes = selected.Source, TargetAttributes = selected.Target! };
        ValidateFrame(p.TargetAttributes, offensive: false);
        RequireNoUnconsumedChannels(p.TargetAttributes, incoming: true, allowIncomingSkill: true);
        var conditional = p.TargetAttributes.Snapshot.ConditionalCombat.Incoming(p.TargetAttributes.Context);
        var target = p.Target;
        target = target with { DodgeRateExtra = p.TargetAttributes.Snapshot.Modifiers.DodgeRateExtra,
            DodgeCapExtra = p.TargetAttributes.Snapshot.Modifiers.DodgeCapExtra, DodgeOverflowDivisor = p.TargetAttributes.Snapshot.Modifiers.DodgeOverflowDivisor };
        if (p.TargetAttributes.Snapshot.Core?.PanelProfile?.AttributeBuildPlan is not null)
            target = target with { FinalDefence = p.TargetAttributes.Snapshot.Defensive!.Defence, FinalDodge = p.TargetAttributes.Snapshot.Defensive.Dodge };
        var attacker = p.Attacker;
        if (p.Attributes?.Snapshot.Core?.Biology is { } biology)
            attacker = attacker with { FinalMagicDamage = biology.Attack, FinalCritical = biology.Critical,
                FinalCriticalDamagePercent = biology.CriticalDamage, FinalHitRatePercent = biology.HitRate };
        var input = PrepareSpell(ApplyAdditionalElementSelection(p.Spell, selected.Selection, p.Attributes), p.Attributes);
        if (input.ElementModifiers is null && p.TargetAttributes.Snapshot.Modifiers.Element(CombatAttributeRole.ReceivedSkillRate, input.Attribute) != 0)
            input = input with { ElementModifiers = new(false, 0, 0, 0, 0, 0, 0, 0, false, 0, 0, 0,
                "Qualified ordinary biology outgoing-empty/local normal-player element baseline; target modifiers from public snapshot") };
        var spell = PrepareTargetSpell(input, p.TargetAttributes);
        var result = CandidatePlayerTargetSkillDamage.Resolve(attacker, target, spell,
            spell.ElementModifiers is null ? CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerEmptyCombatEffects
                : CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerQualifiedElementEffects,
            DefenceParameters(CandidatePlayerMeleeParameters.V15Defaults, p.TargetAttributes), random);
        return result with { Inputs = spell, ResolvedDamage = ApplyPhysicalReceived(conditional.Apply(result.ResolvedDamage), input.Attribute, p.TargetAttributes.Snapshot.Modifiers.ReceivedPhysicalRate) };
    }

    private static CandidatePlayerTargetSkillDamageResult ResolveSkill(CandidatePlayerSkillAttacker attacker,
        CandidatePlayerMeleeTarget target, CandidatePlayerSkillDamageInputs input, CandidatePlayerTargetSkillBranch branch,
        CandidatePlayerMeleeParameters parameters, CombatDamageAttributes? attributes, CombatDamageAttributes? targetAttributes,
        ICandidateOrdinaryMeleeRandom random, bool effect)
    {
        var selected = SelectAdditionalElements(input.Attribute, attributes, targetAttributes);
        attributes = selected.Source;
        targetAttributes = selected.Target;
        input = ApplyAdditionalElementSelection(input, selected.Selection, attributes);
        target = PrepareTarget(target, targetAttributes);
        if (effect) input = input with { SkillAspect = 0, SkillWeaponMask = 0 };
        var spell = PrepareTargetSpell(PrepareSpell(input, attributes), targetAttributes);
        if (attributes?.Snapshot.Core?.Biology is { } biology)
        {
            attacker = attacker with { FinalMagicDamage = biology.Attack, FinalCritical = biology.Critical,
                FinalCriticalDamagePercent = biology.CriticalDamage, FinalHitRatePercent = biology.HitRate };
            branch = spell.ElementModifiers is null ? CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerEmptyCombatEffects
                : CandidatePlayerTargetSkillBranch.OrdinaryBiologyToNormalPlayerQualifiedElementEffects;
        }
        if (spell.CompiledOffensive is { } core && spell.CompiledMagicDamage is { } magic)
        {
            attacker = attacker with { FinalMagicDamage = magic, FinalCritical = core.Critical,
                FinalCriticalDamagePercent = spell.CompiledCriticalDamage ?? checked((int)core.CriticalDamagePercent),
                FinalHitRatePercent = checked((int)core.HitRatePercent) };
        }
        if (branch == CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects
            && spell.ElementModifiers is not null)
            branch = CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects;
        parameters = DefenceParameters(parameters, targetAttributes);
        var result = effect ? CandidatePlayerTargetSkillDamage.ResolveEffectDamage(attacker, target, spell, branch, parameters, random)
            : CandidatePlayerTargetSkillDamage.Resolve(attacker, target, spell, branch, parameters, random);
        var backAttack = !effect && spell.BackAttack && result.Outcome != CandidateOrdinaryMeleeOutcome.Miss;
        return result with { Inputs = spell, BackAttack = backAttack,
            ResolvedDamage = CandidateBackAttack.Apply(ApplyToughness(ApplyIncomingDamage(
                ApplySkillAspect(result.ResolvedDamage, spell), input.Attribute, targetAttributes), attributes, targetAttributes), backAttack) };
    }

    // Current descriptions establish signed damage increase/reduction by aspect.
    // Local candidate stage: independent additive sources, then two nonnegative
    // factors on resolved skill damage. No effect on ordinary melee or null-Spell effects.
    internal static int ApplySkillAspect(int damage, CandidatePlayerSkillDamageInputs spell) =>
        Math.Max(0, CombatDamageMath.Round(damage * Math.Max(0f, 1f + spell.AspectDamageBonus / 100f)
            * Math.Max(0f, 1f - spell.AspectDamageReduction / 100f)
            * Math.Max(0f, 1f + spell.ReceivedWeaponSkillRate / 100f)));

    private static CandidatePlayerMeleeTarget PrepareTarget(CandidatePlayerMeleeTarget target, CombatDamageAttributes? frame)
    {
        if (frame is null) return target;
        ValidateModifierFrame(frame);
        var core = frame.Snapshot.Core;
        if (core?.Biology is { } biology) target = target with { FinalDefence = biology.Defence, FinalDodge = biology.Dodge };
        else if (core?.Defensive is { } player) target = target with { FinalDefence = player.Defence, FinalDodge = player.Dodge };
        return target with { DodgeRateExtra = frame.Snapshot.Modifiers.DodgeRateExtra,
            DodgeCapExtra = frame.Snapshot.Modifiers.DodgeCapExtra, DodgeOverflowDivisor = frame.Snapshot.Modifiers.DodgeOverflowDivisor };
    }

    private static int ApplyToughness(int damage, CombatDamageAttributes? attacker, CombatDamageAttributes? target)
    {
        if (target?.Snapshot.Core?.Biology is null) return damage;
        float toughness = Math.Max(0f, (float)(target.Snapshot.Channels.GetValueOrDefault("combat.toughness.rate")?.Value ?? 0));
        if (toughness == 0f) return damage;
        float penetration = Math.Max(0f, (float)(attacker?.Snapshot.Channels.GetValueOrDefault("combat.penetration.rate")?.Value ?? 0));
        // V15 989570: independent nonnegative buckets, factor0.01..1,
        // float32 multiply and truncation. Normal biology starts at zero.
        float factor = Math.Clamp((100f + penetration - toughness) / 100f, .01f, 1f);
        return factor == 1f ? damage : checked((int)((float)damage * factor));
    }

    private static CandidatePlayerMeleeParameters DefenceParameters(CandidatePlayerMeleeParameters parameters,
        CombatDamageAttributes? frame)
    {
        if (frame is null) return parameters;
        var value = DefenceOverflow(frame, parameters.DefenceOverflowCap, parameters.DefenceOverflowStep);
        return parameters with { DefenceOverflowCap = value.Cap, DefenceOverflowStep = value.Divisor };
    }

    private static (float Cap, float Divisor) DefenceOverflow(CombatDamageAttributes frame, float cap, float divisor)
    {
        var extra = frame.Snapshot.Channels.GetValueOrDefault("combat.defence-cap-extra")?.Value ?? 0;
        var supplied = frame.Snapshot.Channels.GetValueOrDefault("combat.defence-overflow-divisor")?.Value ?? 0;
        if (!double.IsFinite(extra) || extra < 0 || !double.IsFinite(supplied) || supplied < 0 || extra != 0 && supplied <= 0)
            throw new InvalidDataException("defence-overflow-attribute-unqualified");
        // Existing baseline reduction caps at80%; current2095 +10 therefore
        // permits90%, still requiring excess defence. P2 is a rating divisor,
        // never unconditional extra damage reduction.
        return (Math.Min(25f, cap + (float)extra), supplied == 0 ? divisor : (float)supplied / 10f);
    }

    internal static void ValidateIncomingAttributes(CombatDamageAttributes frame)
    {
        ValidateModifierFrame(frame);
        RequireNoUnconsumedChannels(frame, incoming: true, allowIncomingSkill: true);
        _ = frame.Snapshot.ConditionalCombat.Incoming(frame.Context);
    }

    private static int ApplyIncomingDamage(int damage, short element, CombatDamageAttributes? frame)
        => frame is null ? damage : ApplyPhysicalReceived(frame.Snapshot.ConditionalCombat.Incoming(frame.Context).Apply(damage),
            element, frame.Snapshot.Modifiers.ReceivedPhysicalRate);

    internal static CandidatePlayerSkillDamageInputs PrepareTargetSpell(CandidatePlayerSkillDamageInputs spell, CombatDamageAttributes? frame)
    {
        if (frame is null) return spell;
        if (spell.TargetAttributeStamp is not null) throw new InvalidDataException("combat-target-channels-already-selected");
        ValidateModifierFrame(frame);
        if (frame.Context.SkillElement != spell.Attribute || frame.Context.SkillGroup is null
            && frame.Snapshot.Totals.Any(t => t.Definition.CombatRole == CombatAttributeRole.ReceivedSpellGroupRate))
            throw new InvalidDataException("combat-target-skill-context-unavailable");
        RequireNoUnconsumedChannels(frame, incoming: true, allowIncomingSkill: true);
        var baseline = spell.ElementModifiers;
        var received = Add(baseline?.TargetSpellElementRate ?? 0,
            ReadRole(frame, CombatAttributeRole.ReceivedSkillRate));
        var floor = frame.Snapshot.Totals.Where(t => t.Definition.Id.StartsWith(PlayerExtendedCombatMacros.ElementFloorPrefix, StringComparison.Ordinal)
                && t.Definition.Condition.Matches(frame.Context)
            || t.Definition.Id == PlayerExtendedCombatMacros.ElementFloorPrefix + "8").Select(t => t.Value).ToArray();
        if (floor.Length != 0) received = checked((short)Math.Max(received, floor.Max()));
        var weaponSkillRate = frame.Snapshot.Totals.Where(t => t.Definition.Id.StartsWith(PlayerExtendedCombatMacros.WeaponSkillReceivedPrefix, StringComparison.Ordinal)
            && t.Definition.Condition.SkillWeaponMask is { } mask && (mask & spell.SkillWeaponMask) != 0).Sum(t => t.Value);
        if (received != 0 && baseline is null) throw new InvalidDataException("combat-element-baseline-unavailable");
        var conditional = frame.Snapshot.ConditionalCombat.Incoming(frame.Context);
        return spell with
        {
            AspectDamageReduction = frame.Snapshot.Modifiers.Aspect(true, spell.SkillAspect),
            TargetAttributeStamp = new(frame.Snapshot.ActorId, frame.Snapshot.Generation, frame.Snapshot.Revision),
            ReceivedSpellGroupRate = frame.Snapshot.Modifiers.SpellGroup(frame.Context.SkillGroup.GetValueOrDefault()),
            TargetIncoming = conditional,
            ReceivedWeaponSkillRate = checked((float)weaponSkillRate),
            CriticalChanceBonus = spell.CriticalChanceBonus + conditional.CriticalChance,
            CriticalDamageBonus = spell.CriticalDamageBonus + conditional.CriticalDamage,
            ElementModifiers = baseline is null ? null : baseline with { TargetSpellElementRate = received }
        };
    }

    private static CandidatePeriodicHealthResult ResolvePeriodic(PeriodicHealthDamageRequest p, ICandidateOrdinaryMeleeRandom random)
    {
        CombatElementSelection? periodicIdentity = null;
        if (p.Command.Spell is null && p.Command.EffectKind == 2 && p.Command.CasterRecoveryRate is null
            && p.TargetAttributes?.Snapshot.ActorId != p.Attributes.Snapshot.ActorId
            && (p.Command.MinimumRate < 0 || p.Command.MinimumAttackRate < 0 || p.Command.FixedDamageAmount is not null)
            && (!CombatAdditionalElementSnapshot.Read(p.Attributes.Snapshot).Outgoing.IsEmpty
                || p.TargetAttributes is { } unnamedTarget
                    && !CombatAdditionalElementSnapshot.Read(unnamedTarget.Snapshot).Recipient.IsEmpty))
            throw new InvalidDataException("additional-element-periodic-attack-origin-unavailable");
        if (p.Command.CasterRecoveryRate is null && !p.Command.TopLevelSpellRecovery
            && p.Command.Spell is { Damage.Attribute: >= 0 and <= 6 } periodicSpellIdentity)
        {
            var selected = SelectAdditionalElements(periodicSpellIdentity.Damage.Attribute, p.Attributes, p.TargetAttributes);
            p = p with { Attributes = selected.Source!, TargetAttributes = selected.Target };
            periodicIdentity = selected.Selection;
        }
        p = p with { Attributes = WithPerceivedTargetAttribute(p.Attributes) };
        CandidatePeriodicHealthResult ReceivedHealing(CandidatePeriodicHealthResult amount)
        {
            if (amount.SignedChange <= 0 || p.Command.EffectKind != 1 || p.TargetAttributes is not { } recipient) return amount;
            var rate = recipient.Snapshot.Channels.GetValueOrDefault("core.received-healing-rate")?.Value ?? 0;
            var flat = recipient.Snapshot.Channels.GetValueOrDefault("core.received-healing-flat")?.Value ?? 0;
            return amount with { SignedChange = CandidatePeriodicHealthMath.Recovery(amount.SignedChange,
                (float)flat, Math.Max(0f, 100f + (float)rate)) };
        }
        ValidateFrame(p.Attributes, offensive: true);
        var periodicElementSkillBonus = SelectPeriodicElementSkillBonus(p);
        var core = p.Attributes.Snapshot.Core!;
        var outgoingFlat = p.Command.EffectKind == 1
            ? (float)(p.Attributes.Snapshot.Channels.GetValueOrDefault("core.healing-flat")?.Value ?? 0) : 0;
        if (p.Command.CasterRecoveryRate is not null && (core.Biology is not null || p.TargetAttributes is null))
            throw new InvalidDataException("periodic-siphon-player-and-target-frame-unavailable");
        if (p.Command.UsesTargetMaxHp)
        {
            if (p.TargetMaxHp is null or 0 or > int.MaxValue) throw new InvalidDataException("periodic-max-hp-owner-unavailable");
            if (p.Command.TruncateMaxHpRate)
            {
                if (p.Command.MinimumRate != p.Command.MaximumRate || p.Command.MinimumRate is < 0 or > 100
                    || p.Command.Stack == 0 || p.Command.MinimumAttackRate != 0 || p.Command.MaximumAttackRate != 0)
                    throw new InvalidDataException("hp-plus-fixed-rate-inputs-unqualified");
                // V15 B07E1F/B07E67: even a fixed range draws random%1;
                // integer maxHP*short(rate*stack)/100 truncates, not lroundf.
                var rate = checked((short)(p.Command.MinimumRate * p.Command.Stack));
                _ = CombatDamageMath.Draw(random, 1);
                return ReceivedHealing(new(CandidatePeriodicHealthMath.Recovery(
                    checked((int)((long)p.TargetMaxHp.Value * rate / 100)), outgoingFlat, 100), false));
            }
            return ReceivedHealing(CandidatePeriodicHealthMath.Resolve(p.Command with { FormulaBasis = (int)p.TargetMaxHp.Value },
                0, checked((short)core.Level), p.TargetLevel, 100, 100, 0, 0, 0, random, healingFlat: outgoingFlat));
        }
        var element = p.Command.Spell?.Damage.Attribute ?? 0;
        if (p.Attributes.Context.SkillElement != element) throw new InvalidDataException("combat-periodic-element-context-mismatch");
        // HurtType16 preserves the B5 range and its attack-basis stage. The
        // current skill-bonus candidate is a single post-result stage only for
        // an exact Spell origin with qualified elemental skill-rate channels.
        foreach (var total in p.Attributes.Snapshot.Stages[AttributeStage.Critical].Concat(p.Attributes.Snapshot.Stages[AttributeStage.OutgoingDamage]))
            if (total.Definition.Id is not ("core.hit" or "core.critical-damage")
                && total.Definition.CombatRole is not (CombatAttributeRole.SkillSelfRate or CombatAttributeRole.AgainstTargetRate
                    or CombatAttributeRole.SkillCriticalRate or CombatAttributeRole.SkillCriticalDamage
                    or CombatAttributeRole.PhysicalDamageRate or CombatAttributeRole.SkillDamageRate or CombatAttributeRole.SkillAspectDamageRate)
                && !PlayerConditionalCombatSnapshot.IsRole(total.Definition.CombatRole))
                throw Gap(total, "combat-periodic-channel-unavailable");
        PlayerIncomingConditionalAttributes? received = null;
        if (p.TargetAttributes is { } target)
        {
            ValidateModifierFrame(target);
            RequireNoUnconsumedChannels(target, incoming: true, allowIncomingSkill: true);
            received = target.Snapshot.ConditionalCombat.Incoming(target.Context);
        }
        var conditional = p.Attributes.Snapshot.ConditionalCombat.Outgoing(p.Attributes.Context, core.MainWeaponType);
        int? attackBasis = null;
        if (p.Command.MinimumAttackRate != 0 || p.Command.MaximumAttackRate != 0)
            attackBasis = PeriodicAttackBasis(p, conditional);
        var critical = core.Biology?.Critical ?? core.Critical!.Value;
        var criticalDamage = core.Biology?.CriticalDamage ?? core.CriticalDamagePercent!.Value;
        var periodicCommand = p.Command;
        if (periodicCommand.CasterRecoveryRate is not null && p.TargetAttributes is { } siphonTarget)
            periodicCommand = periodicCommand with
                { FormulaBasis = siphonTarget.Snapshot.ConditionalCombat.IncomingDot(siphonTarget.Context).Apply(periodicCommand.FormulaBasis) };
        if (periodicCommand.TopLevelSpellRecovery && (periodicCommand.Spell is not { Damage.Attribute: 7 }
            || periodicCommand.EffectKind != 1 || periodicCommand.MinimumRate < 0 || periodicCommand.MinimumAttackRate < 0))
            throw new InvalidDataException("top-level-recovery-positive-source-unavailable");
        var result = CandidatePeriodicHealthMath.Resolve(periodicCommand, critical,
            checked((short)core.Level), p.TargetLevel, criticalDamage,
            p.Command.EffectKind == 1 ? core.HealingPercent ?? Math.Max(0f, 100f
                + (float)(p.Attributes.Snapshot.Channels.GetValueOrDefault("core.healing-rate")?.Value ?? 0)) : 100f,
            p.Command.Spell?.Damage.CriticalRateRevision ?? 0,
            p.Attributes.Context.SkillElements.HasValue ? ReadRole(p.Attributes, CombatAttributeRole.SkillCriticalRate)
                : p.Attributes.Snapshot.Modifiers.Element(CombatAttributeRole.SkillCriticalRate, element),
            p.Attributes.Context.SkillElements.HasValue ? ReadRole(p.Attributes, CombatAttributeRole.SkillCriticalDamage)
                : p.Attributes.Snapshot.Modifiers.Element(CombatAttributeRole.SkillCriticalDamage, element), random,
            conditional.CriticalChance + (received?.CriticalChance ?? 0),
            checked(conditional.CriticalDamage + (received?.CriticalDamage ?? 0)), attackBasis, CriticalLimit(p.Attributes.Snapshot),
            !periodicCommand.TopLevelSpellRecovery && p.Command.Spell is { } periodicSpell
                ? p.Attributes.Snapshot.Modifiers.SpellModifier(17, periodicSpell.SpellGroup) : 0, outgoingFlat);
        result = ApplyPeriodicElementSkillBonus(result, periodicElementSkillBonus, p);
        // V15 B08D82: HurtType16 runs after the combined range and critical.
        // Mask8 was consumed only inside the attack basis. HOT ignores both.
        var receivedResult = p.Command.CasterRecoveryRate is null && result.SignedChange < 0 && p.TargetAttributes is { } incoming
            ? result with { SignedChange = -incoming.Snapshot.ConditionalCombat.IncomingDot(incoming.Context).Apply(-result.SignedChange) }
            : ReceivedHealing(result);
        return receivedResult.SignedChange < 0 && periodicIdentity is not null
            ? receivedResult with { SignedChange = -ApplyAttackElementIdentity(checked(-receivedResult.SignedChange),
                periodicIdentity, p.Attributes, againstAlreadyConsumed: false) } : receivedResult;
    }

    // V15 player9889A0/988BB0. Select the current compiled skill attack;
    // no attack offset, Spell damage, hit/minimum roll, kind18 or element damage.
    private static int PeriodicAttackBasis(PeriodicHealthDamageRequest p, PlayerOutgoingConditionalAttributes conditional)
    {
        var core = p.Attributes.Snapshot.Core!;
        var spell = p.Command.Spell ?? throw new InvalidDataException("periodic-health-attack-spell-context-unavailable");
        var sourceAttack = core.Biology?.Attack ?? core.MainSkillAttack;
        if (sourceAttack is not (>= 0 and <= 99999999) || core.Biology is null && core.MainWeaponType is not (0 or >= 7 and <= 27)
            || p.Attributes.Context.SkillWeaponMask != spell.WeaponMask)
            throw new InvalidDataException("periodic-health-compiled-skill-attack-unavailable");
        // The current skill producer owns the main-hand selection. A live
        // secondary hand requires the native combined-weapon composition owner.
        if (p.Attributes.Snapshot.Channels.TryGetValue("weapon.sub-type", out var sub) && sub.Value != 0)
            throw new InvalidDataException("periodic-health-combined-weapon-attack-unavailable");
        bool mainMatches = core.MainWeaponType is >= 7 and <= 27
            && (spell.WeaponMask & (1u << (core.MainWeaponType.Value - 7))) != 0;
        if (core.Biology is null && spell.WeaponMask != 0 && !mainMatches)
            throw new InvalidDataException("periodic-health-skill-weapon-selection-unavailable");
        int basis = sourceAttack.Value;
        if (p.Command.MinimumAttackRate > 0 && p.Command.MaximumAttackRate > 0) return basis;
        var target = PrepareTarget(p.TargetCombat ?? throw new InvalidDataException("periodic-health-target-defence-owner-unavailable"), p.TargetAttributes);
        if (target.Level != p.TargetLevel || target.ValidLevel != p.TargetLevel || target.FinalDefence is < 0 or > 99999)
            throw new InvalidDataException("periodic-health-target-defence-domain-unavailable");
        float level = Math.Min(core.Level, target.ValidLevel);
        float demand = Math.Clamp((level * level + 30f) / 20f, 0f, 280f);
        float defence = CombatDamageMath.DefenceReduction(target.FinalDefence, demand,
            DefenceParameters(CandidatePlayerMeleeParameters.V15Defaults, p.TargetAttributes));
        float offset = Math.Clamp((core.Level - target.ValidLevel) * .25f, -10f, 10f);
        basis = CombatDamageMath.Round((float)basis * MathF.Max(25f, (100f - defence) + (offset + offset)) / 100f);
        if (p.TargetAttributes is { } frame)
        {
            // Macro2034 mask8 belongs to this attack basis, never the B5
            // range or combined HurtType16 result. Select the compiled global
            // and attacker-category buckets once, including existing Fury.
            basis = frame.Snapshot.ConditionalCombat.IncomingPeriodicAttackBasis(frame.Context).Apply(basis);
        }
        if (mainMatches) basis = Math.Max(0, CombatDamageMath.Round((float)basis * ((conditional.WeaponDamageRate + 100f) / 100f)));
        return basis;
    }

    internal static CandidatePlayerSkillDamageInputs PrepareSpell(CandidatePlayerSkillDamageInputs spell, CombatDamageAttributes? frame)
    {
        if (frame is null) return spell;
        var perceived = PerceivedTargetAttribute(frame);
        frame = WithPerceivedTargetAttribute(frame);
        if (spell.ElementSelection is null && perceived is { } code && spell.ElementModifiers is { } perceivedBaseline)
            spell = spell with { ElementModifiers = perceivedBaseline with
                { TargetMatchesSpellElement = spell.Attribute is >= 1 and <= 6 && code == spell.Attribute } };
        if (spell.AttributeStamp is not null) throw new InvalidDataException("combat-source-channels-already-selected");
        ValidateFrame(frame, offensive: true);
        if (frame.Context.SkillElement != spell.Attribute)
            throw new InvalidDataException("combat-skill-element-context-mismatch");
        foreach (var total in frame.Snapshot.Stages[AttributeStage.OutgoingDamage]
            .Concat(frame.Snapshot.Stages[AttributeStage.Critical]).Concat(frame.Snapshot.Stages[AttributeStage.Hit]))
        {
            if (total.Definition.Id is "core.hit" or "core.critical-damage") continue; // Already in final core.
            if (total.Definition.CombatRole is not (CombatAttributeRole.SkillSelfRate or CombatAttributeRole.AgainstTargetRate
                or CombatAttributeRole.SkillCriticalRate or CombatAttributeRole.SkillCriticalDamage
                or CombatAttributeRole.PhysicalDamageRate or CombatAttributeRole.SkillDamageRate or CombatAttributeRole.SkillAspectDamageRate)
                && !PlayerConditionalCombatSnapshot.IsRole(total.Definition.CombatRole))
                throw Gap(total, "combat-channel-formula-unavailable");
        }
        RequirePassiveClockAndPenetrationOwner(frame);
        var conditional = frame.Snapshot.ConditionalCombat.Outgoing(frame.Context, frame.Snapshot.Core?.MainWeaponType);
        spell = spell with { AspectDamageBonus = frame.Snapshot.Modifiers.Aspect(false, spell.SkillAspect),
            OutgoingDamage = ReadOutgoingDamage(frame, CombatAttributeRole.SkillDamageRate),
            CriticalDamageLimit = CriticalLimit(frame.Snapshot),
            SpellGroupDamageRate = checked(frame.Snapshot.Modifiers.SpellModifier(1, frame.Context.SkillGroup.GetValueOrDefault())
                + (spell.Attribute == 0 && spell.ElementModifiers?.AdditionalElementalIdentity != true ? ReadRole(frame, CombatAttributeRole.SkillSelfRate) : 0)),
            CriticalChanceBonus = conditional.CriticalChance + frame.Snapshot.Modifiers.SpellGroupCritical(frame.Context.SkillGroup.GetValueOrDefault())
                + (spell.Attribute == 0 && spell.ElementModifiers?.AdditionalElementalIdentity != true ? ReadRole(frame, CombatAttributeRole.SkillCriticalRate) : 0),
            CriticalDamageBonus = checked(conditional.CriticalDamage + frame.Snapshot.Modifiers.SpellModifier(9, frame.Context.SkillGroup.GetValueOrDefault())
                + (spell.Attribute == 0 && spell.ElementModifiers?.AdditionalElementalIdentity != true ? ReadRole(frame, CombatAttributeRole.SkillCriticalDamage) : 0)),
            CompiledMagicDamage = frame.Snapshot.Core?.MainSkillAttack, CompiledOffensive = frame.Snapshot.Offensive,
            CompiledCriticalDamage = frame.Snapshot.Core?.CriticalDamagePercent is { } criticalBase
                ? checked((int)criticalBase) : frame.Snapshot.Core?.Biology?.CriticalDamage };
        var elemental = spell.Attribute is >= 1 and <= 6 || spell.ElementModifiers?.AdditionalElementalIdentity == true;
        var self = elemental ? ReadRole(frame, CombatAttributeRole.SkillSelfRate) : (short)0;
        var against = ReadRole(frame, CombatAttributeRole.AgainstTargetRate);
        var critical = elemental ? ReadRole(frame, CombatAttributeRole.SkillCriticalRate) : (short)0;
        var criticalDamage = elemental ? ReadRole(frame, CombatAttributeRole.SkillCriticalDamage) : (short)0;
        // Biology has no player weapon-element baseline. Its admitted target
        // context still selects public Buff channels; a nonzero against rate
        // requires the limit published by that producer, never a guessed cap.
        if (spell.ElementModifiers is null && frame.Snapshot.Core?.Biology is not null)
            spell = spell with { ElementModifiers = new(false, 0, 0, 0,
                against == 0 ? (short)0 : ReadLimit(frame, "combat.against-target-element.rate-limit"),
                0, 0, 0, false, 0, 0, 0,
                "Local biology no-weapon baseline; target-player element match unavailable; public snapshot modifiers") };
        var stamp = new CombatAttributeReadStamp(frame.Snapshot.ActorId, frame.Snapshot.Generation, frame.Snapshot.Revision);
        if (self == 0 && against == 0 && critical == 0 && criticalDamage == 0) return spell with { AttributeStamp = stamp };
        var baseline = spell.ElementModifiers ?? (spell.Attribute == 0
            ? new CandidatePlayerSkillElementModifiers(false, 0, 0, 0,
                ReadLimit(frame, "combat.against-target-element.rate-limit"), 0, 0, 0, false, 0, 0, 0,
                "Known physical spell baseline; V15 against-target limit P440 candidate")
            : throw new InvalidDataException("combat-element-baseline-unavailable"));
        return spell with
        {
            AttributeStamp = stamp,
            ElementModifiers = baseline with
            {
                SelfSpellElementRate = Add(baseline.SelfSpellElementRate, self),
                AttackAgainstTargetElementRate = Add(baseline.AttackAgainstTargetElementRate, against),
                SpellElementCriticalRate = Add(baseline.SpellElementCriticalRate, critical),
                SpellElementCriticalDamagePercent = Add(baseline.SpellElementCriticalDamagePercent, criticalDamage),
                Provenance = baseline.Provenance + $"; attribute snapshot {frame.Snapshot.Generation:N}/{frame.Snapshot.Revision}"
            }
        };
    }

    private static void RequireNoUnconsumedChannels(CombatDamageAttributes frame, bool incoming, bool allowMeleeFury = true,
        bool allowPassiveDamage = false, bool allowIncomingSkill = false)
    {
        var stages = incoming ? new[] { AttributeStage.IncomingDamage } : new[]
            { AttributeStage.OutgoingDamage, AttributeStage.Hit, AttributeStage.Critical };
        foreach (var total in stages.SelectMany(s => frame.Snapshot.Stages[s]))
        {
            if (total.Definition.Id is "core.hit" or "core.critical-damage") continue;
            if (total.Definition.CombatRole is CombatAttributeRole.SkillAspectDamageRate or CombatAttributeRole.ReceivedSkillAspectRate) continue;
            if (PlayerConditionalCombatSnapshot.IsRole(total.Definition.CombatRole)) continue;
            if (!incoming && total.Definition.Id.StartsWith("combat.skill-group-critical.", StringComparison.Ordinal)) continue;
            if (!incoming && total.Definition.CombatRole is CombatAttributeRole.SkillSelfRate
                or CombatAttributeRole.SkillCriticalRate or CombatAttributeRole.SkillCriticalDamage) continue;
            // Known channels belonging to a different attack family are not
            // missing consumers in this branch.
            if (incoming && total.Definition.CombatRole == CombatAttributeRole.ReceivedSpellGroupRate) continue;
            if (incoming && total.Definition.CombatRole == CombatAttributeRole.ReceivedSkillRate
                && (allowIncomingSkill || frame.Context.SkillElement == 0)) continue;
            if (allowPassiveDamage && total.Definition.CombatRole is CombatAttributeRole.PhysicalDamageRate
                or CombatAttributeRole.SkillDamageRate or CombatAttributeRole.AgainstTargetRate) continue;
            if (incoming && allowMeleeFury && total.Definition.CombatRole is CombatAttributeRole.FuryReceivedMask3 or CombatAttributeRole.FuryReceivedMask8) continue;
            if (total.Definition.Condition.HasRequiredFacts(frame.Context) && !total.Definition.Condition.Matches(frame.Context)) continue;
            throw Gap(total, "combat-branch-channel-unavailable");
        }
    }

    private static void RequirePassiveClockAndPenetrationOwner(CombatDamageAttributes frame)
    {
        if (frame.Snapshot.Channels.TryGetValue("combat.penetration.rate", out var rate)
            && (rate.Value < 0 || frame.Context.TargetCategory is not ("ordinary" or "elite" or "boss")))
            throw new InvalidDataException("penetration-rate-target-toughness-owner-unavailable");
        if (frame.Snapshot.Channels.ContainsKey("combat.attack-clock.from-speed")
            && frame.Snapshot.Core?.AttackClockTenths is null)
            throw new InvalidDataException("passive-speed-attack-clock-owner-unavailable");
        if (frame.Snapshot.Channels.TryGetValue("combat.penetration.rating", out var rating)
            && (rating.Value < 0 || frame.Context.TargetCategory is not ("ordinary" or "elite" or "boss")))
            throw new InvalidDataException("passive-penetration-target-owner-unavailable");
        // Normal biology has a zero-toughness baseline plus timed2097 P2.
        // ApplyToughness consumes the rate bucket; positive penetration cannot
        // increase its factor above one (V15989570). The separate2180 rating
        // remains a zero-baseline candidate, never converted into a percent.
    }

    private static int CriticalLimit(PlayerBattleAttributeSnapshot snapshot)
        => Math.Max(100, checked(300 + (int)(snapshot.Channels.GetValueOrDefault("combat.critical-cap-extra")?.Value ?? 0)));

    private static short ReadRole(CombatDamageAttributes frame, CombatAttributeRole role)
    {
        long value = 0;
        foreach (var total in frame.Snapshot.Totals.Where(t => t.Definition.CombatRole == role))
        {
            if (total.Definition.Condition.SkillGroup is not null && role == CombatAttributeRole.SkillCriticalRate) continue;
            if (!total.Definition.Condition.HasRequiredFacts(frame.Context)) throw Gap(total, "combat-condition-fact-unavailable");
            if (!total.Definition.Condition.Matches(frame.Context)) continue;
            var stage = role is CombatAttributeRole.SkillCriticalRate or CombatAttributeRole.SkillCriticalDamage
                ? AttributeStage.Critical : role is CombatAttributeRole.ReceivedSkillRate or CombatAttributeRole.FuryReceivedMask3
                    or CombatAttributeRole.FuryReceivedMask8 ? AttributeStage.IncomingDamage : AttributeStage.OutgoingDamage;
            if (total.Definition.Stage != stage || total.Definition.Unit != AttributeUnit.PercentagePoints || !double.IsFinite(total.Value)
                || total.Value != Math.Truncate(total.Value) || total.Value < long.MinValue || total.Value >= (double)long.MaxValue)
                throw Gap(total, "combat-native-channel-value-unavailable");
            value = checked(value + (long)total.Value);
        }
        // The evidenced elemental arrays are signed WORDs. Narrow after
        // selecting compiled channels, not after multiplying the damage.
        return unchecked((short)value);
    }

    private static int? PerceivedTargetAttribute(CombatDamageAttributes frame)
    {
        if (!frame.Snapshot.Channels.TryGetValue(PlayerAttributeMacroFactory.PerceivedTargetAttributeChannel, out var total)) return null;
        if (total.Definition.Stage != AttributeStage.Limit || total.Definition.Unit != AttributeUnit.Scalar
            || total.Rule.Merge != AttributeMerge.Latest || !double.IsFinite(total.Value)
            || total.Value != Math.Truncate(total.Value) || total.Value is < 0 or > 6)
            throw Gap(total, "perceived-target-attribute-source-unqualified");
        return (int)total.Value;
    }

    private static CombatDamageAttributes WithPerceivedTargetAttribute(CombatDamageAttributes frame)
        => PerceivedTargetAttribute(frame) is { } attribute
            ? frame with { Context = frame.Context with { TargetAttribute = attribute,
                TargetAttributes = frame.Context.TargetAttributes.HasValue ? CombatElementSet.Single(attribute) : null } } : frame;

    private static CandidatePlayerOutgoingDamage? ReadOutgoingDamage(CombatDamageAttributes frame, CombatAttributeRole role)
    {
        float rate = 0;
        bool active = false;
        foreach (var total in frame.Snapshot.Totals.Where(t => t.Definition.CombatRole == role))
        {
            if (!total.Definition.Condition.HasRequiredFacts(frame.Context)) throw Gap(total, "combat-condition-fact-unavailable");
            if (!total.Definition.Condition.Matches(frame.Context)) continue;
            if (total.Definition.Stage != AttributeStage.OutgoingDamage || total.Definition.Unit != AttributeUnit.PercentagePoints
                || !double.IsFinite(total.Value) || total.Value != Math.Truncate(total.Value)
                || total.Value < int.MinValue || total.Value > int.MaxValue) throw Gap(total, "combat-native-channel-value-unavailable");
            // Each bucket is native signed WORD; their float sum does not wrap.
            rate += unchecked((short)(int)total.Value);
            active = true;
        }
        if (!active) return null;
        var limit = (int)ReadLimit(frame, "combat.damage.rate-limit");
        if (frame.Snapshot.Channels.TryGetValue("combat.damage.rate-limit-addition", out var addition))
        {
            if (addition.Definition.Stage != AttributeStage.Limit || addition.Definition.Unit != AttributeUnit.PercentagePoints
                || !addition.Definition.Condition.HasRequiredFacts(frame.Context)
                || !double.IsFinite(addition.Value) || addition.Value != Math.Truncate(addition.Value)
                || addition.Value is < 0 or > short.MaxValue)
                throw Gap(addition, "outgoing-damage-cap-addition-unqualified");
            if (addition.Definition.Condition.Matches(frame.Context)) limit = checked(limit + (int)addition.Value);
            if (limit > short.MaxValue) throw Gap(addition, "outgoing-damage-cap-addition-overflow");
        }
        // Local2107 policy: percentage points add to the same current439
        // rate ceiling used by2033/2305. This never creates outgoing rate.
        return new(rate, limit);
    }

    private static short ReadLimit(CombatDamageAttributes frame, string id)
    {
        if (!frame.Snapshot.Channels.TryGetValue(id, out var total) || total.Value < 0 || total.Value > short.MaxValue)
            throw new InvalidDataException("combat-rate-limit-owner-unavailable/" + id);
        return checked((short)total.Value);
    }

    private static void ValidateFrame(CombatDamageAttributes frame, bool offensive)
    {
        ArgumentNullException.ThrowIfNull(frame.Snapshot);
        ArgumentNullException.ThrowIfNull(frame.Context);
        if (!frame.Snapshot.IsValidAt(frame.At) || frame.Snapshot.Core?.Biology is null
            && (offensive ? frame.Snapshot.Offensive is null : frame.Snapshot.Defensive is null))
            throw new InvalidDataException($"combat-attribute-snapshot-unavailable-or-expired/actor={frame.Snapshot.ActorId}"
                + $"/generation={frame.Snapshot.Generation:N}/revision={frame.Snapshot.Revision}/offensive={offensive}"
                + $"/at={frame.At:O}/from={frame.Snapshot.ValidFrom:O}/until={frame.Snapshot.ValidUntil:O}");
        var permittedMissingCore = offensive ? "defensive-core-unavailable" : "offensive-core-unavailable";
        var gap = frame.Snapshot.Diagnostics.FirstOrDefault(d => d.Code != permittedMissingCore);
        if (gap is not null) throw new InvalidDataException($"{gap.Code}/{gap.AttributeId}/{gap.Reason}");
    }

    private static void ValidateModifierFrame(CombatDamageAttributes frame)
    {
        if (!frame.Snapshot.IsValidAt(frame.At)) throw new InvalidDataException("combat-target-snapshot-expired");
        // A biology modifier owner has no player core; only explicit core
        // absence is tolerated, never a producer or semantic diagnostic.
        var gap = frame.Snapshot.Diagnostics.FirstOrDefault(d => d.Code is not ("offensive-core-unavailable" or "defensive-core-unavailable"));
        if (gap is not null) throw new InvalidDataException($"{gap.Code}/{gap.AttributeId}/{gap.Reason}");
    }

    private static InvalidDataException Gap(PlayerAttributeTotal total, string code)
        => new($"{code}/{total.Definition.Id}/{string.Join(',', total.Sources.Select(s => $"{s.Source.Instance}:effect{s.EffectId}:slot{s.SourceSlot}"))}");
    private static short Add(short baseline, short addition) => unchecked((short)(baseline + addition));
}
