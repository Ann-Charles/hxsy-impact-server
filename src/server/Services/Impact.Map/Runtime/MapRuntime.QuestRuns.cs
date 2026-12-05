using System.Collections.Concurrent;
using Impact.Server.Persistence.ClientData;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private readonly ConcurrentDictionary<SceneEntry, Task> questRunWorkerStops = new(ReferenceEqualityComparer.Instance);

    // Call only after exact actor removal under admissionGate. A future actor
    // cannot race this last-owner decision; Activate uses the same scheduler's
    // explicit restart gate. Saved instance identity and world progress remain.
    private void StopUnownedQuestRun(SceneEntry scene)
    {
        if (!ClientQuestSceneEventCatalog.IsQuestRunInstance(scene.Identity.InstanceId)
            || actors.Values.Any(actor => ReferenceEquals(actor.Scene, scene))) return;
        if (!scene.Events.IsQuiescent || actions.Values.Any(action => ReferenceEquals(action.Actor.Scene, scene)
                && !action.Released && !action.Aborted))
        {
            log($"Quest script run idle retirement retained unresolved sources: scene={scene.Identity}.");
            return;
        }
        questRunWorkerStops[scene] = ticks.StopAsync(scene);
    }
}
