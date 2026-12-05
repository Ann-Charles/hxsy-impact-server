using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Permanent node selection and reset currency share the ordinary Game asset
// proposal. Map installs its sources and publishes the final live snapshot.
internal sealed class GameAdventureRoadBusiness(AdventureRoadServices? services)
{
    internal static bool Handles(ushort message) => message is
        AdventureRoadPackets.LearnRequest or AdventureRoadPackets.ResetRequest;

    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, Character character, MapGameBusinessFacts facts)
    {
        IReadOnlyList<uint>? requested;
        if (message == AdventureRoadPackets.LearnRequest) requested = AdventureRoadPackets.ReadLearn(reader);
        else if (message == AdventureRoadPackets.ResetRequest) { reader.End(); requested = null; }
        else throw new InvalidDataException("Native request has no adventure road business capability.");
        if (services is null) throw new InvalidDataException("adventure-road-services-unavailable");
        _ = new PlayerRuntimeHealth(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level)
            .Project(context.State.Profile);
        var mutation = services.Store.PlanMemory(context, character, requested,
            message == AdventureRoadPackets.ResetRequest, active: null);
        // Qualify the entire selection before admitting any budget, currency or
        // source changes; unsupported purchased nodes cannot partially apply.
        services.Effects.RequireLearnable(mutation.Profile);
        var frames = new List<byte[]>();
        if (mutation.Result.GoldAfter is { } gold)
            frames.AddRange(CurrencyStatePublisher.PrepareBalance(1, gold));
        frames.Add(AdventureRoadPackets.State(mutation.Profile.AdventureRoadNodes));
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray());
    }

    internal static byte[][] Rejected(ushort message, CharacterInitialProfile profile, Exception error) =>
        [RequestFailurePackets.Failure(message), AdventureRoadPackets.State(profile.AdventureRoadNodes),
            ChannelTextPackets.Literal(error.Message.StartsWith("adventure-road-node-effects-unavailable", StringComparison.Ordinal)
                || error.Message.StartsWith("adventure-road-passive-movement-consumer-unavailable", StringComparison.Ordinal)
                ? "此节点的效果尚未接通，未消耗点数。"
                : error.Message == "Insufficient currency balance." ? "金币不足，无法重置冒险之路。"
                : "冒险之路操作未完成，已恢复当前状态。")];
}
