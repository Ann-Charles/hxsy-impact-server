using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Game owns the budget and permanent contribution. Map installs the proposed
// sources and publishes its live derived values after common completion.
internal sealed class GameStatPointBusiness(CharacterStatPointStore points)
{
    internal static bool Handles(ushort message) => message is
        PlayerStatPointPackets.AllocateRequest or PlayerStatPointPackets.ResetRequest;

    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, Character character, MapGameBusinessFacts facts)
    {
        byte side, first = 0, second = 0, third = 0;
        if (message == PlayerStatPointPackets.AllocateRequest)
            (side, first, second, third) = PlayerStatPointPackets.ReadAllocation(reader);
        else if (message == PlayerStatPointPackets.ResetRequest)
            side = PlayerStatPointPackets.ReadReset(reader);
        else throw new InvalidDataException("Native request has no stat point business capability.");
        _ = new PlayerRuntimeHealth(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level)
            .Project(context.State.Profile);
        // Temporary effects belong to Map, never to Game's permanent snapshot.
        var mutation = points.PlanMemory(context, character, side, first, second, third,
            message == PlayerStatPointPackets.ResetRequest, active: null);
        var result = mutation.Result;
        var frames = new List<byte[]>();
        if (result.GoldAfter is { } gold)
            frames.AddRange(CurrencyStatePublisher.PrepareBalance(1, gold));
        frames.AddRange(States(result.Profile.StatPoints));
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray());
    }

    internal static byte[][] States(PlayerStatPoints points) =>
        [PlayerStatPointPackets.State(points, 0), PlayerStatPointPackets.State(points, 1)];

    internal static byte[][] Rejected(ushort message, PlayerStatPoints points, Exception error) =>
        [RequestFailurePackets.Failure(message), .. States(points),
            ChannelTextPackets.Literal(error.Message == "Insufficient currency balance."
                ? "金币不足，无法重置属性点数。" : "属性点数操作未完成，已恢复当前状态。")];
}
