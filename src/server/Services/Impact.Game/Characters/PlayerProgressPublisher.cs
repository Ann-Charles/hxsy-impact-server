using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Use only after the caller's successful persistent/scene commit. A transport failure must
// never trigger the reward transaction again. Business ACKs keep their own ordering.
public static class PlayerProgressPublisher
{
    public static async Task PublishRewardAsync(IGameConnection connection, uint actorId, uint attributeActorId,
        CharacterExperienceReceipt receipt, CharacterInitialProfile after, CancellationToken ct,
        IReadOnlyList<InitialPlayerAbility>? abilities = null, IReadOnlyList<InitialPlayerAbility>? updatedAbilities = null,
        PlayerBattleAttributeSnapshot? attributes = null, bool includeDerivedStats = true)
    {
        await PublishAsync(connection, actorId, attributeActorId, receipt.Before, after, ct,
            abilities: abilities, updatedAbilities: updatedAbilities, attributes: attributes,
            includeDerivedStats: includeDerivedStats);
        // Level-up consumes part of the grant, so remainder subtraction is not
        // the credited amount. Exclude XP discarded by the normal-growth cap.
        if (receipt.Rewards.Count != 0)
            await PlayerNotificationPublisher.ExperienceAsync(connection, receipt.Rewards, ct);
        else
            await PlayerNotificationPublisher.ExperienceAsync(connection,
                checked(receipt.BaseReward - receipt.Advance.DiscardedExperience), ct);
    }

    public static async Task PublishAsync(IGameConnection connection, uint actorId, uint attributeActorId,
        CharacterInitialProfile before, CharacterInitialProfile after, CancellationToken ct, bool allowLevelDecrease = false,
        IReadOnlyList<InitialPlayerAbility>? abilities = null, IReadOnlyList<InitialPlayerAbility>? updatedAbilities = null,
        PlayerBattleAttributeSnapshot? attributes = null, bool includeDerivedStats = true)
    {
        foreach (var feature in after.UnlockedFeatures.Except(before.UnlockedFeatures, StringComparer.Ordinal))
            if (feature == CharacterFeatures.WeaponGems)
                await connection.SendAsync(ChannelTextPackets.Literal("已开启武器宝玉功能，可在武器专精页面装入宝玉。"), ct);
            else if (feature == CharacterFeatures.DungeonEntry)
                await connection.SendAsync(ChannelTextPackets.Literal("已开启副本入口，可在主城或野外通过副本入口界面查看副本。"), ct);
        if (before.EudemonStage != after.EudemonStage)
            await connection.SendAsync(EudemonStagePackets.State(actorId, after.EudemonStage), ct);
        if (before.EffectiveCharacterStateFlags != after.EffectiveCharacterStateFlags)
            await connection.SendAsync(WeaponClassPackets.Qualification(actorId, after.EffectiveCharacterStateFlags), ct);
        if (after.Level != before.Level)
        {
            if (!allowLevelDecrease && after.Level < before.Level) throw new InvalidDataException("Growth receipt decreased level.");
            // S9190 also writes absolute current HP. Neither a preceding level
            // delta nor a subsequent HP delta can be sent for this transition.
            await connection.SendAsync(CharacterExperiencePackets.LevelUp(actorId, after.Level, after.CurrentHp), ct);
            // A cross-service common result publishes the final live Map
            // attributes in its normal status group, after Buff/Fury binding.
            if (includeDerivedStats)
                await PlayerDerivedStatsPublisher.PublishAsync(connection, attributeActorId, after, ct, attributes);
            if (after.AdventureRoadNodes.Count != 0 || before.AdventureRoadNodes.Count != 0)
                await connection.SendAsync(AdventureRoadPackets.State(after.AdventureRoadNodes), ct);
        }
        foreach (var ability in abilities ?? [])
            await connection.SendAsync(PlayerSkillRegistrationPackets.Register(ability.SkillId, ability.RawValue), ct);
        if (updatedAbilities is { Count: > 0 })
            await connection.SendAsync(PlayerSkillRegistrationPackets.UpdateValues(updatedAbilities), ct);
        if (before.StatPoints != after.StatPoints)
        {
            await connection.SendAsync(PlayerStatPointPackets.State(after.StatPoints, 0), ct);
            await connection.SendAsync(PlayerStatPointPackets.State(after.StatPoints, 1), ct);
        }
        await connection.SendAsync(CharacterExperiencePackets.Experience(actorId, after.Experience), ct);
    }
}
