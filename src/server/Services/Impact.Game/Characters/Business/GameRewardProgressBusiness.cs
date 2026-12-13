using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Freeze the ordinary progress publisher's output with the original reward
// proposal. Map only releases these frames after its common completion.
internal static class GameRewardProgressBusiness
{
    internal sealed record Presentation(byte[][] Frames, IReadOnlyDictionary<ushort, ushort> Skills);

    internal static Presentation Prepare(uint actor, CharacterInitialProfile before,
        CharacterInitialProfile after, IReadOnlyList<MonsterRewardSettlement> settlements,
        ClientSkillCatalog? catalog, IReadOnlyDictionary<ushort, ushort> registered)
    {
        var rewards = settlements.Where(value => !value.Receipt.Duplicate && value.Receipt.Experience is not null)
            .Select(value => value.Receipt.Experience!).ToArray();
        var next = registered.ToDictionary();
        var abilities = rewards.Length == 0 ? [] : catalog?.GetLevelAbilities(after, registered) ?? [];
        var fresh = abilities.Where(value => !registered.TryGetValue(value.SkillId, out var raw) || raw == 0).ToArray();
        var updated = abilities.Where(value => registered.TryGetValue(value.SkillId, out var raw)
            && raw != 0 && raw != value.RawValue).ToArray();
        foreach (var ability in abilities) next[ability.SkillId] = ability.RawValue;
        var sink = new GameBusinessFrameCollector();
        if (rewards.Length != 0)
            PlayerProgressPublisher.PublishAsync(sink, actor, actor, before, after, CancellationToken.None,
                abilities: fresh, updatedAbilities: updated, includeDerivedStats: false).GetAwaiter().GetResult();
        if (before.Gathering != after.Gathering)
        {
            sink.SendAsync(LifeSkillPackets.Gathering(after.Gathering), CancellationToken.None).GetAwaiter().GetResult();
            sink.SendAsync(ChannelTextPackets.Literal($"获得采集经验 {after.Gathering.TotalExperience - before.Gathering.TotalExperience}。"),
                CancellationToken.None).GetAwaiter().GetResult();
        }
        foreach (var reward in rewards)
            PlayerNotificationPublisher.ExperienceAsync(sink, reward.Rewards, CancellationToken.None).GetAwaiter().GetResult();
        return new(sink.Frames, next);
    }
}
