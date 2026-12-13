using Impact.Server.Domain;
using Impact.Service.Contracts;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    // Qualify against the live Map lease and its monotonic scene clock. The
    // caller owns only this route's countdown metadata, never a Store or asset
    // transaction while it waits for the native client's confirmation.
    public async Task<ScenePlayerMenuExitState?> ReadMenuExitStateAsync(SceneActorIdentity identity,
        CancellationToken cancellationToken, bool requireSitting = false)
    {
        var actor = RequireActive(identity);
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var world = actor.Scene.Definition.World;
            if (requireSitting && (!world.TryReadPlayerState(actor.Lease, out var player, out _) || !player.IsSitting))
                return null;
            return actor.Ready && world.TryGetPlayerMenuExitState(actor.Lease, out var state)
                ? state : null;
        }
        finally { actor.Commands.Release(); }
    }
    public async Task<bool> SetMenuExitSittingAsync(SceneActorIdentity identity, bool sitting,
        IGameConnection output, CancellationToken cancellationToken)
    {
        var actor = RequireActive(identity);
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!actor.Ready || !actor.Scene.Definition.World.TrySetPlayerSitting(actor.Lease, sitting, out _))
                return false;
            await output.SendAsync(ActorStatePackets.ActionAck(actor.Lease.ActorId, sitting ? (byte)4 : (byte)5),
                cancellationToken).ConfigureAwait(false);
            await actor.View!.RefreshAsync(output, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally { actor.Commands.Release(); }
    }

}
