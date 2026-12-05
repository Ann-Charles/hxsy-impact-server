using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class PlayerActionProtocolTests
{
    internal static Task Run()
    {
        // Independent byte fixture from .58 writer 0x140387F70; values are synthetic and asymmetric.
        byte[] body = [0xA5,
            0x44,
            0x33,
            0x22,
            0x11,
            0xD4,
            0xC3,
            0xB2,
            0xA1,
            0x50,
            0x60,
            0x70,
            0x80,
            0xDC,
            0xFE];
        var request = PlayerActionRequests.Parse(body);
        Require(request.Kind == 0xA5 && request.Field12 == 0x11223344 && request.Field16 == 0xA1B2C3D4
            && request.Field20 == 0x80706050 && request.Field24 == 0xFEDC,
            "Player action field widths or offsets differ");
        var reader = new PacketReader(body);
        Require(PlayerActionRequests.Parse(reader) == request && reader.Remaining == 0,
            "Player action reader overload must consume the exact body");
        Require(PlayerActionRequests.ActionMessage == 51826, "Player action message ID differs");

        for (var end = 0; end < body.Length; end++)
            Expect<InvalidDataException>(() => PlayerActionRequests.Parse(body[..end]));
        Expect<InvalidDataException>(() => PlayerActionRequests.Parse([.. body, 0]));

        byte[] observedShape = [4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        Require(PlayerActionRequests.Parse(observedShape) == new PlayerActionRequest(4, 0, 0, 0, 0),
            "Observed blocking action shape must parse without guessed field semantics");
        var settingsShape = (byte[])body.Clone();
        settingsShape[0] = 7;
        Require(PlayerActionRequests.Parse(settingsShape) == (request with { Kind = 7 }),
            "Parsing kind7 must preserve settings context, not apply the kind4 policy");

        // S1978 reader 0x141129850: request u32 and context u32; context0 is not a named error code.
        byte[] failureFixture = [0xBA, 0x07, 0x72, 0xCA, 0, 0, 0, 0, 0, 0];
        var failure = RequestFailurePackets.Failure(PlayerActionRequests.ActionMessage);
        Require(failure.SequenceEqual(failureFixture), "Unsupported action failure fixture differs");
        Require(failure.Length == 10 && BinaryPrimitives.ReadUInt16LittleEndian(failure) == 1978,
            "General failure width or message ID differs");
        var other = RequestFailurePackets.Failure(0x11223344, 0xFEDCBA98);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(other.AsSpan(2)) == 0x11223344
            && BinaryPrimitives.ReadUInt32LittleEndian(other.AsSpan(6)) == 0xFEDCBA98,
            "General failure must preserve independent full-width request and context values");
        return Task.CompletedTask;
    }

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
