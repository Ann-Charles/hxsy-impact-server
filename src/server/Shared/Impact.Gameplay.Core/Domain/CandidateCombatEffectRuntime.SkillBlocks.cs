using System.Collections.Frozen;

namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private CandidateCombatEffectProgram? InstanceProgram(CandidateCombatEffectInstance instance)
        => instance.Definition.RuntimeProgram ?? programs(instance.Definition.EffectId).Program;

    public bool IsSkillBlocked(CombatEffectEntity entity, ushort skill, ushort group = 0)
        => owners.TryGetValue(entity, out var owner) && owner.Effects.Snapshot.Any(instance =>
            (instance.ExpiresAt is null || instance.ExpiresAt > lastObservedTime)
            && InstanceProgram(instance)?.SkillBlocks.Any(block => block.Skills.Contains(skill)
                || group != 0 && block.Skills.Contains(group)) == true);

    private IReadOnlySet<uint> SkillBlockSources(Owner owner)
        => owner.Effects.Snapshot.Where(instance => InstanceProgram(instance)?.SkillBlocks.Count > 0)
            .Select(instance => instance.Definition.EffectId).ToFrozenSet();
}

public sealed partial class SharedSceneInstance
{
    public bool IsPlayerSkillBlocked(ScenePlayerLease lease, ushort skill, ushort group = 0)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            return combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
                && runtime.IsSkillBlocked(new(lease.ActorId, lease.Token), skill, group);
        }
    }
}
