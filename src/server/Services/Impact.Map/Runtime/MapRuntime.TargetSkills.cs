using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed record QualifiedTargetSkill(SceneBiologyCombatTarget? Target,
        SceneBiologyPlayerCombatProfile? TargetProfile, ScenePlayerTargetSkillProfile Profile, int FuryDelta);

    private sealed partial class ActorCombatContext(MapRuntime owner, ActorEntry actor)
    {
        internal async Task HandleTargetedSkillAsync(TargetedSkillRequest request, IGameConnection connection,
            CancellationToken cancellationToken, bool centered = false)
        {
            if (!sharedScene.TryReadPlayerState(sceneLease, out var source, out _) || !source.IsAlive)
            {
                await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
                Log($"targeted skill refused: skill={request.SkillId}, reason=source-dead-or-lease-unavailable");
                return;
            }
            if (sharedScene.ContinuePlayerSkillKeeping(sceneLease, request.SkillId, request.TargetActorId, out var retainsNativeLoop))
            {
                if (!retainsNativeLoop) await connection.SendAsync(SkillCastPackets.InstantStart(request.SkillId), cancellationToken);
                if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
                Log($"skill keeping input retained: skill={request.SkillId}, target=0x{request.TargetActorId:X8}");
                return;
            }
            sharedScene.StopPlayerSkillKeepingForDifferentSkill(sceneLease, request.SkillId, request.TargetActorId);
            if (skillCatalog?.Gathering.Get(request.SkillId) is { } gathering)
            {
                await HandleGatherAsync(request, gathering, connection, cancellationToken); return;
            }
            if (owner.gameplay?.Transport.GetRecallSkill(request.SkillId) is { } recall)
            {
                await owner.HandleRecallSkillAsync(actor, recall, connection, cancellationToken); return;
            }
            var visiblePlayer = !centered && scene is not null
                ? await scene.ReadBusinessVisiblePlayerAsync(request.TargetActorId, cancellationToken) : null;
            var targetVisible = centered || visiblePlayer is not null || scene is not null
                && await scene.IsVisibleAsync(request.TargetActorId, cancellationToken);
            var qualified = QualifyTargetedSkill(request, centered, targetVisible, visiblePlayer, out var reason);
            if (qualified is not null)
            {
                var originalTrace = qualified.Profile.TraceAirSkill;
                (QualifiedTargetSkill? Qualification, string? Diagnostic) Requalify()
                {
                    var fresh = QualifyTargetedSkill(request, centered, targetVisible, visiblePlayer, out var diagnostic, originalTrace);
                    if (fresh is not null && (fresh.Profile.TraceAirSkill is null) != (originalTrace is null))
                        return (null, "active-life-float-trace-source-graph-changed");
                    return (fresh, diagnostic);
                }
                if (await owner.ExecuteQualifiedSkillAsync(actor, qualified, Requalify, request,
                    connection, cancellationToken)) return;
                reason = "map-fixed-skill-admission-rejected";
            }
            await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
            Log($"targeted skill refused: skill={request.SkillId}, target=0x{request.TargetActorId:X8}, field24={request.Field24}, reason={reason}");
        }

        // The initial pass discovers actual participants. The identical whole
        // qualifier runs again inside their real reservation, before any cast,
        // resource acceptance, damage roll or publication. No source-only patch
        // can hide a Fury/formula/attribute change between those stages.
        private QualifiedTargetSkill? QualifyTargetedSkill(TargetedSkillRequest request, bool centered,
            bool targetVisible, ScenePlayerBusinessVisibility? visiblePlayer, out string? reason,
            ScenePlayerTraceSkillSource? originalTrace = null)
        {
            try { return QualifyTargetedSkillCore(request, centered, targetVisible, visiblePlayer, out reason, originalTrace); }
            catch (Exception error) when (error is FormatException or OverflowException)
            {
                reason = "skill-source-numeric-input-invalid";
                Log($"targeted skill definition invalid: skill={request.SkillId}; target=0x{request.TargetActorId:X8}; error={error}");
                return null;
            }
        }

        private QualifiedTargetSkill? QualifyTargetedSkillCore(TargetedSkillRequest request, bool centered,
            bool targetVisible, ScenePlayerBusinessVisibility? visiblePlayer, out string? reason,
            ScenePlayerTraceSkillSource? originalTrace)
        {
            reason = "target-skill-services-unavailable";
            if (!sharedScene.TryReadPlayerState(sceneLease, out var source, out _) || !source.IsAlive)
            { reason = "source-dead-or-lease-unavailable"; return null; }
            if (targetSkills is not null && skillCatalog is not null && mainWeaponCatalog is not null)
            {
                var percent = sharedScene.PlayerFuryAttackPercent(sceneLease);
                var equipment = ReadCombatEquipment(percent);
                var weapon = equipment.Capability;
                // This is the same server registration snapshot sent in S4480,
                // never a client-provided rank or a re-grant during every cast.
                var learning = skillCatalog.AssessLearning(request.SkillId,
                    new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills));
                if (!TryAssessEidolonComboLearning(request.SkillId, ref learning, out var eidolonCombo, out reason)) return null;
                if (!PlayerSkillExecutionAdapter.TryAssessBookVoidLearning(sharedScene, sceneLease, targetSkills,
                    skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                    ref learning, out reason)) return null;
                if (!PlayerSkillExecutionAdapter.TryAssessLanceLearning(sharedScene, sceneLease, targetSkills,
                    skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                    ref learning, out reason)) return null;
                if (!PlayerSkillExecutionAdapter.TryAssessDragonStaffLearning(sharedScene, sceneLease, targetSkills,
                    skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                    ref learning, out reason)) return null;
                if (!PlayerSkillExecutionAdapter.TryAssessResonanceLearning(sharedScene, sceneLease, targetSkills,
                    skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                    ref learning, out reason)) return null;
                if (!PlayerSkillExecutionAdapter.TryAssessDragonPuppetLearning(sharedScene, sceneLease, targetSkills,
                    skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                    ref learning, out reason)) return null;
                var furyDelta = 0;
                var holyBurst = false;
                SceneBiologyCombatTarget? target = null;
                SceneBiologyPlayerCombatProfile? targetProfile = null;
                float targetBodyRadius = 0;
                SceneKnownEnchantState? targetEffects = SceneKnownEnchantState.KnownEmpty;
                var friendlyRequest = PlayerSkillExecutionAdapter.IsFriendlyTargetEffect(learning.Definition);
                CombatEffectEntity friendlyTarget = default;
                if (!learning.MeetsKnownConditions) reason = $"skill-learning-{learning.Status}";
                else if (profile.ClassMask == 4 && !sharedScene.PlayerFuryQualified(sceneLease)) reason = "fury-effect-owner-not-qualified";
                else if (!CombatEquipmentIsCurrent()) reason = "source-equipment-effects-not-qualified";
                else if (!centered && friendlyRequest && ((!targetVisible && request.TargetActorId != sceneLease.ActorId)
                    || !sharedScene.TryGetFriendlySkillTarget(sceneLease, request.TargetActorId, out friendlyTarget)))
                    reason = "target-not-live-visible-friendly-player";
                else if (!centered && friendlyRequest && request.TargetActorId != sceneLease.ActorId
                    && (visiblePlayer is not { } knownPlayer || knownPlayer.Observer != sceneLease || knownPlayer.Target != friendlyTarget))
                    reason = "friendly-player-business-interest-incarnation-unavailable";
                else if (!centered && friendlyRequest && request.TargetActorId != sceneLease.ActorId
                    && !sharedScene.ReadPlayerBusinessInterest(sceneLease, visiblePlayer!.Interest,
                        actor.Scene.Definition.RuntimePolicy).Contains(friendlyTarget))
                    reason = "friendly-player-business-interest-changed";
                else if (!centered && !friendlyRequest && (!targetVisible
                    || !sharedScene.TryGetBiologyCombatTarget(sceneLease, request.TargetActorId, out target)))
                    reason = "target-not-live-visible-biology";
                else if (!centered && !friendlyRequest && !TryGetBiologyProfile(target!.Actor.BiologyId, out targetProfile))
                    reason = "biology-combat-attributes-unavailable";
                else if (!centered && !friendlyRequest && (targetProfile!.BodyRadius is not { } bounds || (targetBodyRadius = bounds) < 0))
                    reason = "biology-combat-body-bounds-unavailable";
                else if (!TryQualifyRegisteredSkillFormulaModifiers(learning.Definition!, out var formulaModifiers, out var formulaSource, out var sourceQualification, out reason)) { }
                else if (targetSkills.Definitions.GetRegistered(request.SkillId, learning, formulaModifiers, out reason) is not { Presentation: not null } definition)
                    reason ??= "skill-result-or-area-consumer-unavailable";
                else if (!PlayerSkillExecutionAdapter.TrySelectDragonPuppetVariant(sharedScene, sceneLease, targetSkills,
                    definition, out definition, out reason)) { }
                else if (!PlayerSkillExecutionAdapter.TrySelectDragonStaffCooldown(targetSkills,
                    definition, out definition, out reason)) { }
                else if (!TryApplyPassiveSkillEffects(definition, out definition, out reason)) { }
                else if (centered != (definition.TargetMode <= 3)) reason = "skill-request-target-mode-mismatch";
                else if (!TrySelectHolySwordVariant(request.SkillId, request.Field24, definition, out definition, out holyBurst, out reason)) { }
                else if (!ClientMainWeaponCatalog.TryComposeSkillSource(equipment, definition, out _, out _))
                    reason ??= "skill-weapon-requirements";
                else if (!centered && !friendlyRequest && (!sharedScene.TryGetBiologyEnchantState(sceneLease, target!, out targetEffects)
                    || !targetSkills.Effects.TryQualifyOrdinarySpellTarget(targetEffects!, out reason,
                        sharedScene.ReadCombatAttributes(new(target!.Actor.ActorId, target.Incarnation)))))
                    reason ??= "target-enchant-state-unavailable";
                else if (!TryQualifySkillResource(targetSkills.Variables.GetForDefinition(definition), definition,
                    out furyDelta, out reason)) { }
                else if (!ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var castGateTenths, out reason)) { }
                else if (targetSkills.Timing.TryCreateQualified(equipment, characterAppearance,
                    definition with { CooldownTenths = PlayerSkillMacroTiming.InitialCooldown(definition.CooldownTenths,
                        definition.SpellGroup, sharedScene.ReadPlayerAttributes(sceneLease)!, definition.DefinitionFlags) },
                    playerCombatRadius, targetBodyRadius,
                    new(sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.RecoveryRateExtra,
                        sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.SpellModifier(10, definition.SpellGroup),
                        castGateTenths,
                        "Qualified normal source: no registered cooldown modifier or group10; current col10 + V15 actor gate")
                    {
                        ProfessionPreparationQualified = definition.RawFields[31] is "8" or "34" || (definition.DefinitionFlags & 0x400000000UL) != 0
                            || definition.HasOrdinaryPreparation,
                        QualifiedFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var requiredForm)
                            && requiredForm != 0 && (sharedScene.ReadPlayerFormFlags(sceneLease) & requiredForm) != 0 ? requiredForm : (ushort)0,
                        QualifiedCastItem = uint.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var requiredItem)
                            && requiredItem != 0 && owner.gameplay!.Items(requiredItem) is not null ? requiredItem : 0,
                        ContinuousPursuitQualified = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program
                            is { Gaps.Count: 0 } root && root.Definition.Macros.Any(m => m.Kind == 1813))
                    },
                    out var skillProfile, out reason))
                {
                    skillProfile = skillProfile with
                    {
                        ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition),
                        FormulaSourceState = formulaSource,
                        EidolonCombo = eidolonCombo,
                        FriendlyTarget = friendlyRequest ? friendlyTarget : null,
                        FriendlyBusinessVisibility = friendlyRequest && friendlyTarget.ActorId != sceneLease.ActorId ? visiblePlayer : null
                    };
                    var professionVariables = targetSkills.Variables.GetForDefinition(definition);
                    if (!PlayerSkillExecutionAdapter.TryAttachBookVoid(sharedScene, sceneLease, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachLance(sharedScene, sceneLease, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachDragonStaff(sharedScene, sceneLease, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachResonance(sharedScene, sceneLease, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachDragonPuppet(sharedScene, sceneLease, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachCasterEffects(sharedScene, sceneLease, profile, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachDualPistol(sharedScene, sceneLease, profile, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachRepeatWindow(profile, targetSkills,
                        skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                    if (professionVariables?.DefinitionSelectorRaw == 9)
                        skillProfile = skillProfile with
                        {
                            ShurikenCost = professionVariables.First(0)!.Value,
                            ShurikenPartnerEffect = checked((uint)professionVariables.First(1)!.Value),
                            ShurikenPartnerDuration = professionVariables.First(2) is > 0 and var duration ? duration : -1,
                            ShurikenPartnerOriginalCaster = professionVariables.First(3) == 1
                        };
                    if ((definition.WeaponMask & 1024) != 0)
                    {
                        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var tachiRuntime, out _))
                        { reason = "tachi-cast-resource-runtime-unavailable"; goto RefusedSkill; }
                        skillProfile = skillProfile with { ProfessionRuntime = tachiRuntime,
                            GrudgeDelta = professionVariables?.DefinitionSelectorRaw == 7 ? professionVariables.First(0)!.Value : 0,
                            RequiresGrudge = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Forms.Any(f => f.Form == 3) == true),
                            // Current Tachi family flags distinguish its burst-only root;
                            // state admission is a local candidate backed by current tooltip.
                            RequiresGrudgeBurst = (definition.DefinitionFlags & 0x10000000000UL) != 0,
                            RequiredFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var formMask) ? formMask : (ushort)0 };
                    }
                    if ((definition.WeaponMask & 131072) != 0)
                    {
                        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var bloodRuntime, out _))
                        { reason = "blood-energy-cast-runtime-unavailable"; goto RefusedSkill; }
                        var bloodSpell = professionVariables?.DefinitionSelectorRaw == 29 ? PlayerSkillWhipHook.Read(professionVariables) : null;
                        if (bloodSpell is not null)
                            foreach (var hit in bloodSpell.HitEffects)
                                if (targetSkills.Effects.Programs.Get(hit.EffectId).Program is not { Gaps.Count: 0 })
                                { reason = $"blood-energy-hit-effect-unavailable/{hit.EffectId}"; goto RefusedSkill; }
                        skillProfile = skillProfile with { ProfessionRuntime = bloodRuntime, BloodEnergySpell = bloodSpell,
                            RequiresBloodEnergy = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Forms.Any(f => f.Form == 8) == true),
                            RequiresBloodSouls = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Once.OfType<CandidateEffectBloodSoulCommand>().Any() == true),
                            RequiredFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var bloodFormMask) ? bloodFormMask : (ushort)0 };
                    }
                    if (professionVariables?.DefinitionSelectorRaw is >= 33 and <= 36)
                    {
                        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var starRuntime, out _)
                            || starRuntime!.ProfessionResource(new(sceneLease.ActorId, sceneLease.Token)) is not { } starResource)
                        { reason = "starball-cast-runtime-unavailable"; goto RefusedSkill; }
                        var selector = professionVariables.DefinitionSelectorRaw;
                        var releasing = selector is 35 or 36;
                        var duration = definition.RootEffects?.CandidateDurationTenths ?? 0;
                        if (releasing && (duration <= 0 || starResource.DestinyPoints == 0))
                        { reason = "starball-release-empty-resource-or-duration"; goto RefusedSkill; }
                        skillProfile = skillProfile with { ProfessionRuntime = starRuntime,
                            StarballCast = new(selector, selector == 33 ? professionVariables.First(0)!.Value : 0,
                                releasing ? starResource.DestinyPoints : 0, duration),
                            CooldownTenths = releasing ? checked(duration * 2) : skillProfile.CooldownTenths };
                        if (selector == 34 && (request.Field24 & CombatRequests.DirectReleaseFlag) == 0)
                        {
                            if (!targetSkills.Timing.TryCreatePreparation(characterAppearance, learning.Definition!, out var preparation, out reason))
                                goto RefusedSkill;
                            skillProfile = skillProfile with { Preparation = preparation,
                                HitOffsets = skillProfile.HitOffsets.Select(t => t + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray() };
                        }
                    }
                    if (holyBurst)
                    {
                        if (!targetSkills.Timing.TryCreatePreparation(characterAppearance, learning.Definition!,
                            out var preparation, out reason)) goto RefusedSkill;
                        skillProfile = skillProfile with
                        {
                            ConsumesHolySword = true, CooldownOwnerSkillId = request.SkillId, Preparation = preparation,
                            EarlyReleaseFallbackQualified = furyDelta == 0
                                && learning.Definition!.Source!.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0"
                                && definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0",
                            HitOffsets = skillProfile.HitOffsets.Select(t => t
                                + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray()
                        };
                    }
                    if (definition.IsSelfEffectCast && (centered || friendlyRequest))
                    {
                        if (!PlayerSkillExecutionAdapter.TryAttachSelf(sharedScene, sceneLease, targetSkills, sourceQualification!,
                            skillProfile, out var executable, out reason, originalTrace,
                            actor.View?.ReadPublishedActorInterest() ?? new HashSet<CombatEffectEntity>())) goto RefusedSkill;
                        skillProfile = executable!;
                    }
                    else
                    {
                        if (weapon is null || !PlayerSkillExecutionAdapter.TryAttach(sharedScene, sceneLease, targetSkills, weapon,
                            sourceQualification!, ReadBiologyProfiles().ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
                            skillProfile, out var executable, out reason))
                        { goto RefusedSkill; }
                        skillProfile = executable!;
                    }
                    if ((definition.DefinitionFlags & 0x400000000UL) != 0)
                    {
                        ScenePlayerSkillPreparation? preparation = null;
                        if ((request.Field24 & CombatRequests.DirectReleaseFlag) == 0
                            && !targetSkills.Timing.TryCreatePreparation(characterAppearance, learning.Definition!, out preparation, out reason))
                            goto RefusedSkill;
                        if (!PlayerSkillExecutionAdapter.TryAttachCharge(sharedScene, sceneLease, targetSkills,
                            skillProfile, sourceQualification!, preparation, out skillProfile, out reason)) goto RefusedSkill;
                    }
                    if (definition.HasOrdinaryPreparation)
                    {
                        if (skillProfile.Preparation is not null)
                        { reason = "ordinary-preparation-conflicts-with-profession-owner"; goto RefusedSkill; }
                        if (!targetSkills.Timing.TryCreatePreparation(characterAppearance, learning.Definition!, out var preparation, out reason))
                            goto RefusedSkill;
                        skillProfile = skillProfile with { Preparation = preparation,
                            HitOffsets = skillProfile.HitOffsets.Select(t => t + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray() };
                    }
                    CurrentPlayerSkillChainPolicy? chainPolicy = null;
                    float areaExtent = definition.AreaShapeExtent;
                    if (definition.AreaShapeMode == 9)
                    {
                        if (!ClientPlayerSkillChainCatalog.TryCreate(skillProfile, out chainPolicy, out reason))
                            goto RefusedSkill;
                        areaExtent = chainPolicy!.Radius;
                    }
                    if (areaExtent > 0)
                        skillProfile = skillProfile with
                        {
                            Area = new ScenePlayerTargetSkillAreaPolicy(definition.AreaShapeMode == 9 ? areaExtent : Math.Max(0, areaExtent
                                + sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.SpellModifier(12, definition.SpellGroup)),
                                ReadBiologyProfiles().ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
                                state => targetSkills.Effects.TryQualifyOrdinarySpellTarget(state, out _),
                                definition.AreaShapeMode == 9
                                    ? chainPolicy!.Provenance
                                    : "Impact .58 original col41 + local centered/circle policy; qualified group12=0")
                            {
                                Center = centered ? source.Position : null,
                                ShapeMode = definition.AreaShapeMode, ForwardRange = definition.MaximumRange,
                                ChainLinks = chainPolicy?.Links ?? 0, ChainSpeed = chainPolicy?.Travel.Speed ?? 0,
                                ChainTravel = chainPolicy?.Travel,
                                TargetAttributesQualified = (state, frame) => targetSkills.Effects.TryQualifyOrdinarySpellTarget(state, out _, frame),
                                TargetAttributesDiagnostic = (state, frame) => targetSkills.Effects.TryQualifyOrdinarySpellTarget(state, out var diagnostic, frame)
                                    ? null : diagnostic
                            }
                        };
                    if (!PlayerSkillExecutionAdapter.TryAttachLinked(sharedScene, sceneLease, targetSkills,
                        skillProfile, out var linkedProfile, out reason,
                        actor.View!.ReadPublishedActorInterest)) goto RefusedSkill;
                    skillProfile = linkedProfile!;
                    var permanent = actor.AssetView.RegisteredSkills ?? actor.Seed.RegisteredSkills;
                    if (permanent.GetValueOrDefault(request.SkillId) == 0
                        && sharedScene.ReadMapTemporarySkills(sceneLease).ContainsKey(request.SkillId))
                    {
                        if (!sharedScene.TryQualifyMapTemporarySkillUse(sceneLease, request.SkillId, out var temporarySource))
                        { reason = "temporary-skill-original-source-unavailable"; goto RefusedSkill; }
                        skillProfile = skillProfile with { LimitedSkillSource = temporarySource };
                    }
                    return new(target, targetProfile, skillProfile, furyDelta);
                }
            }
            RefusedSkill:
            return null;
        }
    }
}
