using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

// Current selector0/bit34 stores ordered effect vectors at all four keys.
// Keys0/1 belong to release; keys2/3 are cumulative temporary self stages.
// This is an explicit local business mapping, not a server-table assertion.
public static class PlayerSkillChargeVariables
{
    public static bool IsComplete(ClientSpellVariableData variables)
        => variables.DefinitionSelectorRaw == 0 && (variables.DefinitionFlagsRaw & (1UL << 34)) != 0
            && variables.Variables.Keys.All(key => key <= 3)
            && variables.Variables.Values.All(values => values.Count > 0 && values.All(value => value > 0));
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAttachCharge(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        CurrentUnmodifiedSpellSourceQualification qualification, ScenePlayerSkillPreparation? preparation,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = "held-skill-variable-shape-unqualified";
        var definition = profile.Definition;
        var variables = services.Variables.GetForDefinition(definition);
        if (variables is null || !PlayerSkillChargeVariables.IsComplete(variables)
            || definition.Kind is not (2 or 18) || profile.Preparation is not null
            || profile.KeepingInterval is not null) return false;
        uint[] Read(ushort key) => variables.Variables.GetValueOrDefault(key)?.Select(value => checked((uint)value)).ToArray() ?? [];
        var ordinary = Read(0); var fullRelease = Read(1); var half = Read(2); var full = Read(3);
        var selfRelease = definition.IsSelfEffectCast && definition.TargetMode == 1 && definition.AreaShapeMode == 0;
        if (!selfRelease && definition.TargetMode is not (0 or 4))
        { reason = "held-skill-release-recipient-unqualified"; return false; }
        foreach (var id in half.Concat(full))
        {
            var lookup = services.Effects.Programs.Get(id);
            if (lookup.Program is not { Gaps.Count: 0, Definition.Kind: 1 })
            { reason = $"held-skill-self-stage-root-unqualified/{id}: "
                    + (lookup.Reason ?? $"kind={lookup.Program?.Definition.Kind}; gaps="
                        + string.Join(';', lookup.Program?.Gaps ?? [])); return false; }
        }
        var selfOrdinary = new List<uint>(); var selfFull = new List<uint>();
        var targetOrdinary = new List<uint>(); var targetFull = new List<uint>();
        void Classify(uint id, CandidateCombatEffectProgram program, List<uint> self, List<uint> target)
        { if (program.Definition.Kind == 1) self.Add(id); else target.Add(id); }
        foreach (var (id, fullStage) in ordinary.Select(id => (id, false)).Concat(fullRelease.Select(id => (id, true))))
        {
            var lookup = services.Effects.Programs.Get(id);
            if (lookup.Program is not { Gaps.Count: 0 } program
                || program.Definition.Kind is not (1 or 2) || selfRelease && program.Definition.Kind != 1)
            { reason = $"held-skill-release-root-unqualified/{id}: "
                    + (lookup.Reason ?? $"kind={lookup.Program?.Definition.Kind}; gaps="
                        + string.Join(';', lookup.Program?.Gaps ?? [])); return false; }
            Classify(id, program, fullStage ? selfFull : selfOrdinary, fullStage ? targetFull : targetOrdinary);
        }
        if (!TryPrepareRuntime(scene, source, services, out var runtime, out _))
        { reason = "held-skill-runtime-unavailable"; return false; }
        var commonPrograms = new Dictionary<uint, CandidateCombatEffectProgram>();
        if (selfRelease && (ordinary.Length != 0 || fullRelease.Length != 0))
            foreach (var id in definition.EffectIds)
            {
                var program = services.Effects.Programs.Get(id).Program!;
                if (!program.Once.OfType<CandidateEffectTriggeredSpellCommand>().Any()) continue;
                var common = program with { Once = Array.AsReadOnly(program.Once
                    .Where(command => command is not CandidateEffectTriggeredSpellCommand).ToArray()) };
                if (common.Once.Count == 0) continue;
                common = common with { Definition = common.Definition with { RuntimeProgram = common } };
                commonPrograms.Add(id, common);
            }
        var charge = new ScenePlayerSkillChargeSource(runtime!, half, full, definition.FormulaKey)
        {
            OrdinaryReleaseEffects = selfRelease ? ordinary : targetOrdinary.ToArray(),
            FullTargetEffects = selfRelease ? fullRelease : targetFull.ToArray(),
            OrdinarySelfReleaseEffects = selfRelease ? [] : selfOrdinary.ToArray(),
            FullSelfReleaseEffects = selfRelease ? [] : selfFull.ToArray(),
            PrepareReleaseSelfEffects = selfRelease ? null : (stage, now) =>
            {
                var roots = stage == 2 ? selfFull : selfOrdinary;
                var self = new CombatEffectEntity(source.ActorId, source.Token);
                var selected = definition with { EffectIds = roots.ToArray() };
                var gates = roots.Distinct().ToDictionary(id => id,
                    _ => new CandidateSpellRootEffectEligibility(true, true, "Current held kind1 release root; exact caster"));
                return runtime!.PrepareBatch(CandidatePlayerSpellEffectRoots.CreateRegistered(selected, self, self,
                    PlayerSkillMacroTiming.Duration(qualification.Duration, definition.SpellGroup,
                        scene.ReadPlayerAttributes(source, advanceActors: false)!), gates), now);
            },
            ReplaceSelfReleaseRoots = selfRelease,
            SelfReleaseCommonPrograms = commonPrograms,
            ScopeId = Guid.NewGuid(),
            UsedPreparation = preparation is not null,
            AreaModifierAtAdmission = scene.ReadPlayerAttributes(source)!.Modifiers.SpellModifier(12, definition.SpellGroup),
            Provenance = "Current Impact selector0/bit34 complete keys0..3; local cumulative half/full self stages, "
                + "ordinary/full release roots; self-control full root replaces base; exact temporary-instance scope"
        };
        result = profile with { Preparation = preparation, Charge = charge,
            HitOffsets = preparation is null ? profile.HitOffsets
                : profile.HitOffsets.Select(time => time + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray() };
        reason = null; return true;
    }
}
