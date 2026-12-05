namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
public static class MovementPackets
{
    public const ushort PositionAcknowledgementMessage = 65238;
    public const ushort PositionResetMessage = 64633;

    // .58 Zone420: reader1408DA3E0 shares the three-DWORD layout with
    // S65238, but consumer140425430 interprets them as float XY and epoch,
    // with no actor ID. It resets the own position controller and writes
    // player+2568, echoed by subsequent C46982 Field28.
    public static byte[] PositionReset(float x, float y, uint epoch)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
            throw new ArgumentOutOfRangeException(nameof(x), "Position reset coordinates must be finite.");
        return new PacketWriter(PositionResetMessage).U32(BitConverter.SingleToUInt32Bits(x))
            .U32(BitConverter.SingleToUInt32Bits(y)).U32(epoch).Build();
    }

    public static uint NextPositionEpoch(uint current) => checked(current + 1);

    // Reader 0x1408DA3E0: u32 actor ID and two float32 coordinates (14 bytes including ID).
    // Bridge 0x140423E80 calls 0x1404E2BE0 and clears the own-player movement pending counter.
    // The observed official acknowledgements confirm the request source position; they do not echo its target.
    public static byte[] PositionAcknowledgement(uint actorId, float sourceX, float sourceY)
    {
        if (!float.IsFinite(sourceX) || !float.IsFinite(sourceY))
            throw new ArgumentOutOfRangeException(nameof(sourceX), "Movement coordinates must be finite.");
        return new PacketWriter(PositionAcknowledgementMessage)
            .U32(actorId)
            .U32(unchecked((uint)BitConverter.SingleToInt32Bits(sourceX)))
            .U32(unchecked((uint)BitConverter.SingleToInt32Bits(sourceY)))
            .Build();
    }

    public static byte[] PositionAcknowledgement(uint actorId, MovementRequest request) =>
        PositionAcknowledgement(actorId, request.SourceX, request.SourceY);
}
