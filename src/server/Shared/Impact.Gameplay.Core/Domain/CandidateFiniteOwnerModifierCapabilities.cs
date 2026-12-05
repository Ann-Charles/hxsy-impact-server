namespace Impact.Server.Domain;

// Current empty-kind rows can still own a finite spell-hit modifier and its
// explicit self-cleanup event. This is a bounded local lifecycle capability,
// not a general permission for Kind0 effects or unknown event flag bits.
public static class CandidateFiniteOwnerModifierCapabilities
{
    internal static bool IsCleanupEvent(CandidateCombatEffectProgram program,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
        => program.Definition is { Kind: 0, IsEventProjection: true, PeriodTenths: 0, EventKind: 0 }
            && program.Definition.EventMacroSlots.Count == 0 && program.Gaps.Count == 0
            && EmptyPayload(program) && program.SpellHits.Count == 0 && program.EventProgram is null
            && program.Once.Count == 0 && program.End.Count > 0
            && program.End.All(command => command is CandidateEffectTargetChildCommand
                { TargetMode: 1 or 6, InclusiveProbability: 100, DurationTenths: > 0,
                    InheritFiniteParentLifetime: false } child
                && IsRemovalTerminal(resolve(child.ChildId).Program, program.Definition.EffectId));

    private static bool IsRemovalTerminal(CandidateCombatEffectProgram? program, uint source)
        => program is { Gaps.Count: 0, Definition.Kind: 1, Definition.IsEventProjection: false,
                Definition.PeriodTenths: 0, EventProgram: null }
            && EmptyPayload(program) && program.SpellHits.Count == 0 && program.End.Count == 0
            && program.Once.Count > 0 && program.Once.All(command => command is CandidateEffectRemoveCommand
                { AtCaster: false, EffectIds.Count: > 0 })
            && program.Once.OfType<CandidateEffectRemoveCommand>().Any(command => command.EffectIds.Contains(source));

    private static bool EmptyPayload(CandidateCombatEffectProgram program)
        => program.Conditions.Count == 0 && program.ActorConditions.Count == 0 && program.Start.Count == 0
            && program.BasicAttributes.Count == 0 && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0 && program.Forms.Count == 0
            && program.Rides.Count == 0 && program.Shields.Count == 0 && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0
            && program.SkillBlocks.Count == 0 && program.PetModifiers.Count == 0 && program.GeneratedStart.Count == 0
            && program.Movement.Count == 0 && program.SpellGroups.Count == 0 && program.GrantedSkills.Count == 0
            && program.SwappedSkills.Count == 0 && program.LimitedSkillGrants.Count == 0;

    internal static bool IsModifierSource(CandidateCombatEffectProgram program,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
    {
        if (program.Definition is not { Kind: 0, IsEventProjection: false, PeriodTenths: 0 }
            || program.Gaps.Count != 0 || !EmptyPayload(program) || program.Once.Count != 0 || program.End.Count != 0
            || program.PassiveSourceLifecycle is not null || program.SpellHits.Count == 0
            || program.EventProgram is not { Trigger: 10, DurationTenths: > 0 } cleanup
            || !IsCleanupEvent(cleanup.Program, resolve)) return false;
        var path = new HashSet<uint> { program.Definition.EffectId };
        return program.SpellHits.All(hit => hit.DurationTenths > 0
            && CompleteGraph(hit.EffectId, resolve, path, 0));
    }

    // Future hit payloads retain their complete typed graph; no child or source
    // slot is discarded to qualify the carrier. Removal references are not
    // execution edges and may intentionally point back to this source.
    private static bool CompleteGraph(uint id, Func<uint, CandidateCombatEffectProgramLookup> resolve,
        HashSet<uint> path, int depth)
    {
        if (depth >= 32 || !path.Add(id)) return false;
        try
        {
            return resolve(id).Program is { Gaps.Count: 0 } program && CompleteChildren(program, resolve, path, depth);
        }
        finally { path.Remove(id); }
    }

    private static bool CompleteChildren(CandidateCombatEffectProgram program,
        Func<uint, CandidateCombatEffectProgramLookup> resolve, HashSet<uint> path, int depth)
    {
        if (depth >= 32 || program.Gaps.Count != 0) return false;
        var phases = program.Once.Concat(program.End).Concat(program.PeriodicCommands).ToArray();
        // A lazily resolved spell graph needs its separate spell admission;
        // it is not qualified by this finite modifier capability.
        if (phases.Any(command => command is CandidateEffectTriggeredSpellCommand
            or CandidateEffectGeneratedBiologySpellCommand)) return false;
        return phases.OfType<CandidateEffectChildCommand>().SelectMany(command => command.ChildIds)
            .Concat(phases.OfType<CandidateEffectConditionalChildrenCommand>().SelectMany(command => command.ChildIds))
            .Concat(phases.OfType<CandidateEffectActivityChildCommand>().Select(command => command.ChildId))
            .Concat(phases.OfType<CandidateEffectTargetChildCommand>().Select(command => command.ChildId))
            .Concat(phases.OfType<CandidateEffectChildByTypeCommand>().Select(command => command.ChildId))
            .Concat(program.SpellHits.Select(command => command.EffectId))
            .Concat(program.BasicAttributes.Where(macro => macro.Kind is 2144 or 2148)
                .Select(macro => checked((uint)macro.Command!.Parameters[1])))
            .Concat(program.BasicAttributes.Where(macro => macro.Kind == 2149)
                .Select(macro => checked((uint)macro.Command!.Parameters[2]))).Distinct()
            .All(id => CompleteGraph(id, resolve, path, depth + 1))
            && (program.EventProgram is null || CompleteChildren(program.EventProgram.Program, resolve, path, depth + 1));
    }

    internal static bool IsQualified(CurrentCombatEffectDefinition definition,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
    {
        var program = definition.RuntimeProgram ?? resolve(definition.EffectId).Program;
        return program is not null && program.Definition.EffectId == definition.EffectId
            && program.Definition.IsEventProjection == definition.IsEventProjection
            && program.Definition.SourceSha256 == definition.SourceSha256
            && program.Definition.Macros.SequenceEqual(definition.Macros)
            && program.Definition.RawFields.SequenceEqual(definition.RawFields)
            && (definition.IsEventProjection ? program.FiniteOwnerCleanupEvent && IsCleanupEvent(program, resolve)
                : IsModifierSource(program, resolve));
    }
}
