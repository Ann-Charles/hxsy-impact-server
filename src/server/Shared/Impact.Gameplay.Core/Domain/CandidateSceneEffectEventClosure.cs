namespace Impact.Server.Domain;

// Preparation discovers possible event sources, never executes a child, chooses
// its recipient or bypasses the runtime's exact caster/target/incarnation checks.
public static class CandidateSceneEffectEventClosure
{
    public static IReadOnlyList<CandidateEffectSceneEventCommand> Collect(CandidateCombatEffectProgram root,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
        => Inspect(root, resolve).Events;

    public static CandidateSceneEffectClosure Inspect(CandidateCombatEffectProgram root,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
    {
        var visited = new HashSet<CandidateCombatEffectProgram>(ReferenceEqualityComparer.Instance);
        var resolved = new Dictionary<uint, CandidateCombatEffectProgram> { [root.Definition.EffectId] = root };
        var events = new Dictionary<(uint Map, uint Event), CandidateEffectSceneEventCommand>();
        var budget = 0;
        void Child(uint id, int depth)
        {
            if (id == 0) return;
            if (!resolved.TryGetValue(id, out var program))
            {
                var lookup = resolve(id);
                program = lookup.Program ?? throw new InvalidDataException($"scene-effect-closure: root={root.Definition.EffectId},child={id}: {lookup.Reason ?? "missing program"}");
                if (program.Definition.EffectId != id) throw new InvalidDataException($"scene-effect-closure: child={id}: source identity changed");
                resolved.Add(id, program);
            }
            Visit(program, depth);
        }
        void Visit(CandidateCombatEffectProgram program, int depth)
        {
            if (depth > 64) throw new InvalidDataException($"scene-effect-closure: root={root.Definition.EffectId}: depth budget exceeded");
            if (!visited.Add(program)) return;
            if (visited.Count > 256 || program.Gaps.Count != 0)
                throw new InvalidDataException($"scene-effect-closure: effect={program.Definition.EffectId}: "
                    + (visited.Count > 256 ? "definition budget exceeded" : string.Join(';', program.Gaps)));
            foreach (var command in program.Once.Concat(program.End).Concat(program.PeriodicCommands))
            {
                if (++budget > 4096) throw new InvalidDataException("scene-effect-closure: command budget exceeded");
                switch (command)
                {
                    case CandidateEffectSceneEventCommand scene:
                        if (scene.MapId == 0 || scene.EventId == 0) throw new InvalidDataException("scene-effect-closure: invalid event identity");
                        events.TryAdd((scene.MapId, scene.EventId), scene); break;
                    case CandidateEffectChildCommand children:
                        foreach (var id in children.ChildIds) Child(id, depth + 1); break;
                    case CandidateEffectConditionalChildrenCommand children:
                        foreach (var id in children.ChildIds) Child(id, depth + 1); break;
                    case CandidateEffectTargetChildCommand child: Child(child.ChildId, depth + 1); break;
                    case CandidateEffectChildByTypeCommand child: Child(child.ChildId, depth + 1); break;
                    case CandidateEffectHurtCountCommand child: Child(child.ChildId, depth + 1); break;
                    case CandidateEffectBloodSoulCommand choices:
                        foreach (var choice in choices.Choices) Child(choice.EffectId, depth + 1); break;
                }
            }
            foreach (var floor in program.HealthFloors) Child(floor.ChildId, depth + 1);
            foreach (var protection in program.DeathProtections) Child(protection.ChildId, depth + 1);
            foreach (var shield in program.Shields)
            { Child(shield.BreakEffectId, depth + 1); Child(shield.ExpireEffectId, depth + 1); }
            foreach (var hit in program.SpellHits) Child(hit.EffectId, depth + 1);
            if (program.EventProgram is { } eventProgram) Visit(eventProgram.Program, depth + 1);
        }
        Visit(root, 0);
        return new(visited.OrderBy(value => value.Definition.EffectId).ToArray(),
            events.Values.OrderBy(value => value.MapId).ThenBy(value => value.EventId).ToArray());
    }
}

public sealed record CandidateSceneEffectClosure(IReadOnlyList<CandidateCombatEffectProgram> Programs,
    IReadOnlyList<CandidateEffectSceneEventCommand> Events);
