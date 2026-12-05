using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Family adapters produce the existing typed runtime commands. Algorithms,
// lifecycle, child-condition checks and atomic commits remain in their owners.
public sealed partial class ClientEffectCommandFactory
{
    private void DecodeSummon(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 2072:
                // Fixed-template Plus followers are not level-indexed combat
                // pet groups. V15 Plus Init selector2/3 -> birth type5/6;
                // current fixed template and its full model/HP are authoritative.
                if (p[0] != 0 || p[1] != p[2] || p[1] is < 10001 or > ushort.MaxValue
                    || p[3] != 0 || p[4] != 0 || p[5] is not (2 or 3))
                    throw new FormatException("fixed-follower-plus-parameters-unqualified");
                var followerId = checked((uint)Integer(p[1]));
                var follower = definitions.ReadSummonBiology(followerId);
                output.Once.Add(new CandidateEffectSummonCommand(macro.SourceSlot, follower, 1, 0, true)
                {
                    OwnedType = p[5] == 2 ? (ushort)5 : (ushort)6, PassiveFollower = true,
                    UseCharacterLevel = true, SourceEffectId = definition.EffectId,
                    ResolveOwnedDefinition = (_, replacement) => replacement == 0 ? follower : definitions.ReadSummonBiology(replacement)
                });
                break;
            case 2077 or 1080:
                DecodeOwnedSummon(definition, macro, output);
                break;
            case 1995:
                if (p[0] is < 1 or > ushort.MaxValue || p.Skip(1).Any(v => v != 0))
                    throw new FormatException("forced-skill-extra-controls-unqualified");
                var forcedSkill = checked((ushort)Integer(p[0]));
                output.Once.Add(new CandidateEffectForcedSkillCommand(macro.SourceSlot, forcedSkill,
                    (biology, level) => definitions.ReadOwnedSummonAction(biology, forcedSkill, level)));
                break;
            case 2078:
                // V15 8C0C0C emits P1 P2 P4 P5 P6 literal1. P3 is unused;
                // P5 is an old presentation argument, P6 is the birth selector.
                if (p[0] is < 0 or > short.MaxValue || p[1] is < 1 or > ushort.MaxValue
                    || p[2] != 0 || p[3] < 0 || p[4] is < 0 or > ushort.MaxValue || p[5] != 9)
                    throw new FormatException("owned-summon-birth-type-or-controls-unqualified");
                var group = checked((uint)Integer(p[1]));
                output.Once.Add(new CandidateEffectSummonCommand(macro.SourceSlot,
                    definitions.ReadOwnedSummonBiology(group, 1), 1, 0, true)
                {
                    OwnedType = 9, SourceEffectId = definition.EffectId, TemplateGroup = group,
                    LevelOffset = checked((short)Integer(p[0])), PresentationEffectId = Integer(p[3]),
                    ResolveOwnedDefinition = (level, replacement) => definitions.ReadOwnedSummonBiology(group, level, replacement)
                });
                break;
            case 2087:
                if (p.Any(v => v is < -100 or > 500)) throw new FormatException("owned-summon-inherited-attribute-domain");
                output.Once.Add(new CandidateEffectPetAttributesCommand(macro.SourceSlot,
                    Array.AsReadOnly(p.Select(Integer).ToArray()), definition.EffectId));
                break;
            case 1070:
                // V15 8B8537 emits all six inputs. B39BA0: ID, count,
                // FX ID / signed-short bone, lifetime tenths, position selector.
                var summonId = EffectId(p[0]);
                var summonCount = checked((ushort)Integer(p[1]));
                var summonLifetime = Integer(p[4]);
                if (summonCount is < 1 or > 10 || summonLifetime < 0 || p[5] is not (0 or 1))
                    throw new FormatException("summon-count-lifetime-or-position-domain");
                var summonFx = checked((int)Integer(p[2]));
                var summonBone = checked((short)Integer(p[3]));
                if (summonFx < 0 || summonFx > 0 && !definitions.HasActorPresentation(summonFx))
                    throw new FormatException($"summon-presentation-effect.ini/s{summonFx:D5}-unavailable");
                var fixedDefinition = definitions.ReadSummonBiology(summonId);
                var emitter = LocalSceneInteraction.FromDefinition(fixedDefinition).Type == 4
                    ? QualifyFixedEmitter(fixedDefinition, summonLifetime) : null;
                output.Once.Add(new CandidateEffectSummonCommand(macro.SourceSlot,
                    fixedDefinition, summonCount, summonLifetime, p[5] == 1)
                    { PresentationEffectId = summonFx, PresentationBone = summonBone,
                        SourceEffectId = definition.EffectId, FixedEmitterProfile = emitter });
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeSceneEvent(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 1076:
                var map = checked((uint)Integer(p[0]));
                var sceneEvent = EffectId(p[1]);
                if (p.Skip(2).Any(v => v != 0)) throw new FormatException("item-event-extra-parameters");
                output.Once.Add(new CandidateEffectSceneEventCommand(macro.SourceSlot, map, sceneEvent));
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeMovement(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 1802 or 1809 or 1810 or 1813:
                if (macro.Kind is 1809 or 1810 or 1813 && p.Skip(4).Any(v => v != 0))
                    throw new FormatException("distance-goto-extra-controls");
                var action = checked((ushort)(Integer(p[1]) + 100));
                if (action == 103) action = 108;
                if (macro.Kind is 1809 or 1810 && action == 104) action = 110;
                if (action is < 101 or > 111) throw new FormatException("distance-goto-action-domain");
                var move = new CandidateEffectDisplacementCommand(macro.SourceSlot, Scalar(p[0]), action,
                    MoveSpeed(p[2]), true, Scalar(p[3]));
                // V15 8B91B3 emits DistanceGoto to stream0 (hit/Once),
                // whereas 1809 belongs to the pre-action movement stream.
                // Both preserve P4 as the final positional offset.
                if (macro.Kind is 1810 or 1813) output.Once.Add(move); else output.Movement.Add(move);
                break;
            case 1804:
                output.Once.Add(new CandidateEffectDisplacementCommand(macro.SourceSlot, Scalar(p[0]), 105,
                    MoveSpeed(p[2]), false, 0));
                break;
            case 1807:
                if (p.Any(v => v != 0)) throw new FormatException("distance-summon-extra-controls-unqualified");
                // V15 AF1430 pulls the victim, native action102 at speed100.
                output.Once.Add(new CandidateEffectDisplacementCommand(macro.SourceSlot, 0, 102, 100, false, 0));
                break;
            case 1996:
                // V15 LifeFloatDown P1 only controls the auxiliary hit reaction.
                // Zero is the current active-descent family; preserve other inputs as a gap.
                if (p.Any(v => v != 0)) throw new FormatException("life-float-down-reaction-unqualified");
                output.Once.Add(new CandidateEffectFloatDownCommand(macro.SourceSlot));
                break;
            case 1997:
                if (p.Skip(1).Any(v => v != 0)) throw new FormatException("active-life-float-extra-controls");
                var activeMilliseconds = Integer(p[0]);
                if (activeMilliseconds == -1)
                {
                    output.Once.Add(new CandidateEffectTraceFloatCommand(macro.SourceSlot));
                    break;
                }
                // Candidate V15 definition+22 bit4 selects accumulation8.
                // Retain current raw flags; this is not a confirmed Impact bit name.
                output.Once.Add(new CandidateEffectActiveFloatCommand(macro.SourceSlot,
                    TimeSpan.FromMilliseconds(activeMilliseconds > 0 ? activeMilliseconds : 1000),
                    (definition.Flags & 0x40000) != 0));
                break;
            case 2000:
                var milliseconds = Integer(p[0]);
                if (milliseconds == -1) throw new FormatException("life-float-trace-participant-unavailable");
                output.Once.Add(new CandidateEffectFloatCommand(macro.SourceSlot,
                    TimeSpan.FromMilliseconds(milliseconds > 0 ? milliseconds : 1000)));
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeAttribute(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 2046 or 2062:
                output.AgainstTargetRateLimit ??= definitions.AttributeAgainstTargetRateLimit;
                var againstFactory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
                var againstProjection = PlayerAttributeMacroFactory.Project(definition with { Macros = [macro], EventMacroSlots = [] },
                    new(AttributeSourceKind.Buff, "compile"), againstFactory, againstTargetRateLimit: output.AgainstTargetRateLimit);
                if (!againstProjection.Complete) throw new FormatException(againstProjection.Gaps[0].Reason);
                output.BasicAttributes.Add(macro);
                break;
            case 2052 or 2103 or 2115 or 2162 or 2163 or 2165 or 2202 or 2204 or 2205 or 2206 or 2208 or 2209 or 2216 or 2180 or 2185 or 2186 or 2038 or 2039 or 2086 or 2059 or 2089 or 2123 or 2054:
                _ = ProjectSharedModifier(definition, macro);
                output.BasicAttributes.Add(macro);
                break;
            case 2051:
                if (p.Take(3).All(v => v == 0) || p[1] is < 0 or > 1000 || p.Skip(3).Any(v => v != 0))
                    throw new FormatException("movement-fixed-or-extra-owner-unavailable");
                _ = checked((int)Integer(p[0]));
                _ = checked((int)Integer(p[1]));
                _ = checked((int)Integer(p[2]));
                output.BasicAttributes.Add(macro);
                break;
            case 2001 or 2002 or 2081 or 2082 or 2085 or 2088 or 2043 or 2091 or 2033 or 2034 or 2041 or 2042 or 2044 or 2048 or 2167 or 2168 or 2169:
                if (macro.Kind == 2033) output.DamageRateLimit ??= definitions.AttributeDamageRateLimit;
                var validator = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
                var projected = PlayerAttributeMacroFactory.Project(definition with { Macros = [macro], EventMacroSlots = [] },
                    new(AttributeSourceKind.Buff, "compile"), validator, damageRateLimit: output.DamageRateLimit,
                    levelAttributeBasis: macro.Kind == 2082 ? [1, 1, 1, 1, 1, 1] : null);
                if (!projected.Complete) throw new FormatException(projected.Gaps[0].Reason);
                if (projected.Contributions.Any(c => !PlayerBattleAttributeSnapshot.IsQualified(c.Definition)))
                    throw new FormatException("attribute-formula-owner-unavailable");
                output.BasicAttributes.Add(macro);
                break;
            case 2164:
                // Current .58 rows130321..327 map physical0 and elements1..6.
                // Start/lifetime and latest-active ordering remain an
                // explicitly qualified local policy, not V15 evidence.
                var nativeAttribute = checked((ushort)Integer(p[0]));
                if (nativeAttribute > 6 || p.Skip(1).Any(v => v != 0))
                    throw new FormatException("attribute-override-controls");
                output.Attributes.Add(new(macro.SourceSlot, nativeAttribute));
                break;
            case 2050 or 2142:
                foreach (var row in ProjectSharedModifier(definition, macro).Contributions)
                {
                    var field = row.Definition.CombatRole switch
                    {
                        CombatAttributeRole.ReceivedSkillRate => CandidateEffectElementField.ReceivedSpellRate,
                        CombatAttributeRole.SkillSelfRate => CandidateEffectElementField.SelfSpellRate,
                        CombatAttributeRole.SkillCriticalRate => CandidateEffectElementField.CriticalRate,
                        CombatAttributeRole.SkillCriticalDamage => CandidateEffectElementField.CriticalDamage,
                        _ => throw new InvalidDataException("element-command-role-unmapped")
                    };
                    output.Start.Add(new(macro.SourceSlot, checked((byte)row.Definition.Condition.SkillElement!.Value), field,
                        checked((short)row.Value), macro.Kind == 2050));
                }
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeFixedHealth(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // Current fixed signed HP family; V15 HP B0771C..B07757 multiplies
        // the flat endpoints by stack, then negative results use critical.
        // Variable ranges and extra modes retain explicit gaps.
        if (definition.Kind is not (1 or 2) || p[0] is < -int.MaxValue or > int.MaxValue || p[0] != decimal.Truncate(p[0])
            || p[1] != p[0] || p.Skip(2).Any(v => v != 0))
            throw new FormatException("fixed-hp-recovery-range-or-extra-mode-unqualified");
        var command = new CandidateEffectPeriodicHealthAction(macro.SourceSlot, definition.EffectId, 0, 0, 0, 1, null)
            { EffectKind = p[0] < 0 ? 2u : 1u, FixedHealthAmount = p[0] >= 0 ? checked((int)p[0]) : null,
                FixedDamageAmount = p[0] < 0 ? checked((int)-p[0]) : null };
        if (definition.CandidatePeriodTenths > 0) output.Periodic.Add(command);
        else output.Once.Add(command);
    }

    private void DecodeFlatHealthOnce(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // V15 Decode1001@8B7AF2 emits HP P1 P2 literal1 0 0 to Once.
        if (p[0] is < 0 or > int.MaxValue || p[0] != decimal.Truncate(p[0]) || p[1] != p[0]
            || p.Skip(2).Any(v => v != 0)) throw new FormatException("flat-hp-once-range-or-extra-mode-unqualified");
        output.Once.Add(new CandidateEffectPeriodicHealthAction(macro.SourceSlot, definition.EffectId, 0, 0, 0, 1, null)
            { EffectKind = 1, FixedHealthAmount = checked((int)p[0]) });
    }

    private void DecodeImmediateHealth(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (definition.Kind != 1 || p[0] is < 0 or > 100 || p[0] != decimal.Truncate(p[0])
            || p[1] != 0 && p[1] != p[0] || p.Skip(2).Any(v => v != 0))
            throw new FormatException("hp-plus-rate-extra-mode-unqualified");
        output.Once.Add(new CandidateEffectPeriodicHealthAction(macro.SourceSlot, definition.EffectId, 0,
            checked((short)p[0]), checked((short)p[0]), 1, null)
            { EffectKind = 1, UsesTargetMaxHp = true, TruncateMaxHpRate = p[1] != 0 && p[1] == p[0] });
    }

    private void DecodeControl(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 2055:
                // The six numeric switches emit commands on nonzero,
                // not one counter per parameter value. When all first
                // three are nonzero V15 also mutates repeat policy and
                // inserts a hidden server-generated Start child plus
                // NoDodge (a qualified no-op in V15). Keep that lifecycle
                // under a business identity, never publish the old ID18.
                var channels = new[] { CandidateEffectControl.NoMove, CandidateEffectControl.NoAttack,
                    CandidateEffectControl.NoMagic, CandidateEffectControl.NoBuff,
                    CandidateEffectControl.NoDebuff, CandidateEffectControl.NoItem };
                for (var i = 0; i < channels.Length; i++)
                    if (p[i] != 0) output.Controls.Add(new(macro.SourceSlot, channels[i]));
                if (p.Take(3).All(v => v != 0))
                    output.Generated.Add(new(macro.SourceSlot, CandidateGeneratedSystemEffectKind.AntiStun));
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeCondition(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 3101:
                // Current received-hit roads pair P2=50/80 with explicit
                // below-HP descriptions. P1 may additionally require a type
                // (e.g. the holy frost rider); both predicates must hold.
                // MP and the remaining controls have no qualified inputs.
                if (p[0] is < 0 or > uint.MaxValue || p[0] != decimal.Truncate(p[0])
                    || p[1] is < 0 or > 100 || p[1] != decimal.Truncate(p[1])
                    || p.Skip(2).Any(v => v != 0) || p[0] == 0 && p[1] == 0)
                    throw new FormatException("effect-type-hp-or-extra-controls-unqualified");
                if (p[0] != 0)
                    output.Conditions.Add(new(checked((uint)p[0]), 1, short.MaxValue, true, false) { ByType = true });
                if (p[1] != 0)
                    output.ActorConditions.Add(new(macro.SourceSlot, 0, 0, 0) { HpBelowPercent = checked((ushort)p[1]) });
                break;
            case 3102 or 3105:
                if (p[0] is < 1 or > uint.MaxValue || p.Skip(1).Any(v => v != 0))
                    throw new FormatException("effect-type-hp-or-extra-controls-unqualified");
                // V15 8BF3E8 -> AFBFB0/AFC1C0: 3105 tests the caster,
                // requiring the type to be present. Nonzero HP/MP controls
                // need their own qualified inputs and remain rejected.
                output.Conditions.Add(new(checked((uint)p[0]), 1, short.MaxValue,
                    macro.Kind is 3101 or 3105, macro.Kind == 3105) { ByType = true });
                break;
            case 3103 or 3104 or 3107 or 3109:
                if (!predicates.TryMapStackCondition(numeric, out var condition, out var reason))
                    throw new FormatException(reason);
                output.Conditions.Add(condition!);
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeChildEffect(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 7001 or 7002 or 7004:
                int selectorOffset = macro.Kind == 7001 ? 0 : 1;
                var targetMode = Integer(p[selectorOffset]);
                var friendMode = Integer(p[selectorOffset + 1]);
                var targetRadius = checked((short)Integer(p[selectorOffset + 2]));
                if (targetMode is not (1 or 3 or 4 or 5 or 6 or 7 or 8 or 13) || targetRadius < 0
                    || targetMode == 5 && targetRadius == 0 || targetMode == 3 && friendMode != 1)
                    throw new FormatException($"effect-target-selection-mode-{targetMode}-scene-owner-unavailable");
                if (friendMode is < 0 or > 2)
                    throw new FormatException("effect-target-friend-selector-domain");
                int? targetProbability = macro.Kind is 7002 or 7004 ? Integer(p[0]) : null;
                if (targetProbability is <= 0) throw new FormatException("effect-target-probability-domain");
                var targetDuration = Duration(p[selectorOffset + 4]);
                var command = new CandidateEffectTargetChildCommand(macro.SourceSlot,
                    EffectId(p[selectorOffset + 3]), targetDuration == 0 ? -1 : targetDuration,
                    targetProbability, macro.Kind == 7001 && Integer(p[5]) > 0 || targetMode is 6 or 13, macro.Kind == 7001)
                    { TargetMode = (byte)targetMode, Friendship = (byte)friendMode, Radius = targetRadius };
                // Current timed auras pair 7004 with 7001. The former executes
                // on application; the latter selects recipients at each tick.
                // This is a local candidate phase policy supported by their
                // current descriptions and period, separate from V15 layout.
                // V15 Decode7002@8BB0DB emits stream+0x420 (End),
                // 7004@8BAF57 stream+0x2C0 (Start), 7001 stream0.
                if (macro.Kind == 7002) output.End.Add(command);
                else if (macro.Kind == 7001 && definition.CandidatePeriodTenths > 0) output.Periodic.Add(command);
                else output.Once.Add(command);
                break;
            case 1083:
                // AF38D0/AF3C30: p1 is C_Enchant conflict/type group,
                // not a child effect ID. One roll precedes layer expansion.
                var groupValue = Integer(p[0]);
                if (groupValue < 1)
                    throw new FormatException("effect-by-type-current-group-domain");
                // Match original current resource identities. The client
                // display loader narrows field39 to WORD; server business
                // matching must not alias80521 with14985 (or other collisions).
                var group = checked((uint)groupValue);
                var typeChance = checked((short)Integer(p[1]));
                var typeDuration = checked((short)Integer(p[3]));
                if (group == 0 || typeChance == 0 || typeDuration < 0)
                    throw new FormatException("effect-by-type-controls");
                output.Once.Add(new CandidateEffectChildByTypeCommand(macro.SourceSlot, group, typeChance,
                    EffectId(p[2]), typeDuration, Integer(p[4]) != 0, Integer(p[5]) != 0));
                break;
            case 1084:
                // 8B705C -> AF43D0/AF4F60: both child participants are
                // the caster; p4 is a nonzero level-zero switch. p5/6
                // have no decoder consumer, so unexplained values fail.
                var casterChance = checked((short)Integer(p[0]));
                if (casterChance == 0 || p.Skip(4).Any(v => v != 0))
                    throw new FormatException("next-effect-caster-controls");
                output.Once.Add(new CandidateEffectChildCommand(macro.SourceSlot, [EffectId(p[1])],
                    Duration(p[2]), casterChance, false, false, Integer(p[3]) != 0)
                    { AtCaster = true, SaveSelfEffect = true });
                break;
            case 1081:
                var otherChance = checked((short)Integer(p[0]));
                if (otherChance == 0 || p[3] is not (0 or 1) || p.Skip(4).Any(v => v != 0))
                    throw new FormatException("next-effect-other-controls");
                // 8B9FFE: EffectNextID2Other p2 p1 p3 1 p4.
                // AF4A00/AF4A0C swap target/caster; p4 selects level0.
                output.Once.Add(new CandidateEffectChildCommand(macro.SourceSlot, [EffectId(p[1])],
                    Duration(p[2]), otherChance, false, true, p[3] == 1));
                break;
            case 1082:
                var chance = checked((short)Integer(p[0]));
                var child = EffectId(p[1]);
                var duration = Duration(p[2]);
                // Native Init rejects zero, not values outside1..100.
                // Execute compares the signed probability with rand%100.
                // Selector2 creates a separate delayed cast command;
                // other nonzero selectors take the participant swap.
                // p5=1 passes literal level0 (AF4D25/AF4A15), not
                // a definition/caster level requiring another owner.
                if (chance == 0 || p[3] == 2 || p[4] is not (0 or 1) || p[5] != 0)
                    throw new FormatException("next-effect-controls");
                output.Once.Add(new CandidateEffectChildCommand(macro.SourceSlot, Array.AsReadOnly(new[] { child }),
                    duration, chance, false, p[3] != 0, p[4] == 1));
                break;
            case 7011:
                var children = p.Take(5).Where(v => v != 0).Select(EffectId).ToArray();
                if (children.Length == 0) throw new FormatException("empty-next-random-vector");
                output.Once.Add(new CandidateEffectChildCommand(macro.SourceSlot, Array.AsReadOnly(children),
                    Duration(p[5]), 100, true, false, false));
                break;
            case 7020:
                var conditionalChildren = p.Take(5).Where(v => v != 0).Select(EffectId).ToArray();
                if (conditionalChildren.Length == 0) throw new FormatException("empty-conditional-child-vector");
                output.Once.Add(new CandidateEffectConditionalChildrenCommand(macro.SourceSlot,
                    Array.AsReadOnly(conditionalChildren), Duration(p[5])));
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private void DecodeRemoval(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var numeric = macro.Command!;
        var p = numeric.Parameters;
        switch (macro.Kind)
        {
            case 1821:
                if (p.Take(4).Any(v => v is < 0 or > short.MaxValue) || p.Skip(4).Any(v => v is < 0 or > short.MaxValue))
                    throw new FormatException("dispel-probability-count-type-domain");
                for (int pair = 0; pair < 2; pair++)
                    if (p[pair * 2] != 0 && p[pair * 2 + 1] != 0)
                        output.Once.Add(new CandidateEffectDispelCommand(macro.SourceSlot, (uint)(pair + 1),
                            Integer(p[pair * 2]), checked((ushort)Integer(p[pair * 2 + 1])),
                            checked((ushort)Integer(p[4])), checked((ushort)Integer(p[5]))));
                break;
            case 1823:
                var remove = p.Where(v => v != 0).Select(Integer).ToArray();
                if (remove.Length == 0) throw new FormatException("empty-remove-vector");
                // Current gem stack/party descriptions require clearing the
                // source's accumulated buff when the child targets teammates.
                // Signed references select caster; absolute value remains an ID.
                foreach (var group in remove.GroupBy(value => value < 0))
                    output.Once.Add(new CandidateEffectRemoveCommand(macro.SourceSlot,
                        Array.AsReadOnly(group.Select(value => checked((uint)Math.Abs((long)value))).ToArray()))
                        { AtCaster = group.Key });
                break;
            default: throw new InvalidOperationException("Macro registered to the wrong command family.");
        }
    }

    private static int Integer(decimal value) => value == decimal.Truncate(value)
        ? checked((int)value) : throw new FormatException("nonintegral-native-command-input");
    private static float Scalar(decimal value) => float.IsFinite((float)value) ? (float)value
        : throw new FormatException("distance-goto-nonfinite-input");
    private static ushort MoveSpeed(decimal value)
    {
        var speed = Integer(value);
        if (speed == 0) speed = 100;
        return speed is >= 1 and <= 999 ? (ushort)speed : throw new FormatException("distance-goto-speed-domain");
    }
    private static uint EffectId(decimal value)
    {
        var id = Integer(value);
        return id > 0 ? (uint)id : throw new FormatException("invalid-current-effect-reference");
    }
    // NextID passes the signed DWORD unchanged to FactoryEffectToLife.
    // -1 is direct execution, -2 is permanent; zero and other negative
    // values are finite deadlines, not definition/default duration aliases.
    private static int Duration(decimal value) => Integer(value);
}
