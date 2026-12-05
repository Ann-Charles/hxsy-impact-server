using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class MovementProtocolTests
{
    internal static Task Run()
    {
        // Independent offsets from C46982 writer 0x140387B60; body excludes its two-byte message ID.
        const float sourceX = 123.5f, sourceY = -17.25f, targetX = 126.125f, targetY = 2.75f;
        foreach (var control in new byte[][] { [], [0x12, 0x34], [0x01, 0x80, 0xFF] })
        {
            var body = Body(sourceX, sourceY, targetX, targetY, control);
            var request = MovementRequests.ParseMove(body);
            Require(request.SourceX == sourceX && request.SourceY == sourceY
                && request.TargetX == targetX && request.TargetY == targetY, "Movement coordinate offsets differ");
            Require(request.ControlBytes.SequenceEqual(control), "Movement variable control bytes differ");
            Require(request.Heading == 6280 && request.Field26 == 7 && request.Field28 == 0xDEADBEEF,
                "Movement trailing fields differ");

            // S65238 reader 0x1408DA3E0 and bridge 0x140423E80 accept ID/source XY, not target XY.
            var ack = MovementPackets.PositionAcknowledgement(0x10203040, request);
            Require(ack.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(ack) == 65238,
                "Movement acknowledgement width or message ID differs");
            Require(BinaryPrimitives.ReadUInt32LittleEndian(ack.AsSpan(2)) == 0x10203040,
                "Movement acknowledgement actor ID differs");
            Require(ReadFloat(ack, 6) == sourceX && ReadFloat(ack, 10) == sourceY,
                "Movement acknowledgement must retain the request source position");

            // All fixed and variable fields must be present; the packet has no optional trailing bytes.
            for (var end = 0; end < body.Length; end++)
                Expect<InvalidDataException>(() => MovementRequests.ParseMove(body[..end]));
            Expect<InvalidDataException>(() => MovementRequests.ParseMove([.. body, 0]));
            var oversized = (byte[])body.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(oversized.AsSpan(16), ushort.MaxValue);
            Expect<InvalidDataException>(() => MovementRequests.ParseMove(oversized));
        }

        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            for (var offset = 0; offset < 16; offset += 4)
            {
                var body = Body(sourceX, sourceY, targetX, targetY, []);
                WriteFloat(body, offset, value);
                Expect<InvalidDataException>(() => MovementRequests.ParseMove(body));
            }
            Expect<ArgumentOutOfRangeException>(() => MovementPackets.PositionAcknowledgement(1, value, 0));
            Expect<ArgumentOutOfRangeException>(() => MovementPackets.PositionAcknowledgement(1, 0, value));
        }
        Require(MovementRequests.MoveMessage == 46982, "Movement request ID differs");
        return Task.CompletedTask;
    }

    private static byte[] Body(float sourceX, float sourceY, float targetX, float targetY, byte[] control)
    {
        var body = new byte[26 + control.Length];
        WriteFloat(body, 0, sourceX);
        WriteFloat(body, 4, sourceY);
        WriteFloat(body, 8, targetX);
        WriteFloat(body, 12, targetY);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(16), checked((ushort)control.Length));
        control.CopyTo(body, 18);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(18 + control.Length), 6280);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(20 + control.Length), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(22 + control.Length), 0xDEADBEEF);
        return body;
    }

    private static void WriteFloat(byte[] bytes, int offset, float value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), BitConverter.SingleToInt32Bits(value));

    private static float ReadFloat(byte[] bytes, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset)));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
