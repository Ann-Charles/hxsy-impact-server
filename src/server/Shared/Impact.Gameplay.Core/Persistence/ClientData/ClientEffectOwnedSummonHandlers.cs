using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeOwnedSummon(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        var positioned = macro.Kind == 1080;
        if (p.Any(v => v != decimal.Truncate(v)) || p[0] is < 0 or > short.MaxValue
            || p[1] is < 1 or > ushort.MaxValue || p[2] != 0
            || positioned && (p[3] is < 1 or > short.MaxValue || p[5] != 0)
            || !positioned && (p[3] is < 0 or > int.MaxValue || p[4] != 0))
            throw new FormatException("owned-summon-level-group-position-or-presentation-controls-unqualified");
        // V15 Init maps the selector to the actual controller type; neither
        // P6(2077) nor P5(1080) is a count, capacity or duration.
        var birthType = (positioned ? p[4] : p[5]) switch
        {
            1 => (ushort)0, 4 => (ushort)11, 5 => (ushort)12, 7 => (ushort)8,
            _ => throw new FormatException("owned-summon-controller-type-unavailable")
        };
        var group = checked((uint)p[1]);
        var presentation = positioned ? 0 : checked((int)p[3]);
        if (presentation != 0 && !definitions.HasActorPresentation(presentation))
            throw new FormatException($"owned-summon-presentation/s{presentation:D5}-unavailable");
        output.Once.Add(new CandidateEffectSummonCommand(macro.SourceSlot,
            definitions.ReadOwnedSummonBiology(group, 1), 1, positioned ? checked((int)p[3] * 10) : 0, !positioned)
        {
            OwnedType = birthType, SourceEffectId = definition.EffectId, TemplateGroup = group,
            LevelOffset = checked((short)p[0]), PresentationEffectId = presentation,
            // Current positioned totems/traps belong to the summoning player
            // and appear at the selected target position. Position selection
            // does not transfer their controller or stat owner to an enemy.
            // The same public command keeps the independent lifetime policy.
            OwnedAtTarget = false, UseCharacterLevel = false, IndependentLifetime = positioned,
            UseTemplateBirthEffects = true,
            RequiredDistinctSelections = birthType == 11
                ? definitions.ReadOwnedSummonSelectionRequirement(definition, group) : 0,
            ResolveOwnedDefinition = (level, replacement) => definitions.ReadOwnedSummonBiology(group, level, replacement)
        });
    }

    private void DecodeTriggeredEffectSpell(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 1 or > ushort.MaxValue || p[0] != decimal.Truncate(p[0])
            || p[1] != 0 || p[2] is not (0 or 1) || p.Skip(3).Any(v => v != 0))
            throw new FormatException("triggered-spell-id-or-flags-unqualified");
        var skill = checked((ushort)p[0]);
        if (definitions.IsGeneratedBiologySpell(skill))
        {
            if (p[2] != 0) throw new FormatException("generated-biology-spell-extra-native-flag-unqualified");
            _ = definitions.ReadGeneratedBiologySpell(skill, 1);
            output.Once.Add(new CandidateEffectGeneratedBiologySpellCommand(macro.SourceSlot, skill,
                (biology, level) => definitions.ReadGeneratedBiologySpellAction(biology, skill, level),
                (state, snapshot) => predicates.TryQualifyUnmodifiedSpellSource(state, out var qualified, out _, snapshot)
                    ? qualified : null)
                { NativeSecondFlag = p[2] == 1, EffectSourceSha256 = definition.SourceSha256 });
            return;
        }
        if (definitions.ReadTriggeredResonanceSequence(skill) is { } sequence)
        {
            output.Once.Add(new CandidateEffectResonanceSequenceCommand(macro.SourceSlot, sequence,
                (state, snapshot) => predicates.TryQualifyUnmodifiedSpellSource(state, out var qualified, out _, snapshot)
                    ? qualified : null) { NativeSecondFlag = p[2] == 1 });
            return;
        }
        // Self summons and target-only effect casts share the public roots.
        // Nonzero coefficients now emit the existing public DamageOnce action.
        // Area casts still require their separately mapped scene owner.
        output.Once.Add(BuildTriggeredEffectSpell(skill, macro.SourceSlot, p[2] == 1, []));
    }

    private CandidateEffectTriggeredSpellCommand BuildTriggeredEffectSpell(ushort skill, int slot,
        bool nativeSecondFlag, HashSet<ushort> path)
    {
        if (path.Count >= 8 || !path.Add(skill)) throw new FormatException("triggered-effect-linked-cycle-or-depth-unqualified");
        var definition = definitions.ReadTriggeredEffectOnlySpell(skill, 1);
        if (definition.AdditionalRootEffects is { } additional)
        {
            var self = definitions.Get(additional.EffectId).Definition;
            var selfProgram = self is null ? null : Compile(self);
            // A complete attribute rider or bounded self-marker lifecycle has
            // an explicit local caster owner. Other children, controls, events
            // and unknown macros do not gain targeting from columns66..68.
            bool MarkerGraph(CandidateCombatEffectProgram root) => CandidateTriggeredSelfRootCapabilities.IsFiniteSelfMarkerGraph(root,
                id => definitions.Get(id).Definition is { } child
                    && CandidateTriggeredSelfRootCapabilities.HasMarkerOnlyDefinition(child)
                    ? new(Compile(child), null) : new(null, "additional-self-marker-definition-unqualified"));
            if (additional.ProbabilityPercent != 100 || additional.DurationTenths <= 0
                || selfProgram is null || !(CandidateEffectAttributeCapabilities.IsPureSelfModifier(selfProgram) || MarkerGraph(selfProgram)))
                throw new FormatException("triggered-spell-additional-self-root-capability-unqualified");
        }
        CandidateEffectTriggeredSpellCommand? linked = null;
        var raw = definition.RawFields[52];
        if (raw.Length != 0)
        {
            var parts = raw.Split('$');
            // Reuse the existing original53 single-target effect-only linked
            // policy. This no-hit parent has one application opportunity;
            // richer counters/projectiles need their real timing owner.
            if (parts.Length != 3 || !ushort.TryParse(parts[0], out var child) || child == 0
                || parts[1] != "1" || parts[2] != "0" || !IsEffectOnlyTarget(definition))
                throw new FormatException("triggered-effect-linked-current-shape-unqualified");
            var childDefinition = definitions.ReadTriggeredEffectOnlySpell(child, 1);
            if (!IsEffectOnlyTarget(childDefinition)) throw new FormatException("triggered-effect-linked-child-shape-unqualified");
            linked = BuildTriggeredEffectSpell(child, slot, false, path);
        }
        path.Remove(skill);
        return new CandidateEffectTriggeredSpellCommand(slot, skill,
            level => definitions.ReadTriggeredEffectOnlySpell(skill, level),
            (state, snapshot) => predicates.TryQualifyUnmodifiedSpellSource(state, out var qualified, out _, snapshot)
                ? qualified : null)
        {
            NativeSecondFlag = nativeSecondFlag, LinkedEffectSpell = linked, AdditionalSelfRoot = definition.AdditionalRootEffects,
            SourceQualificationDiagnostic = (state, snapshot) => predicates.TryQualifyUnmodifiedSpellSource(state, out _, out var reason, snapshot)
                ? null : reason
        };

        static bool IsEffectOnlyTarget(CurrentTargetedSkillDefinition spell) => spell.TargetMode == 4
            && spell.AreaShapeMode == 0 && spell.EffectIds.Count != 0 && spell.AdditionalRootEffects is null
            && spell.Damage.AttackOffset == 0 && spell.Damage.Damage == 0 && spell.Damage.AttrPlusRate == 0;
    }
}
