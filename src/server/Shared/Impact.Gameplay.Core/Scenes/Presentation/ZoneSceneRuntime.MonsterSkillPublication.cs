using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private bool MonsterSkillSourcePublished(SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, SceneMonsterSkillEvent item)
        => BiologyIncarnationPublished(snapshot, actorsById, new(item.SourceId, item.Incarnation));

    private bool MonsterSkillTargetInitialized(SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, IReadOnlySet<uint> previouslyKnown,
        SceneMonsterSkillEvent item)
        => item.Target == observerLease
            || (item.SummonOwner is not null || item.TargetIsBiology)
                && previouslyKnown.Contains(item.Target.ActorId)
                && BiologyIncarnationPublished(snapshot, actorsById, new(item.Target.ActorId, item.Target.Token));

    private bool BiologyIncarnationPublished(SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, CombatEffectEntity identity)
        => identity.Incarnation != Guid.Empty
            && sentPositions.ContainsKey(identity.ActorId)
            && nativeCombatAttributeOwners.TryGetValue(identity.ActorId, out var registered) && registered == identity
            && snapshot.CombatAttributes is { } attributes && attributes.Owners.Contains(identity)
            && actorsById.TryGetValue(identity.ActorId, out var actor) && actor.Kind == SceneActorKind.Biology;
}
