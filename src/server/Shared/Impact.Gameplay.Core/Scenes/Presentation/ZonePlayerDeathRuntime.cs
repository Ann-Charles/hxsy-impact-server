using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly uint playerAliveFlags;
    private bool sentPlayerDeath;
    private bool sentPlayerCombat;

    // Only the exact own lease has a registered player appearance in this view.
    // Keep this separate from biology corpse removal and its delayed cleanup clock.
    private async Task PublishPlayerDeathAsync(IGameConnection connection, SharedSceneActor player, bool? inCombat,
        CancellationToken cancellationToken)
    {
        if (player.IsAlive)
        {
            var combat = inCombat ?? sentPlayerCombat;
            var flags = playerAliveFlags | (combat ? ActorStatePackets.InCombatFlag : 0u);
            if (!sentPlayerDeath)
            {
                if (sentPlayerCombat == combat) return;
                await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId, flags), cancellationToken);
                sentPlayerCombat = combat;
                return;
            }
            if (player.PlayerReviveSequence > 0)
            {
                await connection.SendAsync(MovementPackets.PositionAcknowledgement(player.ActorId,
                    player.Position.X, player.Position.Y), cancellationToken);
                await connection.SendAsync(SceneEntityPackets.Stop(player.ActorId, player.Position.X, player.Position.Y, player.MovementEpoch), cancellationToken);
            }
            await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId, flags), cancellationToken);
            if (player.PlayerReviveSequence > 0)
                await connection.SendAsync(PlayerRevivePackets.Revived(player.ActorId, flags), cancellationToken);
            sentPlayerCombat = combat;
            sentPlayerDeath = false;
            return;
        }
        if (sentPlayerDeath) return;
        // HP and the fatal direct result have already consumed this same snapshot.
        await connection.SendAsync(SceneEntityPackets.Stop(player.ActorId, player.Position.X, player.Position.Y, player.MovementEpoch), cancellationToken);
        await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId,
            playerAliveFlags | ActorStatePackets.DeadActorFlag), cancellationToken);
        sentPlayerCombat = false;
        await connection.SendAsync(PlayerDeathPackets.Died(player.ActorId,
            player.Death?.KillerActorId ?? 0), cancellationToken);
        sentPlayerDeath = true;
    }
}
