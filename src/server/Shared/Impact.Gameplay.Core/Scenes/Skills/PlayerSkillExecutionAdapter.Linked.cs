using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // Shared read-only shape proof for admission and source audit. Recognizing
    // a shape grants no runtime owner, source frame or execution timing.
    public static bool TryClassifyLinkedGenerator(CurrentTargetedSkillDefinition child,
        out bool effectOnlyTarget, out bool directionalAttack, out bool impactBurst)
    {
        effectOnlyTarget = child.TargetMode == 4 && child.AreaShapeMode == 0
            && child.Damage.AttackOffset == 0 && child.Damage.Damage == 0
            && child.Damage.AttrPlus == 0 && child.Damage.AttrPlusRate == 0 && child.EffectIds.Count > 0;
        directionalAttack = child.TargetMode == 4 && child.AreaShapeMode == 1 && child.Damage.Attribute is >= 0 and <= 6;
        impactBurst = child.TargetMode == 4 && child.AreaShapeMode == 9 && child.AnimationSelector == 0
            && child.AreaShapeExtent > 0 && child.Damage.Attribute is >= 0 and <= 6;
        return child.AreaShapeMode == 14 || child.TargetMode <= 3 && child.Damage.Attribute == 7
            || IsEffectOnlyLinkedSelf(child) || effectOnlyTarget || directionalAttack || impactBurst
            || child is { Kind: 2 or 18, TargetMode: 4, AreaShapeMode: 13, AnimationSelector: 0 }
            || child is { TargetMode: 4, AreaShapeMode: 11, AnimationSelector: 0 } && child.Damage.Attribute is >= 0 and <= 6;
    }

    // Current linked self carriers can have an empty element column rather
    // than recovery element7. They execute a real caster->caster root graph,
    // not an area attack with an invented damage/element fallback.
    private static bool IsEffectOnlyLinkedSelf(CurrentTargetedSkillDefinition child)
        => child.Kind is 2 or 18 && child.TargetMode == 1 && child.AreaShapeMode == 0
            && child.RawFields.Count == 87 && child.RawFields[31] is "" or "0"
            && child.RawFields[52].Length == 0 && child.AdditionalRootEffects is null
            && child.Damage.Attribute is >= 0 and <= 6
            && child.Damage.AttackOffset == 0 && child.Damage.Damage == 0
            && child.Damage.AttrPlus == 0 && child.Damage.AttrPlusRate == 0 && child.EffectIds.Count > 0;

    public static bool TryAttachLinked(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile? result, out string? reason,
        Func<IReadOnlySet<CombatEffectEntity>>? publishedActors = null)
    {
        result = profile; reason = null;
        var raw = profile.Definition.RawFields[52];
        if (raw.Length == 0) return true;
        var tokens = raw.Split('$');
        if (tokens.Length != 3 || !ushort.TryParse(tokens[0], out var id) || id == profile.Definition.SkillId
            || !ushort.TryParse(tokens[1], out var maximum) || maximum == 0 || tokens[2] is not ("0" or "1")
            || profile.Definition.RegisteredFormulaSelection is not { } selection)
        { reason = "linked-skill-compound-controls-unavailable"; return false; }
        var child = services.Definitions.GetTriggered(id, profile.Definition.FormulaKey, out reason);
        if (child is null) return false;
        // Current layout/IDs are verified. Trigger limit and inherited rank are
        // V15 candidates; stationary lifetime/tick are an explicit local policy.
        // Current shape9 children are impact-centered bursts. Each qualified
        // parent hit contributes a center; MaximumTriggers bounds the centers.
        var recognizedGenerator = TryClassifyLinkedGenerator(child, out var effectOnlyTarget, out var directionalAttack, out _);
        var effectOnlySelf = IsEffectOnlyLinkedSelf(child);
        CandidateLinkedTargetAnchor? targetAnchor = null;
        if (tokens[2] == "1")
        {
            try
            {
                if (publishedActors is null || maximum != 1 || !effectOnlyTarget)
                    throw new InvalidDataException("linked-target-anchor-published-recipients-or-shape-unavailable");
                targetAnchor = CandidateLinkedTargetAnchor.Read(profile.Definition, child, services.Effects.Programs.Get);
                foreach (var root in profile.Definition.EffectIds)
                    services.Effects.Programs.CommandFactory.QualifyAttackTriggerGraph(
                        services.Effects.Programs.GetDefinition(root).Definition
                            ?? throw new InvalidDataException("linked-target-anchor-parent-root-source-unavailable"));
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { reason = error.Message; return false; }
        }
        CandidateOrbitSkillPattern? orbit = null;
        if (child.AreaShapeMode == 11 && !TryReadOrbitSkillPattern(profile.Definition, child, services.Effects.Programs.Get, out orbit, out reason)) return false;
        CandidateLinkedRadialSpellPattern? radial = null;
        if (child.AreaShapeMode == 13)
        {
            try { radial = CandidateLinkedRadialSpell.Read(profile.Definition, child, ClientSpellFieldEvidence.ExecutionProjectileVisualIndex); }
            catch (InvalidDataException error) { reason = error.Message; return false; }
            if ((long)maximum * radial.RayCount > 64)
            { reason = "linked-radial-complete-field-budget-exceeded"; return false; }
        }
        float projectileSpeed = 0;
        CandidateLinkedImpactProjectile? impactProjectile = null;
        if (directionalAttack && profile.Definition.Kind != 18)
        {
            try { impactProjectile = CandidateLinkedImpactProjectile.Read(profile, child, ClientSpellFieldEvidence.ExecutionProjectileVisualIndex); }
            catch (InvalidDataException error) { reason = error.Message; return false; }
            projectileSpeed = impactProjectile.Speed;
        }
        var earlyDirectional = directionalAttack && impactProjectile is null;
        // GetTriggered represents an absent native actor action as zero.
        if (earlyDirectional && (profile.Definition.Kind != 18 || child.AnimationSelector != 0
            || child.RawFields[ClientSpellFieldEvidence.ExecutionProjectileVisualIndex].Length == 0
            || !float.TryParse(child.RawFields[16], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out projectileSpeed)
            || !float.IsFinite(projectileSpeed) || projectileSpeed <= 0
            || profile.EffectKeys?.Count != profile.HitOffsets.Count || !profile.EffectKeys.Any(key => key)))
        { reason = "linked-directional-projectile-generator-unqualified"; return false; }
        if (directionalAttack && (!float.IsFinite(child.MaximumRange) || child.MaximumRange <= 0
            || !float.IsFinite(child.AreaShapeExtent) || child.AreaShapeExtent <= 0))
        { reason = "linked-directional-range-or-width-unqualified"; return false; }
        if (!recognizedGenerator)
        { reason = $"linked-skill-generator-not-implemented/skill{child.SkillId}/target{child.TargetMode}/shape{child.AreaShapeMode}"; return false; }
        foreach (var effect in child.EffectIds)
        {
            if (services.Effects.Programs.Get(effect).Program is not { Gaps.Count: 0 })
            { reason = $"linked-skill{child.SkillId}-effect{effect}-program-unavailable"; return false; }
            if (!effectOnlySelf && radial is null && impactProjectile is null) continue;
            // Reuse complete current Once/End/periodic/event descendant
            // qualification. A lazy child failure cannot be deferred until
            // after the parent has already committed damage/resources.
            try
            {
                var definition = services.Effects.Programs.GetDefinition(effect).Definition
                    ?? throw new InvalidDataException("linked-root-source-unavailable");
                services.Effects.Programs.CommandFactory.QualifyAttackTriggerGraph(definition);
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { reason = $"linked-skill{child.SkillId}-effect{effect}-graph-unqualified: {error.Message}"; return false; }
        }
        if (!TryPrepareRuntime(scene, source, services, out var runtime, out _,
            selfRoots: effectOnlySelf ? child.EffectIds : null))
        { reason = "linked-skill-runtime-owner-unavailable"; return false; }
        CandidateBloodEnergySpell? bloodSpell = null;
        if (services.Variables.GetForDefinition(child) is { DefinitionSelectorRaw: 29 } variables)
        {
            try { bloodSpell = PlayerSkillWhipHook.Read(variables); }
            catch (InvalidDataException error) { reason = error.Message; return false; }
            if (bloodSpell.HitEffects.Any(hit => services.Effects.Programs.Get(hit.EffectId).Program is not { Gaps.Count: 0 }))
            { reason = "linked-blood-energy-hit-effect-unavailable"; return false; }
        }
        child = child with { RegisteredFormulaSelection = selection with { SkillId = child.SkillId, SkillKind = child.Kind } };
        TimeSpan lifetime = TimeSpan.Zero, period = TimeSpan.Zero;
        if (orbit is not null) lifetime = orbit.Lifetime;
        if (targetAnchor is not null) lifetime = TimeSpan.FromMilliseconds(targetAnchor.LifetimeTenths * 100L);
        string? groundEffect = null;
        if (child.AreaShapeMode == 14)
        {
            var field = services.Definitions.ResolveGroundField(child, out reason);
            if (field is null) return false;
            groundEffect = field.Effect; period = field.Period; lifetime = field.Lifetime;
        }
        // Directional children own the early auxiliary action cuts. Retain
        // the parent's complete damage budget on its actual effect-hit keys,
        // rather than dropping the parent or spreading its damage over launch.
        var bodyKeys = earlyDirectional ? Enumerable.Range(0, profile.HitOffsets.Count)
            .Where(index => profile.EffectKeys![index]).ToArray() : [];
        result = profile with {
            HitOffsets = earlyDirectional ? Array.AsReadOnly(bodyKeys.Select(index => profile.HitOffsets[index]).ToArray()) : profile.HitOffsets,
            EffectKeys = earlyDirectional ? Array.AsReadOnly(bodyKeys.Select(_ => true).ToArray()) : profile.EffectKeys,
            CutPresentations = earlyDirectional && profile.CutPresentations is { } presentations
                ? Array.AsReadOnly(bodyKeys.Select(index => presentations[index]).ToArray()) : profile.CutPresentations,
            LinkedSkill = new(child, maximum, runtime!, (state, snapshot) =>
            services.Effects.TryQualifyUnmodifiedSpellSource(state, out var qualified, out _, snapshot) ? qualified : null)
            { FieldLifetime = lifetime, FieldPeriod = period, GroundEffect = groundEffect, BloodEnergySpell = bloodSpell,
                EffectOnlyTarget = effectOnlyTarget, EffectOnlySelf = effectOnlySelf,
                DirectionalAttack = earlyDirectional, ImpactProjectile = impactProjectile,
                ProjectileSpeed = radial?.ProjectileSpeed ?? projectileSpeed,
                Orbit = orbit, Radial = radial, TargetAnchor = targetAnchor, PublishedActors = publishedActors,
                LaunchOffset = earlyDirectional ? profile.HitOffsets[0] : TimeSpan.Zero } };
        return true;
    }
}
