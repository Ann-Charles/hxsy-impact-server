using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Formal Session adapter into the existing shared ordered executor. Skill IDs,
// roots, element codes, timelines and formula levels all remain current data.
public static partial class PlayerSkillExecutionAdapter
{
    private const string Policy = SharedSceneInstance.OrdinarySpellRuntimePolicy;
    // Trusted self-control event roots share the ordinary runtime selected for
    // this scene. A second owner would lose lifetime/counter state across casts.
    public static bool TryPrepareRuntime(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, out CandidateCombatEffectRuntime? runtime,
        out IReadOnlyDictionary<CombatEffectEntity, uint>? sourceKeys, float? friendlyRadius = null,
        CombatEffectEntity? friendlyTarget = null, IReadOnlyList<uint>? selfRoots = null)
    {
        sourceKeys = null;
        if (!scene.TrySelectCombatEffectRuntime(services.Effects.GetRuntimeKey(Policy), random =>
            scene.CreateOrdinarySpellEffectRuntime(services.Effects.Programs.Get, random), out runtime)) return false;
        runtime!.ConfigureTemporarySwapMarkers(services.Effects.TemporarySwapMarkers);
        return scene.TryPrepareSpellParticipants(source, runtime, out sourceKeys, friendlyRadius, friendlyTarget: friendlyTarget,
            selfRoots: selfRoots);
    }
    private const string Provenance = "Impact .58 canonical spell/effect/biology/weapon identities; "
        + "local ordinary-scene baseline without alternate template, form or external element owner; "
        + "V15 ZoneServer 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f "
        + "985E60/986890 candidate with S_Parameter 1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086 "
        + "100..105=20,106..111=25,440=300; values are reference candidates, not Impact parameter mappings";

