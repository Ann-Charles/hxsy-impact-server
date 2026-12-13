namespace Impact.Server.Protocol;

// Impact .58 Zone ordinal123: sender1403A55D0, getter140382B38.
// This transport is also used by other UIs; membership does not grant a quest.
public sealed record QuestTransportRequest(ushort MissionId, ushort TargetKind, ushort TargetId,
    ushort Context1, ushort Context2, uint Option1, uint Option2);

public static class QuestTransportPackets
{
    public const ushort RequestMessage = 44970;

    public static QuestTransportRequest Read(PacketReader reader)
    {
        var request = new QuestTransportRequest(reader.U16(), reader.U16(), reader.U16(),
            reader.U16(), reader.U16(), reader.U32(), reader.U32());
        reader.End();
        var mission = request.MissionId != 0 && request.TargetId != 0 && request.TargetKind <= 2
            && request.Context1 == 0 && request.Context2 == 0 && request.Option1 == 0 && request.Option2 == 0;
        // .63 Map path confirmation140794370 -> sender1403A6230:
        // mission0, life type, biology ID, mode2, node ID, float XY hints.
        var mapPath = request.MissionId == 0 && request.TargetId != 0 && request.TargetKind <= 1
            && request.Context1 == 2 && request.Context2 != 0
            && float.IsFinite(BitConverter.UInt32BitsToSingle(request.Option1))
            && float.IsFinite(BitConverter.UInt32BitsToSingle(request.Option2));
        if (!mission && !mapPath)
            throw new InvalidDataException("传送石目的地类型尚未接通，请使用任务目标或地图上的NPC、怪物寻路目标。");
        return request;
    }
}
