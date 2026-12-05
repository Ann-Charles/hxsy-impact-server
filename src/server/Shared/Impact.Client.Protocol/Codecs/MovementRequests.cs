namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// Control bytes and the last two fields retain their wire meaning until their consumers are confirmed.
public sealed record MovementRequest(
    float SourceX,
    float SourceY,
    float TargetX,
    float TargetY,
    byte[] ControlBytes,
    ushort Heading,
    ushort Field26,
    uint Field28);

public static class MovementRequests
{
    public const ushort MoveMessage = 46982;

    // Writer 0x140387B60: four float32, u16-sized bytes, two u16, one u32.
    // Sender 0x14038CFB0 checks finite coordinates before serialization. The body is 26+n bytes.
    public static MovementRequest ParseMove(PacketReader reader)
    {
        var sourceX = ReadFinite(reader);
        var sourceY = ReadFinite(reader);
        var targetX = ReadFinite(reader);
        var targetY = ReadFinite(reader);
        var controlBytes = reader.Raw(reader.U16());
        var heading = reader.U16();
        var field26 = reader.U16();
        var field28 = reader.U32();
        reader.End();
        return new(sourceX, sourceY, targetX, targetY, controlBytes, heading, field26, field28);
    }

    public static MovementRequest ParseMove(byte[] body) => ParseMove(new PacketReader(body));

    private static float ReadFinite(PacketReader reader)
    {
        var value = BitConverter.Int32BitsToSingle(unchecked((int)reader.U32()));
        if (!float.IsFinite(value))
            throw new InvalidDataException("Movement coordinates must be finite.");
        return value;
    }
}