    public static bool TryAttach(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, MainWeaponCombatCapability weapon,
        CurrentUnmodifiedSpellSourceQualification sourceQualification,
        IReadOnlyDictionary<uint, CandidatePlayerMeleeTarget> targetProfiles,
        ScenePlayerTargetSkillProfile profile, out ScenePlayerTargetSkillProfile? result, out string? reason)
    {
        result = null;
        reason = "skill-generic-element-baseline-unavailable";
        var definition = profile.Definition;
        if (definition.IsActionlessTargetCommand)
            return TryAttachTargetCommand(scene, source, services, sourceQualification, profile, out result, out reason);
        // The common producer qualifies the complete equipment macro set.
        // Basic and conditional equipment channels are already compiled by the
        // attribute owner and selected from its snapshot by the damage entry.
        if (!services.Effects.BiologyAttributes.IsCurrentSample || !sourceQualification.State.IsComplete
            || definition.RegisteredFormulaSelection?.Modifiers != sourceQualification.Formula
            || !weapon.CanResolveOutgoingCombat || weapon.AttackAttribute > 6
            || definition.Damage.Attribute is < 0 or > 6
            || definition.Damage.AttrPlusRate != 0) return false;
        var ids = definition.EffectIds.Where(id => id != 0).ToArray();
        if (ids.Length != 0 && definition.RootEffects?.CandidateDurationTenths is not (>= 0 or -1 or -2))
        { reason = "skill-generic-zero-duration-notification-unavailable"; return false; }
        foreach (var id in ids)
        {
            var lookup = services.Effects.Programs.Get(id);
            if (lookup.Program is not { } program || program.Gaps.Count != 0)
            { reason = $"effect{id}: {lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? [])}"; return false; }
        }
        if (!TryPrepareRuntime(scene, source, services, out var runtime, out var sourceKeys))
        { reason = "skill-scene-effect-participants-unavailable"; return false; }
        if (!TryQualifyAdditionalRoots(services, definition, runtime!, out var additionalRoots, out reason)) return false;
        if (!TryCreateMovementSource(services, runtime!, ids, definition, profile.Preparation is null,
            out var movement, out reason)) return false;
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        // Current shape16 bounded melee has no warning angle/extent. Its
        // empty-area continuation and area hits follow the observed gameplay
        // contract; the existing range and group12 remain the radius inputs.
        var keepingArea = profile.KeepingMaximumDuration is not null && profile.Preparation is null
            && definition.TargetMode == 4 && definition.AreaShapeMode == 16 && definition.AreaShapeExtent == 0;
        var keepingRadius = keepingArea ? Math.Max(0, definition.MaximumRange
            + scene.ReadCombatAttributes(caster)!.Modifiers.SpellModifier(12, definition.SpellGroup)) : profile.MaximumRange;
        if (keepingArea && (!float.IsFinite(keepingRadius) || keepingRadius <= 0))
        { reason = "keeping-area-radius-unqualified"; return false; }
        var targetBiology = new Dictionary<uint, uint>();
        var casterResourceRoots = profile.KeepingMaximumDuration is not null && profile.Preparation is null
            ? ids.Where(id => CandidateSkillCasterResources.Select(services.Effects.Programs.Get(id).Program!,
                services.Effects.Programs.Get).Count != 0).ToArray() : [];
        var hitPrograms = casterResourceRoots.ToDictionary(id => id, id =>
        {
            var program = services.Effects.Programs.Get(id).Program!;
            var moved = CandidateSkillCasterResources.Select(program, services.Effects.Programs.Get);
            var hit = program with { Once = Array.AsReadOnly(program.Once.Where(command => !moved.Contains(command)).ToArray()) };
            // Pin this qualified phase projection for refresh/expiry. Preserve
            // current identity and keep event-projection semantics separate.
            return hit with { Definition = hit.Definition with { RuntimeProgram = hit } };
        });
        var secondaryAreaPrograms = keepingArea ? ids.Select(id => hitPrograms.GetValueOrDefault(id)
            ?? services.Effects.Programs.Get(id).Program!).Where(program => program.Once
                .OfType<CandidateEffectDisplacementCommand>().Any(command => command.MoveCaster))
            .ToDictionary(program => program.Definition.EffectId, program =>
            {
                // Area recipients keep their complete roots and debuffs. Only
                // one pursuit anchor owns this cut's caster displacement.
                var hit = program with { Once = Array.AsReadOnly(program.Once
                    .Where(command => command is not CandidateEffectDisplacementCommand { MoveCaster: true }).ToArray()) };
                return hit with { Definition = hit.Definition with { RuntimeProgram = hit } };
            }) : new Dictionary<uint, CandidateCombatEffectProgram>();
        result = profile with
        {
            KeepingArea = keepingArea,
            AdditionalRoots = additionalRoots,
            CasterResources = casterResourceRoots.Length != 0 ? new(runtime!, Array.AsReadOnly(casterResourceRoots),
                "Current bounded keeping resource-only caster child; V15 AddSelfKeepEffect candidate cast phase") : null,
            KeepingTargets = profile.KeepingMaximumDuration is not null
                ? new ScenePlayerTargetSkillAreaPolicy(keepingRadius, targetProfiles,
                    state => services.Effects.TryQualifyOrdinarySpellTarget(state, out _),
                    "Current bit36 bounded keeping; range/group12 circle and independent pursuit anchor candidate")
                {
                    TargetAttributesQualified = (state, frame) => services.Effects.TryQualifyOrdinarySpellTarget(state, out _, frame),
                    TargetAttributesDiagnostic = (state, frame) => services.Effects.TryQualifyOrdinarySpellTarget(state, out var diagnostic, frame)
                        ? null : diagnostic
                }
                : null,
            Movement = movement,
            OrderedEffects = new(runtime!, (context, execution) =>
            {
                var target = new CombatEffectEntity(context.Target.Actor.ActorId, context.Target.Incarnation);
                targetBiology[context.Target.Actor.ActorId] = context.Target.Actor.BiologyId;
                if (!targetProfiles.TryGetValue(context.Target.Actor.BiologyId, out var attributes)
                    || services.Effects.BiologyAttributes.Get(context.Target.Actor.BiologyId).Definition is not { NativeCode: <= 6 } template)
                    return null;
                var overrideState = execution.AttributeState(target);
                if (!overrideState.Qualified)
                {
                    var known = execution.KnownState(target);
                    if (known.Stacks.Keys.Any(key => known.Programs(key, services.Effects.Programs.Get)
                            .Any(program => program is null || program.AttributeOverrides.Count != 0))) return null;
                    overrideState = new(ushort.MaxValue, Provenance);
                }
                var baseline = new CandidatePlayerSkillElementModifiers(
                    definition.Damage.Attribute is >= 1 and <= 6 && weapon.AttackAttribute == definition.Damage.Attribute
                        && (definition.WeaponMask == 0 || (definition.WeaponMask & weapon.Definition.WeaponClassMask) != 0),
                    20, 0, 0, 300, 0, 0, 0, false, 25, 0, 0, Provenance);
                var selected = overrideState.Resolve(new(ushort.MaxValue, false, null, true, template.NativeCode));
                if (!selected.Qualified) return null;
                // Both source and target channels are selected by the common
                // damage entry from their staged public snapshots.
                var elements = baseline with
                {
                    TargetMatchesSpellElement = definition.Damage.Attribute is >= 1 and <= 6 && selected.Code == definition.Damage.Attribute
                };
                return new(context.Profile.Attacker, attributes, elements)
                {
                    Conditions = new(SkillElement: definition.Damage.Attribute, SkillGroup: definition.SpellGroup, TargetAttribute: template.NativeCode,
                        WeaponType: weapon.Definition.ItemType, SkillWeaponMask: definition.WeaponMask,
                        TargetCategory: context.Target.Placement.CombatClassification?.Category)
                    // Against-target uses the immutable template input. The
                    // override above changes only same-element reduction.
                };
            }, (context, execution) =>
            {
                if (!services.Effects.TryQualifyUnmodifiedSpellSource(execution.KnownState(caster), out var qualified, out _,
                    execution.ReadPlayerAttributes(caster))
                    || !targetBiology.TryGetValue(context.Plan.TargetActorId, out var biologyId)) return null;
                if (!services.Effects.TryQualifyOrdinaryBiologyRoot(biologyId, out var eligible)) return null;
                var gates = ids.ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(
                    eligible && context.HpAfter > 0, true,
                    "Current template field12/0x8000 + V15 candidate ordinary target, no special form/type owner; virtual post-damage HP"));
                var roots = CandidatePlayerSpellEffectRoots.CreateRegistered(context.Plan.Profile.Definition, caster,
                    new(context.Plan.TargetActorId, context.Plan.TargetIncarnation), PlayerSkillMacroTiming.Duration(qualified!.Duration,
                        definition.SpellGroup, execution.ReadPlayerAttributes(caster)!, profile.StarballCast?.Points ?? 0), gates)
                    .Select(application => !context.ApplyCasterDisplacement
                        && secondaryAreaPrograms.TryGetValue(application.EffectId, out var secondary)
                            ? application with { ProgramOverride = secondary }
                            : hitPrograms.TryGetValue(application.EffectId, out var hitProgram)
                                ? application with { ProgramOverride = hitProgram } : application).ToArray();
                if (context.Plan.Profile.Charge is { } targetCharge
                    && targetCharge.ReleaseEffects(context.Plan.ChargeStage) is { Count: > 0 } releaseRoots)
                {
                    var riderDefinition = context.Plan.Profile.Definition with { EffectIds = releaseRoots };
                    var riderGates = releaseRoots.Distinct().ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(
                        eligible && context.HpAfter > 0, true, "Current held key0/key1 release roots; local stage-selected impact phase"));
                    roots = roots.Concat(CandidatePlayerSpellEffectRoots.CreateRegistered(riderDefinition, caster,
                        new(context.Plan.TargetActorId, context.Plan.TargetIncarnation), PlayerSkillMacroTiming.Duration(qualified.Duration,
                            definition.SpellGroup, execution.ReadPlayerAttributes(caster)!), riderGates)).ToArray();
                }
                if (context.Plan.Profile.DualPistolCast is { Bullet: { } bullet } pistol
                    && pistol.IsHitPhase(context.SliceIndex, context.Plan.Profile.EffectKeys))
                    roots = roots.Append(new CandidateCombatEffectApplication(bullet.HitEffectId, caster,
                        new(context.Plan.TargetActorId, context.Plan.TargetIncarnation), pistol.Level, 1, -1)
                    {
                        SpellSource = context.Plan.Profile.Definition,
                        RootAdmission = new(new(eligible && context.HpAfter > 0, true,
                            "Current dual-pistol same-icon hostile wrapper; local first-effect-key phase"), 100,
                            "Current six carrier/wrapper graph; cast consumes one FIFO bullet")
                    }).ToArray();
                return roots;
            }, Provenance),
            BuffNotifications = new((batch, _) => CurrentOrdinaryEffectBuffBindings.Resolve(batch,
                transition => sourceKeys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Local candidate opaque scene-incarnation source key; current ordinary buff metadata"), Provenance)
        };
        reason = null;
        return true;
    }

