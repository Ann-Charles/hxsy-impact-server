namespace Impact.Server.Domain;

// Additional spell roots retain a separate local caster policy. A finite,
// self-only marker lifecycle is distinct from a pure attribute rider: its
// conditions and End children must execute, rather than being projected away.
public static class CandidateTriggeredSelfRootCapabilities
{
    internal static bool HasMarkerOnlyDefinition(CurrentCombatEffectDefinition definition)
        => definition is { Kind: 1, PeriodTenths: 0, IsEventProjection: false }
            && definition.EventMacroSlots.Count == 0
            && definition.Macros.All(macro => macro.Kind is 3101 or 3102 or 3103 or 3104 or 3105 or 3107 or 3109
                or 7002 or 7020);

    public static bool IsFiniteSelfMarkerGraph(CandidateCombatEffectProgram root,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
    {
        var path = new HashSet<uint>();
        var nodes = 0;
        return Visit(root, 0);

        bool Visit(CandidateCombatEffectProgram program, int depth)
        {
            if (depth >= 12 || ++nodes > 128 || !path.Add(program.Definition.EffectId)) return false;
            try
            {
                if (!HasMarkerOnlyDefinition(program.Definition) || program.Gaps.Count != 0
                    || program.Definition.SourceSha256 != root.Definition.SourceSha256
                    || !EmptyOtherPayload(program)) return false;
                var once = program.Once.OfType<CandidateEffectConditionalChildrenCommand>().ToArray();
                var end = program.End.OfType<CandidateEffectTargetChildCommand>().ToArray();
                if (once.Length != program.Once.Count || end.Length != program.End.Count
                    || once.Any(command => command.DurationTenths <= 0 || command.ChildIds.Count == 0)
                    || end.Any(command => command.TargetMode is not (1 or 6 or 13) || command.Radius != 0 || command.TargetAnchor is not null
                        || command.InclusiveProbability != 100 || command.DurationTenths <= 0
                        || command.InheritFiniteParentLifetime)
                    || program.Conditions.Count + once.Length + end.Length != program.Definition.Macros.Count
                    || program.Definition.Macros.Where(macro => macro.Kind == 7020)
                        .Select(macro => macro.SourceSlot).Order().SequenceEqual(once.Select(command => command.SourceSlot).Order()) == false
                    || program.Definition.Macros.Where(macro => macro.Kind == 7002)
                        .Select(macro => macro.SourceSlot).Order().SequenceEqual(end.Select(command => command.SourceSlot).Order()) == false)
                    return false;
                // Repeated child IDs are meaningful stack applications. Do not
                // collapse them into one execution; this only qualifies edges.
                foreach (var id in once.SelectMany(command => command.ChildIds).Concat(end.Select(command => command.ChildId)))
                    if (resolve(id).Program is not { } child || !Visit(child, depth + 1)) return false;
                return true;
            }
            finally { path.Remove(program.Definition.EffectId); }
        }
    }

    private static bool EmptyOtherPayload(CandidateCombatEffectProgram program)
        => program.Start.Count == 0 && program.BasicAttributes.Count == 0 && program.ActorConditions.Count == 0
            && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            // A separate passive-source projection is not executed when this
            // same current definition is installed as a finite ordinary root.
            && program.EventProgram is null && program.OwnedSummonControlPhases is null
            && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0 && program.Forms.Count == 0
            && program.Rides.Count == 0 && program.Shields.Count == 0 && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0
            && program.SkillBlocks.Count == 0 && program.PetModifiers.Count == 0 && program.SpellHits.Count == 0
            && program.GeneratedStart.Count == 0 && !program.PreventRepeat && program.Movement.Count == 0
            && program.SpellGroups.Count == 0 && program.GrantedSkills.Count == 0 && program.SwappedSkills.Count == 0
            && program.LimitedSkillGrants.Count == 0 && program.AttributeDamageRateLimit is null
            && program.AttributeAgainstTargetRateLimit is null && program.LevelAttributeBasis is null
            && program.PeriodicHealthBasis is null;
}
