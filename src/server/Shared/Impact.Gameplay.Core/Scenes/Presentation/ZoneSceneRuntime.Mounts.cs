using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly Dictionary<CombatEffectEntity, SceneMountState> sentMounts = new();

    private async Task PublishMountsAsync(IGameConnection connection, SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, CancellationToken cancellationToken)
    {
        var buffOwners = snapshot.CombatBuffs?.Owners.ToDictionary(owner => owner.ActorId);
        var current = snapshot.Actors.Where(actor => actor.Kind == SceneActorKind.Player)
            .Select(actor => (Actor: actor, Owner: buffOwners?.GetValueOrDefault(actor.ActorId) ?? default))
            .Where(value => value.Owner.Incarnation != Guid.Empty && BuffOwnerVisible(snapshot, actorsById, value.Owner)).ToArray();
        var owners = current.Select(value => value.Owner).ToHashSet();
        foreach (var retired in sentMounts.Keys.Where(owner => !owners.Contains(owner)).ToArray()) sentMounts.Remove(retired);
        foreach (var (actor, owner) in current)
        {
            sentMounts.TryGetValue(owner, out var previous);
            if (actor.Mount == previous) continue;
            await connection.SendAsync(MountPackets.State(actor.ActorId, actor.Mount,
                previous?.Source.OriginalMovementFlags ?? 0, previous?.Ride.FixedMovement == true), cancellationToken);
            if (actor.Mount is { } mounted) sentMounts[owner] = mounted;
            else sentMounts.Remove(owner);
        }
    }
}
