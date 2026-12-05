using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // A self spell has no damaging hit to reach the ordinary ordered-hit hook.
    // Its exact group may own a qualified attribute or event-source rider.
    // Installing an event source does not execute its later attack recipients.
    private static bool TryResolveSelfSpellHitApplications(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, CandidateCombatEffectRuntime runtime, CurrentTargetedSkillDefinition definition,
        out CandidateCombatEffectApplication[] applications, out string? reason)
    {
        applications = []; reason = null;
        if (definition.TargetMode != 1) return true;
        var owner = new CombatEffectEntity(source.ActorId, source.Token);
        var frame = scene.ReadPlayerAttributes(source, advanceActors: false);
        var active = runtime.Snapshot(owner).SelectMany(instance =>
            (instance.Definition.RuntimeProgram ?? services.Effects.Programs.Get(instance.Definition.EffectId).Program)?.SpellHits ?? []).ToArray();
        if (!TryCreateSelfSpellHitAttributeApplications(definition, owner, frame, active, services.Effects.Programs,
                out var attributes, out reason)
            || !TryCreateSelfSpellHitEventApplications(definition, owner, frame, active, services.Effects.Programs,
                out var events, out reason)) return false;
        var order = active.Concat(frame?.Skills.HitEffects ?? []).Where(hit => hit.SpellGroup == definition.SpellGroup)
            .DistinctBy(hit => (hit.EffectId, hit.DurationTenths)).Select((hit, index) => (hit, index))
            .ToDictionary(pair => (pair.hit.EffectId, pair.hit.DurationTenths), pair => pair.index);
        applications = attributes.Concat(events).OrderBy(application => order[(application.EffectId, application.DurationTenths)]).ToArray();
        return true;
    }

    internal static bool TryCreateSelfSpellHitAttributeApplications(CurrentTargetedSkillDefinition definition, CombatEffectEntity owner,
        PlayerBattleAttributeSnapshot? frame, IEnumerable<CandidateEffectSpellHitCommand> active,
        ClientCombatEffectProgramCatalog programs, out CandidateCombatEffectApplication[] applications, out string? reason)
    {
        applications = []; reason = null;
        if (definition.TargetMode != 1) return true;
        var hits = active.Concat(frame?.Skills.HitEffects ?? []).Where(hit => hit.SpellGroup == definition.SpellGroup).ToArray();
        if (!TrySelectSelfSpellHitAttributeSources(hits, programs.GetDefinition, programs.Get, programs.CommandFactory.Describe,
                out var attributes, out reason)) return false;
        if (attributes.Length == 0) return true;
        if (frame is not { CanCalculateCombat: true })
        { reason = "self-spell-hit-source-frame-unqualified"; return false; }
        var level = definition.RegisteredFormulaSelection?.FormulaKey ?? definition.FormulaKey;
        if (level == 0) { reason = "self-spell-hit-reference-level-unavailable"; return false; }
        applications = attributes.Select(hit => new CandidateCombatEffectApplication(hit.EffectId, owner, owner,
            level, 1, hit.DurationTenths) { SpellSource = definition,
                SkillOrigin = CandidateEffectSkillOrigin.From(definition) }).ToArray();
        return true;
    }

    internal static bool TrySelectSelfSpellHitAttributeSources(IReadOnlyList<CandidateEffectSpellHitCommand> hits,
        Func<uint, CurrentCombatEffectLookup> definitions, Func<uint, CandidateCombatEffectProgramLookup> programs,
        Func<uint, EffectCommandMapping> describe, out CandidateEffectSpellHitCommand[] attributes, out string? reason)
    {
        attributes = []; reason = null;
        var selected = new HashSet<uint>();
        foreach (var id in hits.Select(hit => hit.EffectId).Distinct())
        {
            var source = definitions(id);
            if (source.Definition is not { } definition)
            { reason = $"self-spell-hit-effect{id}: {source.Reason ?? "current-definition-unavailable"}"; return false; }
            // This additive path owns pure attributes only. Known event,
            // clock and executable sources keep their existing owners; their
            // unrelated compile gaps cannot veto the original self cast.
            if (definition.Kind != 1 || definition.EventKind != 0 || definition.EventMacroSlots.Count != 0
                || definition.PeriodTenths != 0 || definition.Macros.Count == 0) continue;
            var mappings = definition.Macros.Select(macro => (Macro: macro, Mapping: describe(macro.Kind))).ToArray();
            if (mappings.Any(item => IsSelfSpellHitExecutableAttribute(item.Macro.Kind)
                || item.Mapping is { Status: EffectCommandMappingStatus.ExistingCandidate, Family: not EffectCommandFamily.Attribute })) continue;
            var unknown = mappings.FirstOrDefault(item => item.Mapping.Status != EffectCommandMappingStatus.ExistingCandidate);
            if (unknown.Macro is not null)
            { reason = $"self-spell-hit-effect{id}: slot{unknown.Macro.SourceSlot}/macro{unknown.Macro.Kind}: attribute-capability-unavailable"; return false; }
            var lookup = programs(id);
            if (lookup.Program is not { Gaps.Count: 0 } program)
            {
                reason = $"self-spell-hit-effect{id}: "
                    + (lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? []));
                return false;
            }
            if (!CandidateEffectAttributeCapabilities.HasCompleteProjectionMetadata(program))
            { reason = $"self-spell-hit-effect{id}: attribute-projection-bound-or-source-unqualified"; return false; }
            if (!IsSelfSpellHitAttributeProgram(program))
            { reason = $"self-spell-hit-effect{id}: attribute-self-recipient-unqualified"; return false; }
            selected.Add(id);
        }
        attributes = hits.Where(hit => selected.Contains(hit.EffectId)).DistinctBy(hit => (hit.EffectId, hit.DurationTenths)).ToArray();
        if (attributes.GroupBy(hit => hit.EffectId).Any(group => group.Count() != 1))
        { attributes = []; reason = "self-spell-hit-source-duration-conflict"; return false; }
        return true;
    }

    private static bool IsSelfSpellHitExecutableAttribute(uint kind)
        => kind is 2031 or 2037 or 2144 or 2149 or 3036 // Attack/buff markers and resource clock.
            or 2164 or 2050 or 2142; // Attribute override and separate element lifecycle owners.

    // The source2215 carries the exact duration, including indefinite -2.
    // Multiple actual attributes are allowed; executable commands, selectors,
    // conditions and clocks retain their original owners and cannot be replayed
    // as a self attribute merely because the initiating spell targets itself.
    internal static bool IsSelfSpellHitAttributeProgram(CandidateCombatEffectProgram program)
        => CandidateEffectAttributeCapabilities.IsPureSelfModifier(program)
            && program.Definition.Kind == 1 && program.BasicAttributes.Count > 0
            && program.BasicAttributes.Where(macro => macro.Kind is 2115 or 2162 or 2163)
                .All(CombatElementBonusTransfers.IsCompleteSpecialAttribute)
            // BasicAttributes also stores attack/buff trigger markers and the
            // profession resource clock. Those are executable capabilities,
            // even when their Once/EventProgram collections are empty.
            && program.BasicAttributes.All(macro => !IsSelfSpellHitExecutableAttribute(macro.Kind))
            && program.Definition.PeriodTenths == 0
            && CandidateEffectAttributeCapabilities.HasCompleteProjectionMetadata(program)
            && program.EventProgram is null && program.Conditions.Count == 0 && program.ActorConditions.Count == 0
            && program.Start.Count == 0 && program.Once.Count == 0 && program.End.Count == 0
            && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            && program.Forms.Count == 0 && program.Rides.Count == 0 && program.Movement.Count == 0
            && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0 && program.SpellGroups.Count == 0
            && program.Shields.Count == 0 && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.PetModifiers.Count == 0 && program.SpellHits.Count == 0 && program.GeneratedStart.Count == 0;
}
