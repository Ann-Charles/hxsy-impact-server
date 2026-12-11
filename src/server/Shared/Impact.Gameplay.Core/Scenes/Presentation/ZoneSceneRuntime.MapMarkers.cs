using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly Dictionary<uint, SharedSceneActor> sentMapMarkers = new();

    private async Task PublishMapMarkersAsync(IGameConnection connection, SharedSceneSnapshot snapshot, CancellationToken ct)
    {
        // The immutable published map snapshot includes off-screen actors. Map pins
        // neither widen combat/AOI interest nor grant a remote interaction capability.
        var current = snapshot.Actors.Where(actor => actor.Kind == SceneActorKind.Biology && actor.IsAlive
                && actor.OwnerActorId == 0 && scene.HasNativeMapMarker(actor.BiologyId))
            .ToDictionary(actor => actor.ActorId);
        foreach (var old in sentMapMarkers.Values.ToArray())
        {
            if (current.TryGetValue(old.ActorId, out var active) && active.BiologyId == old.BiologyId) continue;
            await connection.SendAsync(SceneMapMarkerPackets.Set(old.ActorId, checked((ushort)old.BiologyId), old.Position, remove: true), ct);
            sentMapMarkers.Remove(old.ActorId);
        }
        foreach (var actor in current.Values.OrderBy(actor => actor.ActorId))
        {
            if (sentMapMarkers.TryGetValue(actor.ActorId, out var old) && old.BiologyId == actor.BiologyId
                && old.Position == actor.Position) continue;
            await connection.SendAsync(SceneMapMarkerPackets.Set(actor.ActorId, checked((ushort)actor.BiologyId), actor.Position), ct);
            sentMapMarkers[actor.ActorId] = actor;
        }
    }

    public async Task ClearMapMarkersAsync(IGameConnection connection, CancellationToken ct)
    {
        await updateGate.WaitAsync(ct);
        try
        {
            foreach (var old in sentMapMarkers.Values.OrderBy(actor => actor.ActorId))
                await connection.SendAsync(SceneMapMarkerPackets.Set(old.ActorId, checked((ushort)old.BiologyId), old.Position, remove: true), ct);
            sentMapMarkers.Clear();
        }
        finally { updateGate.Release(); }
    }
}
