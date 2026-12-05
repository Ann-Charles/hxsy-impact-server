namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // Registration discovers recipients before a detached graph is created.
    // Actual target selection still runs at each command's cut; discovery
    // grants neither an application nor a durable skill/owner capability.
    internal IReadOnlyList<(CombatEffectEntity Caster, CombatEffectEntity Center, float Radius)>
        FriendlyAreaParticipants(CombatEffectEntity owner, IReadOnlyList<uint>? selfRoots)
    {
        owners.TryGetValue(owner, out var state);
        var areas = new List<(CombatEffectEntity Caster, CombatEffectEntity Center, float Radius)>();
        var visited = new HashSet<(uint Effect, CombatEffectEntity Caster, CombatEffectEntity Target)>();
        void Visit(CandidateCombatEffectProgram program, CombatEffectEntity caster, CombatEffectEntity target, int depth)
        {
            if (depth > 32) throw new InvalidDataException("effect-friendly-participant-depth-exceeded");
            if (!visited.Add((program.Definition.EffectId, caster, target))) return;
            foreach (var command in program.Once.Concat(program.PeriodicCommands))
            {
                if (command is CandidateEffectTargetChildCommand { TargetMode: 3 or 4 or 5, Friendship: 1 or 2 } area)
                {
                    if (area.Radius <= 0) throw new InvalidDataException("effect-friendly-participant-radius-unqualified");
                    areas.Add((area.TargetMode is 3 or 5 ? target : caster, area.TargetMode is 3 or 5 ? target : caster, area.Radius));
                }
                else if (command is CandidateEffectChildCommand child)
                {
                    var nextCaster = child.SwapParticipants ? target : caster;
                    var nextTarget = child.SwapParticipants ? caster : child.AtCaster ? caster : target;
                    foreach (var id in child.ChildIds) VisitId(id, nextCaster, nextTarget, depth + 1);
                }
                else if (command is CandidateEffectConditionalChildrenCommand children)
                    foreach (var id in children.ChildIds) VisitId(id, caster, target, depth + 1);
                else if (command is CandidateEffectActivityChildCommand activity)
                    VisitId(activity.ChildId, caster, target, depth + 1);
            }
        }
        void VisitId(uint id, CombatEffectEntity caster, CombatEffectEntity target, int depth)
        {
            var lookup = programs(id);
            if (lookup.Program is not { Gaps.Count: 0 } program)
                throw new InvalidDataException($"effect-friendly-participant-source/{id}: {lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? [])}");
            Visit(program, caster, target, depth);
        }
        foreach (var instance in state?.Effects.Snapshot ?? [])
            if (ProgramOf(instance) is { } program) Visit(program, instance.Caster, owner, 0);
        foreach (var id in selfRoots ?? []) VisitId(id, owner, owner, 0);
        return areas.Distinct().ToArray();
    }
}