    public static bool TryAttachSelf(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, CurrentUnmodifiedSpellSourceQualification qualification,
        ScenePlayerTargetSkillProfile profile, out ScenePlayerTargetSkillProfile? result, out string? reason,
        ScenePlayerTraceSkillSource? originalTrace = null, IReadOnlySet<CombatEffectEntity>? publishedInterest = null)
    {
        result = null; reason = "self-skill-effect-graph-unavailable";
        float friendlyRadius = 0;
        if (profile.Definition.TargetMode == 3
            && !CandidateCenteredFriendlySpellRadius.TrySelect(profile.Definition, out friendlyRadius))
        { reason = "friendly-skill-centered-range-unmapped"; return false; }
        if (!profile.Definition.IsSelfEffectCast
            || !TryPrepareRuntime(scene, source, services, out var runtime, out var keys,
                profile.Definition.TargetMode == 3 ? friendlyRadius : null,
                profile.FriendlyTarget, profile.Definition.EffectIds)) return false;
        foreach (var id in profile.Definition.EffectIds)
        {
            var lookup = services.Effects.Programs.Get(id);
            if (lookup.Program is not { Gaps.Count: 0 })
            { reason = $"effect{id}: {lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? [])}"; return false; }
        }
        if (!TryQualifyAdditionalRoots(services, profile.Definition, runtime!, out var additionalRoots, out reason)) return false;
        if (!TryResolveSelfSpellHitApplications(scene, source, services, runtime!, profile.Definition,
                out _, out reason)) return false;
        ScenePlayerAirSkillSource? airSkill = null;
        ScenePlayerTraceSkillSource? traceSkill = null;
        var onceCommands = profile.Definition.EffectIds.SelectMany(id => services.Effects.Programs.Get(id).Program!.Once).ToArray();
        var traceCommands = onceCommands.OfType<CandidateEffectTraceFloatCommand>().ToArray();
        if (traceCommands.Length != 0)
        {
            if (traceCommands.Length != 1 || profile.Definition.TargetMode != 1 || profile.FriendlyTarget is not null
                || onceCommands.Any(command => command is CandidateEffectActiveFloatCommand or CandidateEffectFloatDownCommand))
            { reason = "active-life-float-trace-self-graph-unqualified"; return false; }
            if (!scene.TryQualifyPlayerTraceSkill(source, runtime!, originalTrace, publishedInterest, out traceSkill, out reason))
                return false;
        }
        else if (originalTrace is not null)
        { reason = "active-life-float-trace-source-graph-changed"; return false; }
        if (profile.Definition.IsSelfMovementUtility)
        {
            var once = profile.Definition.EffectIds.SelectMany(id => services.Effects.Programs.Get(id).Program!.Once).ToArray();
            var active = once.OfType<CandidateEffectActiveFloatCommand>().ToArray();
            var dive = once.OfType<CandidateEffectFloatDownCommand>().ToArray();
            if (active is [{ Glide: true }] && dive.Length == 0) airSkill = new(runtime!, ScenePlayerAirSkillKind.Glide);
            else if (dive.Length == 1 && active.Length == 0) airSkill = new(runtime!, ScenePlayerAirSkillKind.Dive);
            else { reason = "utility-active-air-root-unqualified"; return false; }
        }
        if (!TryCreateMovementSource(services, runtime!, profile.Definition.EffectIds, profile.Definition,
            profile.Preparation is null, out var movement, out reason)) return false;
        var self = new CombatEffectEntity(source.ActorId, source.Token);
        CandidateEffectBatchProposal PrepareSelfEffects(ScenePlayerTargetSkillPlan? plan, TimeSpan now)
        {
            var active = plan?.Profile ?? profile;
            var definition = active.Definition;
            IReadOnlyDictionary<uint, CandidateCombatEffectProgram> commonPrograms = new Dictionary<uint, CandidateCombatEffectProgram>();
            if (plan is not null && active.Charge is { } charge)
            {
                definition = definition with { EffectIds = charge.ResolveSelfRoots(definition, plan.ChargeStage) };
                if (charge.ReplaceSelfReleaseRoots && charge.ReleaseEffects(plan.ChargeStage).Count != 0)
                    commonPrograms = charge.SelfReleaseCommonPrograms;
            }
            // Re-select live recipients and the actual stage's complete graph.
            // Full self-control variants replace their mutually exclusive base
            // root before Once runs, so one release cannot spawn both variants.
            if (!scene.TryPrepareSpellParticipants(source, runtime!, out keys,
                definition.TargetMode == 3 ? friendlyRadius : null, advanceActors: false,
                friendlyTarget: active.FriendlyTarget, selfRoots: commonPrograms.Keys.Concat(definition.EffectIds).ToArray()))
                throw new InvalidDataException("friendly-skill-effect-participants-unavailable");
            var recipients = scene.SelectPlayerRecoveryRecipients(source, definition, active.FriendlyTarget, active.MaximumRange);
            var duration = PlayerSkillMacroTiming.Duration(qualification.Duration, definition.SpellGroup,
                scene.ReadPlayerAttributes(source, advanceActors: false)!, active.StarballCast?.Points ?? 0);
            var eligibility = definition.EffectIds.Distinct().ToDictionary(id => id,
                _ => new CandidateSpellRootEffectEligibility(true, true, "Current self/party roots; exact live scene leases and held stage"));
            var applications = recipients.SelectMany(recipient => CandidatePlayerSpellEffectRoots.CreateRegistered(
                definition, self, recipient, duration, eligibility)).ToArray();
            if (commonPrograms.Count != 0)
            {
                var commonDefinition = active.Definition with { EffectIds = commonPrograms.Keys.ToArray() };
                var commonGates = commonPrograms.Keys.ToDictionary(id => id,
                    _ => new CandidateSpellRootEffectEligibility(true, true, "Current self-control base shared commands; variant1999 omitted"));
                var common = CandidatePlayerSpellEffectRoots.CreateRegistered(commonDefinition, self, self, duration, commonGates)
                    .Select(application => application with { ProgramOverride = commonPrograms[application.EffectId] });
                applications = common.Concat(applications).ToArray();
            }
            if (!TryResolveSelfSpellHitApplications(scene, source, services, runtime!, definition,
                    out var selfHits, out var hitReason)) throw new InvalidDataException(hitReason);
            var recovery = CreateTopLevelRecovery(definition, self, recipients);
            return recovery.Count != 0
                ? runtime!.PrepareRecoveryBatch(applications, selfHits, recovery, now)
                : PrepareSelfMacroBatch(runtime!, active, self, now, applications, selfHits);
        }
        result = profile with
        {
            ActiveAirSkill = airSkill,
            TraceAirSkill = traceSkill,
            AdditionalRoots = additionalRoots,
            Movement = movement,
            SelfEffects = now => PrepareSelfEffects(null, now),
            PlannedSelfEffects = (plan, now) => PrepareSelfEffects(plan, now),
            BuffNotifications = new((batch, _) => CurrentOrdinaryEffectBuffBindings.Resolve(batch,
                transition => keys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Current centered skill/common scene effect owner"), Provenance)
        };
        reason = null; return true;
    }

    private static CandidateEffectBatchProposal PrepareSelfMacroBatch(CandidateCombatEffectRuntime runtime,
        ScenePlayerTargetSkillProfile profile, CombatEffectEntity owner, TimeSpan now,
        IReadOnlyList<CandidateCombatEffectApplication> applications,
        IReadOnlyList<CandidateCombatEffectApplication> selfAttributes)
        => profile.StarballCast is { Selector: 35 or 36 } cast
            ? runtime.PrepareStarballBatch(applications, now, owner, cast, selfAttributes)
            : runtime.PrepareSelfAttributeBatch(applications, selfAttributes, now);

    private static bool TryQualifyAdditionalRoots(PlayerTargetSkillServices services,
        CurrentTargetedSkillDefinition definition, CandidateCombatEffectRuntime runtime,
        out ScenePlayerSkillAdditionalRootSource? result, out string? reason)
    {
        result = null; reason = null;
        if (definition.AdditionalRootEffects is not { } additional) return true;
        var effectId = additional.EffectId;
        var lookup = services.Effects.Programs.Get(effectId);
        if (lookup.Program is not { } program || program.Gaps.Count != 0)
        {
            reason = $"additional-root-effect{effectId}: "
                + (lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? []));
            return false;
        }
        var ownerGraph = program.Definition.Kind == 1 && IsOwnerSelfModifierGraph(services, program, new HashSet<uint>());
        var finiteOwnerEndGraph = additional.DurationTenths > 0 && IsFiniteOwnerEndModifierGraph(services, program);
        var ownerResourceGraph = IsShortOwnerResourceGraph(services, program, additional.DurationTenths);
        if (!IsSelfAttributeOnlyProgram(program) && !ownerGraph && !finiteOwnerEndGraph && !ownerResourceGraph
            && !(IsStarRelease(definition) && IsReleaseConditionalSelfProgram(program))
            && !(IsLanceRelease(definition) && IsLanceReleaseSelfProgram(services, program, new HashSet<uint>())))
        { reason = $"additional-root-effect{effectId}: original66..68-recipient-or-stage-unqualified"; return false; }
        // The current definition registration selects the reference level; the
        // request, actor level and rank never supply it here.
        var level = definition.RegisteredFormulaSelection?.FormulaKey ?? definition.FormulaKey;
        if (level == 0) { reason = "additional-root-master-level-unavailable"; return false; }
        result = new(runtime, effectId, level, additional.DurationTenths, additional.Provenance)
        { AllowSuppressed = ownerGraph || finiteOwnerEndGraph || ownerResourceGraph };
        return true;
    }

    // Positive owner roots may contain several attributes, bearer conditions
    // and non-swapping children. Spell-hit metadata is bound to a later exact
    // group/attacker by the existing Runtime; its child is not run at this cut.
    // Qualify the whole graph, never discard an unsupported command or slot.
    private static bool IsOwnerSelfModifierGraph(PlayerTargetSkillServices services,
        CandidateCombatEffectProgram program, HashSet<uint> path)
    {
        if (path.Count >= 32 || !path.Add(program.Definition.EffectId) || program.Gaps.Count != 0
            || program.EventProgram is not null || program.Definition.PeriodTenths != 0
            || program.Start.Count != 0 || program.End.Count != 0 || program.PeriodicCommands.Count != 0
            || program.PeriodicHealth.Count != 0 || program.Movement.Count != 0 || program.Controls.Count != 0
            || program.AttributeOverrides.Count != 0 || program.SpellGroups.Count != 0 || program.Forms.Count != 0
            || program.Rides.Count != 0 || program.Shields.Count != 0 || program.DeathProtections.Count != 0
            || program.HealthFloors.Count != 0 || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0 || program.ActorConditions.Count != 0 || program.PetModifiers.Count != 0
            || program.GeneratedStart.Count != 0) return false;
        foreach (var command in program.Once)
        {
            if (command is not CandidateEffectChildCommand { SwapParticipants: false } child) return false;
            foreach (var id in child.ChildIds)
                if (services.Effects.Programs.Get(id).Program is not { } nested
                    || !IsOwnerSelfModifierGraph(services, nested, path)) return false;
        }
        foreach (var hit in program.SpellHits)
            if (services.Effects.Programs.Get(hit.EffectId).Program is not { Gaps.Count: 0 }) return false;
        path.Remove(program.Definition.EffectId);
        return true;
    }

    // Current original66..68 recipient/stage is not proven for the whole column.
    // A complete program containing only shared basic or typed elemental
    // attribute slots is an owner-self modifier: one caster->caster root.
    // Child/area/displacement/periodic/control/condition/summon/event programs
    // retain their separate graph qualification. This is a resource-category
    // rule, not a skill or effect whitelist.
    private static bool IsSelfAttributeOnlyProgram(CandidateCombatEffectProgram program)
        => CandidateEffectAttributeCapabilities.IsPureSelfModifier(program);

    // Star release selectors 35/36 (C_Spell original32) carry the shared
    // conditional rider effect 11133 on every base/advanced variant. It is an
    // attribute/condition self program, so the strict single-attribute shape
    // cannot cover the release family. This is a profession-selector category
    // rule, never a skill/effect whitelist; the rider stays caster->caster and a
    // condition that does not hold is a no-op, not a refusal of the main root.
    private static bool IsStarRelease(CurrentTargetedSkillDefinition definition)
        => definition.Kind == 2 && definition.RawFields.Count == 87
            && int.TryParse(definition.RawFields[31], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var selector) && selector is 35 or 36;

    private static bool IsLanceRelease(CurrentTargetedSkillDefinition definition)
        => definition.Kind == 2 && definition.WeaponMask == 16384 && definition.RawFields.Count == 87
            && definition.RawFields[31] == "27";

    // Current lance release relic riders form a conditional owner-self graph:
    // attributes -> conditional children -> marker-only selector10 triggers.
    // Validate every descendant and reject any scene target, damage, movement
    // or lifecycle command. A missing relic condition is a legitimate no-op.
    private static bool IsLanceReleaseSelfProgram(PlayerTargetSkillServices services,
        CandidateCombatEffectProgram program, HashSet<uint> path)
    {
        if (path.Count > 32 || !path.Add(program.Definition.EffectId) || program.Gaps.Count != 0
            || program.EventProgram is not null || program.Definition.PeriodTenths != 0
            || program.Start.Count != 0 || program.End.Count != 0 || program.PeriodicCommands.Count != 0
            || program.PeriodicHealth.Count != 0 || program.Movement.Count != 0 || program.Controls.Count != 0
            || program.AttributeOverrides.Count != 0 || program.SpellGroups.Count != 0 || program.Forms.Count != 0
            || program.Rides.Count != 0 || program.Shields.Count != 0 || program.DeathProtections.Count != 0
            || program.HealthFloors.Count != 0 || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0 || program.ActorConditions.Count != 0 || program.PetModifiers.Count != 0
            || program.SpellHits.Count != 0 || program.GeneratedStart.Count != 0) return false;
        foreach (var command in program.Once)
        {
            IEnumerable<uint> children;
            switch (command)
            {
                case CandidateEffectChildCommand child: children = child.ChildIds; break;
                case CandidateEffectConditionalChildrenCommand child: children = child.ChildIds; break;
                case CandidateEffectTriggeredSpellCommand trigger:
                    var spell = trigger.Resolve(1);
                    if (spell.PairedChargeEffects is null || spell.TargetMode != 1 || spell.EffectIds.Count != 0
                        || spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0) return false;
                    continue;
                default: return false;
            }
            foreach (var id in children)
                if (services.Effects.Programs.Get(id).Program is not { } childProgram
                    || !IsLanceReleaseSelfProgram(services, childProgram, path)) return false;
        }
        path.Remove(program.Definition.EffectId);
        return true;
    }

    private static bool IsReleaseConditionalSelfProgram(CandidateCombatEffectProgram program)
        => program.BasicAttributes.Count >= 1
            && program.AttributeDamageRateLimit is null
            && program.AttributeAgainstTargetRateLimit is null
            && program.EventProgram is null
            && program.Start.Count == 0
            && program.Once.Count == 0
            && program.End.Count == 0
            && program.PeriodicCommands.Count == 0
            && program.PeriodicHealth.Count == 0
            && program.Movement.Count == 0
            && program.Controls.Count == 0
            && program.AttributeOverrides.Count == 0
            && program.SpellGroups.Count == 0
            && program.Forms.Count == 0
            && program.Rides.Count == 0
            && program.Shields.Count == 0
            && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.ActorConditions.Count == 0
            && program.PetModifiers.Count == 0
            && program.SpellHits.Count == 0
            && program.GeneratedStart.Count == 0;

    private static bool TryCreateMovementSource(PlayerTargetSkillServices services,
        CandidateCombatEffectRuntime runtime, IEnumerable<uint> effectIds, CurrentTargetedSkillDefinition definition,
        bool instant, out ScenePlayerSkillMovementSource? result, out string? reason)
    {
        result = null; reason = null;
        var moving = effectIds.Where(id => services.Effects.Programs.Get(id).Program?.Movement.Count > 0).Distinct().ToArray();
        if (moving.Length == 0) return true;
        var commands = moving.SelectMany(id => services.Effects.Programs.Get(id).Program!.Movement).ToArray();
        var during = commands.All(m => m.MoveCaster && m.Distance != 0 && m.Action == 102);
        uint? visual = null;
        // A single instant forward dash without a projectile can own the whole
        // native action. Projectile/chain/leap families retain their transport.
        if (instant && during && commands.Length == 1 && definition.AreaShapeMode == 1
            && definition.RawFields.Count == 87 && definition.RawFields[ClientSpellFieldEvidence.ExecutionProjectileVisualIndex].Length == 0)
        {
            if (!ClientPlayerSkillMovementPresentationCatalog.TryGetSingleActionVisual(definition, out var resource, out reason))
                return false;
            visual = resource;
        }
        result = new(runtime, Array.AsReadOnly(moving), Provenance)
        { RunsDuringSkillAction = during, ConcurrentActionVisual = visual };
        return true;
    }
}
