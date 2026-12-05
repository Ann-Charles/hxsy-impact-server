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
        if (request.MissionId == 0 || request.TargetId == 0 || request.TargetKind != 0
            || request.Context1 != 0 || request.Context2 != 0 || request.Option1 != 0 || request.Option2 != 0)
            throw new InvalidDataException("Quest transport requires a qualified NPC target; other shared request modes are unavailable.");
        return request;
    }
}
