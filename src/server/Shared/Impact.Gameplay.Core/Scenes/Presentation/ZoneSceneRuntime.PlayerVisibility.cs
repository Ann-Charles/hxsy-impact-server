using Impact.Server.Domain;
using System.Collections.Frozen;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly HashSet<CombatEffectEntity> businessPlayerInterest = [];

    // Player target IDs can come from a server-owned team selection. Business
    // eligibility uses the current scene/AOI image, not a fictional S36124 or
    // another player's own S4038 initialization. Do not add these IDs to the
    // native sentPositions/CaptureVisibleActorIds image.
    public async Task<ScenePlayerBusinessVisibility?> ReadBusinessVisiblePlayerAsync(uint actorId, CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            if (disposed || stoppingForMenuExit || actorId is 0 or > int.MaxValue
                || publicationAllowed is not null && !publicationAllowed()) return null;
            RefreshBusinessPlayerInterest();
            foreach (var entity in businessPlayerInterest)
                if (entity.ActorId == actorId) return new(observerLease, entity, businessPlayerInterest.ToFrozenSet());
            return null;
        }
        finally { updateGate.Release(); }
    }

    // Called under the same per-view gate on ordinary refreshes as well as
    // business reads, so a departed/replaced player cannot keep stale retained
    // hysteresis simply because no friendly input was sent during its absence.
    private void RefreshBusinessPlayerInterest()
    {
        var current = scene.World.ReadPlayerBusinessInterest(observerLease, businessPlayerInterest, scene.RuntimePolicy);
        businessPlayerInterest.Clear(); businessPlayerInterest.UnionWith(current);
    }
}
