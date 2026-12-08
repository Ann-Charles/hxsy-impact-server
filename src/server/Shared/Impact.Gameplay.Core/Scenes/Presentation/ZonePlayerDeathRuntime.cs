using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime
{
    private readonly uint playerAliveFlags;
    private bool sentPlayerDeath;
    private bool sentPlayerCombat;
    private bool sentPlayerRiding;
    private bool sentPlayerSitting;

    // Publish alive control-flag edges (riding 0x200 / sitting 0x8000 / combat 0x40000) before
    // S38006 so ChangeRideModel sees the target 0x200 state when resolving run actions.
    private async Task PublishPlayerAliveFlagsAsync(IGameConnection connection, SharedSceneActor player, bool? inCombat,
        CancellationToken cancellationToken)
    {
        if (!player.IsAlive || sentPlayerDeath) return;
        var combat = inCombat ?? sentPlayerCombat;
        var riding = player.Mount is not null;
        var sitting = player.IsSitting && !combat && !riding;
        if (sentPlayerCombat == combat && sentPlayerRiding == riding && sentPlayerSitting == sitting) return;
        var flags = playerAliveFlags | (combat ? ActorStatePackets.InCombatFlag : 0u)
            | (riding ? ActorStatePackets.RidingFlag : 0u)
            | (sitting ? ActorStatePackets.SittingFlag : 0u);
        await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId, flags), cancellationToken);
        sentPlayerCombat = combat;
        sentPlayerRiding = riding;
        sentPlayerSitting = sitting;
    }

    // Only the exact own lease has a registered player appearance in this view.
    // Keep this separate from biology corpse removal and its delayed cleanup clock.
    private async Task PublishPlayerDeathAsync(IGameConnection connection, SharedSceneActor player, bool? inCombat,
        CancellationToken cancellationToken)
    {
        if (player.IsAlive)
        {
            var combat = inCombat ?? sentPlayerCombat;
            var riding = player.Mount is not null;
            var sitting = player.IsSitting && !combat && !riding;
            var flags = playerAliveFlags | (combat ? ActorStatePackets.InCombatFlag : 0u)
                | (riding ? ActorStatePackets.RidingFlag : 0u)
                | (sitting ? ActorStatePackets.SittingFlag : 0u);
            if (!sentPlayerDeath)
            {
                if (sentPlayerCombat == combat && sentPlayerRiding == riding && sentPlayerSitting == sitting) return;
                await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId, flags), cancellationToken);
                sentPlayerCombat = combat;
                sentPlayerRiding = riding;
                sentPlayerSitting = sitting;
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
            sentPlayerRiding = riding;
            sentPlayerSitting = sitting;
            sentPlayerDeath = false;
            return;
        }
        if (sentPlayerDeath) return;
        // HP and the fatal direct result have already consumed this same snapshot.
        await connection.SendAsync(SceneEntityPackets.Stop(player.ActorId, player.Position.X, player.Position.Y, player.MovementEpoch), cancellationToken);
        await connection.SendAsync(ActorStatePackets.ControlFlags(player.ActorId,
            playerAliveFlags | ActorStatePackets.DeadActorFlag), cancellationToken);
        sentPlayerCombat = false;
        sentPlayerRiding = false;
        sentPlayerSitting = false;
        await connection.SendAsync(PlayerDeathPackets.Died(player.ActorId,
            player.Death?.KillerActorId ?? 0), cancellationToken);
        sentPlayerDeath = true;
    }
}
