using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task SendStatPointsAsync(IGameConnection connection, CancellationToken ct)
    {
        await connection.SendAsync(PlayerStatPointPackets.State(profile.StatPoints, 0), ct);
        await connection.SendAsync(PlayerStatPointPackets.State(profile.StatPoints, 1), ct);
    }

    private async Task HandleStatPointsAsync(ushort message, PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        bool committed = false;
        try
        {
            byte side, first = 0, second = 0, third = 0;
            if (message == PlayerStatPointPackets.AllocateRequest)
                (side, first, second, third) = PlayerStatPointPackets.ReadAllocation(reader);
            else side = PlayerStatPointPackets.ReadReset(reader);
            if (statPoints is null || !migrationSent) throw new InvalidDataException("stat-points-services-or-scene-unavailable");
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                void Commit(StatPointCommit proposed, Action commit)
                {
                    ValidatePlayerProgressProfile(proposed.Profile);
                    commit();
                }
                var result = message == PlayerStatPointPackets.ResetRequest
                    ? statPoints.Reset(character, side, Commit, FuryPercentages(fury))
                    : statPoints.Allocate(character, side, first, second, third, Commit, FuryPercentages(fury));
                committed = true;
                return new ScenePersistedHealth<StatPointCommit>(result, result.Profile.CurrentHp, result.Profile.MaxHp, result.Profile);
            }, async (commit, token) =>
            {
                committed = true;
                if (commit.Result.AttributesChanged)
                    await PublishPlayerDerivedSnapshotAsync(connection, sceneLease.ActorId, commit.Profile, token);
                if (commit.Result.GoldAfter is { } gold) await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, gold, token);
                await SendStatPointsAsync(connection, token);
                if (commit.Before.CurrentHp != commit.Profile.CurrentHp && scene is not null) await scene.RefreshAsync(connection, token);
                Log($"Stat points committed: request={message}, side={side}, attack={profile.StatPoints.AttackRemaining}, defence={profile.StatPoints.DefenceRemaining}");
            }, ct, memoryPlan: (source, fury, scope) =>
            {
                var proposed = statPoints.PlanMemory(source, character, side, first, second, third,
                    message == PlayerStatPointPackets.ResetRequest, FuryPercentages(fury));
                var live = proposed.Result.Profile;
                live = live with { CurrentHp = scope.ProjectCurrentHp(live) };
                return proposed.Project(result => new ScenePersistedHealth<StatPointCommit>(
                    result with { Profile = live }, live.CurrentHp, live.MaxHp, live));
            });
            if (transition is null) throw new InvalidDataException("stat-points-scene-owner-unavailable");
        }
        catch (Exception error) when (!committed && error is InvalidDataException or OverflowException)
        {
            Log($"Stat points rejected: request={message}, reason={error.Message}");
            await connection.SendAsync(RequestFailurePackets.Failure(message), ct);
            await SendStatPointsAsync(connection, ct);
            await connection.SendAsync(ChannelTextPackets.Literal(error.Message == "Insufficient currency balance."
                ? "金币不足，无法重置属性点数。" : "属性点数操作未完成，已恢复当前状态。"), ct);
        }
    }
}
