using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    // Qualify against the live Map lease and its monotonic scene clock. The
    // caller owns only this route's countdown metadata, never a Store or asset
    // transaction while it waits for the native client's confirmation.
    public async Task<ScenePlayerMenuExitState?> ReadMenuExitStateAsync(SceneActorIdentity identity,
        CancellationToken cancellationToken)
    {
        var actor = RequireActive(identity);
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return actor.Ready && actor.Scene.Definition.World.TryGetPlayerMenuExitState(actor.Lease, out var state)
                ? state : null;
        }
        finally { actor.Commands.Release(); }
    }
}
