using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed record GmGameplayServices(CharacterExperienceStore Experience, ClientSceneCatalog Biology,
    Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? MonsterSkills = null);

public sealed partial class ZoneSession
{
    private readonly GmGameplayServices? gmGameplay;

    private bool TryGetBiologyProfile(uint id, [NotNullWhen(true)] out SceneBiologyPlayerCombatProfile? result) =>
        biologyCombatProfiles.TryGetValue(id, out result)
        || scene is not null && scene.CombatProfiles.TryGetValue(id, out result);

    private IReadOnlyDictionary<uint, SceneBiologyPlayerCombatProfile> ReadBiologyProfiles() =>
        scene is null ? biologyCombatProfiles : biologyCombatProfiles.Concat(scene.CombatProfiles)
            .GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.First().Value);

    private async Task<IReadOnlyList<uint>?> ExecuteGmGameplayAsync(LocalGmCommand request,
        IGameConnection connection, CancellationToken token)
    {
        if (request.Command is "exp" or "level")
        {
            var services = gmGameplay ?? throw new LocalGmException("GM growth services are not configured.", 503);
            var transition = await CommitPlayerProgressCoreAsync((actor, fury) =>
            {
                using var database = BusinessDatabase.Open(progress.DatabasePath);
                using var transaction = database.BeginTransaction();
                BusinessDatabase.RequireOwner(database, transaction, character.AccountId, character.Id);
                CharacterExperienceReceipt? reward = null;
                CharacterInitialProfile after;
                if (request.Command == "exp")
                {
                    reward = services.Experience.ApplyRewardInTransaction(database, transaction, character.Id,
                        checked((ulong)request.Value!.Value), FuryPercentages(fury));
                    after = reward.Profile;
                }
                else after = services.Experience.SetLevelInTransaction(database, transaction, character.Id,
                    checked((ushort)request.Value!.Value), FuryPercentages(fury));
                ValidatePlayerProgressProfile(after);
                transaction.Commit();
                Log($"GM progress committed: command={request.Command}, value={request.Value}, level={actor.Level}->{after.Level}, xp={after.Experience}");
                return new ScenePersistedHealth<CharacterExperienceReceipt?>(reward, after.CurrentHp, after.MaxHp, after);
            }, async (commit, ct) =>
            {
                if (commit.Result is { } reward)
                    await PlayerProgressPublisher.PublishRewardAsync(connection, sceneLease.ActorId, sceneLease.ActorId,
                        reward, commit.Profile, ct, commit.NewAbilities, commit.UpdatedAbilities,
                        commit.Profile.AttributeBuildPlan is null ? null : sharedScene.ReadPlayerAttributes(sceneLease));
                else
                {
                    await PlayerProgressPublisher.PublishAsync(connection, sceneLease.ActorId, sceneLease.ActorId,
                        commit.Before, commit.Profile, ct, allowLevelDecrease: true,
                        abilities: commit.NewAbilities, updatedAbilities: commit.UpdatedAbilities,
                        attributes: commit.Profile.AttributeBuildPlan is null ? null : sharedScene.ReadPlayerAttributes(sceneLease));
                    await PublishPassiveAttributeSnapshotAsync(connection, ct);
                    // Setting the same level still resets XP and heals, so synchronize HP normally.
                    if (commit.Before.Level == commit.Profile.Level)
                    {
                        await PublishPlayerDerivedSnapshotAsync(connection, sceneLease.ActorId, commit.Profile, ct);
                        if (scene is not null) await scene.RefreshAsync(connection, ct);
                    }
                }
                if (weaponExpert is not null && (commit.Before.Level != commit.Profile.Level
                    || commit.Before.WeaponExpert != commit.Profile.WeaponExpert))
                {
                    await SendWeaponExpertAsync(connection, ct);
                    await PublishPassiveAttributeSnapshotAsync(connection, ct);
                }
                else if (commit.Result is not null) await PublishPassiveAttributeSnapshotAsync(connection, ct);
            }, token, memoryPlan: (source, fury, scope) =>
            {
                CharacterExperienceReceipt? reward = null;
                CharacterInitialProfile durable, live;
                if (request.Command == "exp")
                {
                    var proposed = services.Experience.PreviewReward(source.State.Profile, source.State.Inventory,
                        checked((ulong)request.Value!.Value), FuryPercentages(fury), runtimeDetached: true);
                    durable = proposed.Durable; reward = proposed.Receipt; live = reward.Profile;
                }
                else
                {
                    var proposed = services.Experience.PreviewSetLevel(source.State.Profile, source.State.Inventory,
                        checked((ushort)request.Value!.Value), FuryPercentages(fury));
                    durable = proposed.Durable; live = proposed.Live;
                }
                live = live with { CurrentHp = scope.ProjectCurrentHp(live) };
                if (reward is not null) reward = reward with { Profile = live };
                Log($"GM progress prepared in memory: command={request.Command}, value={request.Value}, level={source.State.Profile.Level}->{live.Level}, xp={live.Experience}");
                return new CharacterAssetMutation<ScenePersistedHealth<CharacterExperienceReceipt?>>(
                    source.State.Inventory, durable, new(reward, live.CurrentHp, live.MaxHp, live))
                    { Changed = durable != source.State.Profile };
            }, restoreLivingHealth: request.Command == "level");
            if (transition is null) throw new LocalGmException("Scene ownership changed before the progress commit.");
            return null;
        }
        if (request.Command == "spawn")
        {
            var services = gmGameplay ?? throw new LocalGmException("GM biology services are not configured.", 503);
            if (scene is null) throw new LocalGmException("Scene runtime is unavailable.");
            var definition = services.Biology.GetBiologyDefinition(checked((uint)request.Value!.Value));
            var births = scene.SpawnTemporaryBiology(definition, request.Count, services.MonsterSkills?.Invoke(definition));
            Log($"GM biology spawned: biology={definition.ClientId}, count={births.Count}, actors={string.Join(',', births.Select(a => a.ActorId))}");
            await scene.RefreshAsync(connection, token);
            return births.Select(actor => actor.ActorId).ToArray();
        }
        var targetId = request.Value is { } value ? checked((uint)value) : sharedScene.ReadMapSelectedTarget(sceneLease);
        if (targetId == 0) throw new LocalGmException("请先选中怪物，或传入场景目标ID；不是怪物资料ID。", 400);
        if (scene is null || !await scene.IsVisibleBiologyAsync(targetId, token))
            throw new LocalGmException($"目标0x{targetId:X8}不在当前可见怪物列表。");
        var damage = sharedScene.TryDamage(sceneLease, targetId, uint.MaxValue, scene.DespawnRadius);
        if (!damage.Accepted) throw new LocalGmException($"目标0x{targetId:X8}不能被杀死：{damage.Error}。");
        Log($"GM target killed: actor=0x{targetId:X8}, beforeHp={damage.Change!.BeforeHp}");
        await scene.RefreshAsync(connection, token);
        return [targetId];
    }

    internal static LocalGmCommand ParseGmCommand(string[] words, long characterId) =>
        LocalGmCommandParser.Parse(words, characterId);
}
