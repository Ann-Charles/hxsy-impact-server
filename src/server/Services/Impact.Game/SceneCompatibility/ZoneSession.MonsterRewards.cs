using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly MonsterRewardServices? monsterRewards;
    private readonly HashSet<Guid> settledMonsterDeaths = new();
    private GroundTreasureProjection.Lease? groundTreasures;
    private readonly HashSet<uint> visibleGroundTreasures = new();
    private readonly Dictionary<Guid, long> monsterRewardRetryAt = new();

    private async Task CreditMonsterDeathsAsync(IGameConnection connection, CancellationToken ct, bool admitNew = true)
    {
        await AdvanceDeathRewardsAsync(connection, ct, admitNew);
        await SynchronizeGroundTreasuresAsync(connection, ct);
    }

    private async Task SynchronizeGroundTreasuresAsync(IGameConnection connection, CancellationToken ct)
    {
        if (monsterRewards is null || !migrationSent || closing || !sharedScene.TrySnapshot(sceneLease, out var observation)) return;
        if (groundTreasures is null)
        {
            groundTreasureLoading ??= Task.Run(() => monsterRewards.Store.AcquireGround(sharedScene.Key, ServerNow()));
            if (!groundTreasureLoading.IsCompleted) return;
            try { groundTreasures = await groundTreasureLoading; }
            catch
            {
                // A failed first SELECT must be retried by the maintenance
                // schedule, not cached forever as a faulted task.
                groundTreasureLoading = null;
                throw;
            }
        }
        var policy = monsterRewards.Store.RuntimePolicy;
        var visible = (groundTreasures?.Snapshot(ServerNow()) ?? [])
            .Where(value => LocalScenePatrolPosition.DistanceSquared(value.Position, observation.Player.Position) <= (double)policy.DropVisibilityRadius * policy.DropVisibilityRadius)
            .ToDictionary(value => value.ActorId);
        foreach (var id in visibleGroundTreasures.Where(id => !visible.ContainsKey(id)).ToArray())
        {
            await connection.SendAsync(GroundTreasurePackets.Remove(id), ct);
            visibleGroundTreasures.Remove(id);
        }
        foreach (var value in visible.Values.Where(value => !visibleGroundTreasures.Contains(value.ActorId)))
        {
            await connection.SendAsync(GroundTreasurePackets.Spawn(value), ct);
            visibleGroundTreasures.Add(value.ActorId);
        }
    }

    private void MaintainGroundTreasures()
    {
        if (monsterRewards is null || !migrationSent || closing) return;
        try { monsterRewards.Store.MaintainExpiredGround(sharedScene.Key, ServerNow()); }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error))
        { Log($"ground maintenance deferred: {error.Message}"); }
    }

    private async Task PickUpGroundTreasureAsync(uint treasureId, IGameConnection connection, CancellationToken ct)
    {
        if (monsterRewards is null || !migrationSent || closing || !visibleGroundTreasures.Contains(treasureId)
            || !sharedScene.TrySnapshot(sceneLease, out var observation) || !observation.Player.IsAlive)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), ct);
            return;
        }
        try
        {
            var receipt = monsterRewards.Store.PickUp(character.AccountId, character.Id, sharedScene.Key,
                observation.Player.Position, treasureId, ServerNow());
            if (receipt is null)
            {
                await connection.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), ct);
                Log($"ground pickup refused: treasure=0x{treasureId:X8}, position={observation.Player.Position}, reason=expired-owner-scene-or-distance");
                return;
            }
            snapshot = receipt.Value.After;
            await InventoryStatePublisher.PublishAsync(connection, receipt.Value.Before, snapshot, inventory.GetDefinition, ct);
            if (progress.DatabasePath.Assets is not null || !HasPendingAssetPersistence()) await RefreshQuestGoalsAsync(connection, ct);
            await SynchronizeGroundTreasuresAsync(connection, ct);
        }
        catch (InventoryOperationException error)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), ct);
            Log($"ground pickup refused: treasure=0x{treasureId:X8}, reason={error.Error}");
        }
        catch (CharacterAssetUnavailableException error)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), ct);
            Log($"ground pickup deferred: treasure=0x{treasureId:X8}, reason={error.Message}");
        }
    }
}
