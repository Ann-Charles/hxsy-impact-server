using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly Dictionary<CombatEffectEntity, (TimeSpan Started, ushort Mode, bool VictimFloat, long Generation)> sentAirMotions = new();

    private void RememberAirMotion(SceneWorldEffectEvent item)
    {
        if (item.VictimFloatTrajectory is { } trajectory)
            sentAirMotions[item.Owner] = (trajectory.StartedAt, 0, true, trajectory.Generation);
        else if (item.VictimFloatGeneration is { } generation)
        {
            if (sentAirMotions.TryGetValue(item.Owner, out var sent) && sent.VictimFloat && sent.Generation == generation)
                sentAirMotions.Remove(item.Owner);
        }
        else if (item.ActiveAirMotion is { } flight) sentAirMotions[item.Owner] = (flight.StartedAt, flight.Mode, false, 0);
        else if (item.AirMotion is { Mode: 0 }) sentAirMotions.Remove(item.Owner);
    }

    private async Task PublishActiveAirMotionsAsync(IGameConnection connection, SharedSceneSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var own = new CombatEffectEntity(observerLease.ActorId, observerLease.Token);
        foreach (var item in snapshot.ActiveAirMotions)
        {
            if (item.Owner != own && !sentPositions.ContainsKey(item.Owner.ActorId)) continue;
            var stamp = (item.StartedAt, item.Motion.Mode, item.VictimFloat, item.Generation);
            if (sentAirMotions.TryGetValue(item.Owner, out var sent) && sent == stamp) continue;
            await connection.SendAsync(JumpPackets.Jump(item.Owner.ActorId, item.Motion), cancellationToken);
            sentAirMotions[item.Owner] = stamp;
        }
        foreach (var owner in sentAirMotions.Keys.Where(owner => owner != own
            && !sentPositions.ContainsKey(owner.ActorId)).ToArray()) sentAirMotions.Remove(owner);
    }
}
