using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly PlayerReviveServices? reviveServices;

    private void PrepareDeadPlayerLogin()
    {
        if (profile.CurrentHp != 0 || reviveServices is null) return;
        var point = reviveServices.Points.Resolve(profile, locationMapId, sharedScene.Key);
        // Offline initialization only, before a live scene/HP owner exists.
        // Online revival never calls this persisted-death compatibility store.
        var saved = reviveServices.Store.Commit(character.AccountId, character.Id, profile.MaxHp,
            point, sharedScene.Key.InstanceId, ServerNow());
        profile = saved.Profile;
        reportedX = saved.Location.Position.X;
        reportedY = saved.Location.Position.Y;
        SetKnownSelfEffects([]);
        nextRecoveryUtcMs = null;
        Log(FormattableString.Invariant($"dead login revived: hp=1/{profile.MaxHp}, map={point.MapClientId}, node={point.NodeId}, x={reportedX:F3}, y={reportedY:F3}"));
    }

    private async Task RevivePlayerAsync(uint mode, IGameConnection connection, CancellationToken cancellationToken)
    {
        if (!migrationSent || closing || reviveServices is null || progress.DatabasePath.Assets is not { } assets
            || mode != PlayerRevivePackets.NearbyMode)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(PlayerRevivePackets.RequestMessage), cancellationToken);
            Log($"revive refused: mode={mode}, reason=not-ready-or-unsupported-mode");
            return;
        }
        CharacterReviveCommit? result = null;
        try
        {
            if (!assets.TryRead(character.AccountId, character.Id, out var current))
                throw new CharacterAssetUnavailableException("Revive memory assets are not ready.");
            var point = reviveServices.Points.Resolve(current!.Profile, locationMapId, sharedScene.Key);
            var committed = sharedScene.TryRevivePlayer(sceneLease, point.Position,
                actor =>
                {
                    var receipt = assets.Revive(character.AccountId, character.Id,
                        actor, point, sharedScene.Key.InstanceId, ServerNow());
                    return new ScenePersistedHealth<CharacterReviveCommit>(receipt, 1, actor.MaxHp, receipt.Profile);
                }, out var commit);
            if (committed)
            {
                result = commit!.Result;
                if (commit.AppliedProfile is { } applied) result = result with { Profile = applied };
            }
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException
            or CharacterAssetUnavailableException or CharacterAssetVersionConflictException)
        {
            Log($"revive refused: mode={mode}, reason={error.Message}");
        }
        if (result is null)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(PlayerRevivePackets.RequestMessage), cancellationToken);
            return;
        }
        profile = result.Profile;
        reportedX = result.Location.Position.X;
        reportedY = result.Location.Position.Y;
        preserveUnavailableLocation = false;
        jumps = new();
        pendingMenuExitAt = null;
        nextRecoveryUtcMs = null;
        npcInteraction.Clear();
        npcShopContext = null;
        questWindow = null;
        await SynchronizeItemBuffsAsync([], connection, ServerNow(), cancellationToken);
        if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
        Log(FormattableString.Invariant($"nearby revive committed: hp=1/{profile.MaxHp}, map={locationMapId}, x={reportedX:F3}, y={reportedY:F3}"));
    }
}
