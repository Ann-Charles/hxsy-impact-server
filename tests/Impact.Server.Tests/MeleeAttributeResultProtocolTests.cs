using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class MeleeAttributeResultProtocolTests
{
    internal static Task Run()
    {
        // Reader-derived fixed fixture; different full-width IDs expose source/target reversal.
        var expected = Convert.FromHexString("58B0" + "010000C0" + "40302010"
            + "00000080" + "CDAB" + "0400"
            + "00000080FFFFFFFF00000000FFFFFF7F" + "78563412");
        var packet = MeleeAttributeResultPackets.Result(0xC0000001, 0x10203040, int.MinValue,
            0xABCD, new[] { int.MinValue, -1, 0, int.MaxValue }, 0x12345678);
        Require(packet.SequenceEqual(expected), "Source, target, signed raw values or flags changed.");
        Require(packet.Length == 22 + 4 * 4, "S45144 packet must be two-byte ID plus body20+4N.");

        var result = MeleeAttributeResultPackets.Parse(expected[2..]);
        Require(result.SourceActorId == 0xC0000001 && result.TargetActorId == 0x10203040
            && result.Field40 == int.MinValue && result.AttributeKey == 0xABCD
            && result.RawValues.SequenceEqual(new[] { int.MinValue, -1, 0, int.MaxValue })
            && result.Flags == 0x12345678, "Fixed independent fixture parsed incorrectly.");

        var values = new int[short.MaxValue];
        values[0] = -11;
        values[^1] = int.MinValue;
        var largest = MeleeAttributeResultPackets.Result(uint.MaxValue, 0, -1000, 0, values, 0x80000000);
        Require(largest.Length == 22 + 4 * short.MaxValue
            && BinaryPrimitives.ReadUInt16LittleEndian(largest.AsSpan(16)) == short.MaxValue
            && BinaryPrimitives.ReadUInt32LittleEndian(largest.AsSpan(largest.Length - 4)) == 0x80000000,
            "Signed-positive maximum count or trailing flags position was lost.");
        var parsedLargest = MeleeAttributeResultPackets.Parse(largest[2..]);
        Require(parsedLargest.RawValues.Count == short.MaxValue && parsedLargest.RawValues[0] == -11
            && parsedLargest.RawValues[^1] == int.MinValue && parsedLargest.TargetActorId == 0,
            "The codec must preserve raw fields without guessing actor eligibility.");

        Expect<ArgumentOutOfRangeException>(() => MeleeAttributeResultPackets.Result(1, 2, 0, 0,
            Array.Empty<int>(), 0));
        Expect<ArgumentOutOfRangeException>(() => MeleeAttributeResultPackets.Result(1, 2, 0, 0,
            new int[short.MaxValue + 1], 0));
        foreach (var count in new ushort[] { 0, 0x8000, 0xFFFF })
        {
            var invalid = expected[2..];
            BinaryPrimitives.WriteUInt16LittleEndian(invalid.AsSpan(14), count);
            Expect<InvalidDataException>(() => MeleeAttributeResultPackets.Parse(invalid));
        }
        // Count mismatch, absent flags, incomplete value and extra bytes must all be isolated failures.
        foreach (var length in Enumerable.Range(0, expected.Length - 2))
            Expect<InvalidDataException>(() => MeleeAttributeResultPackets.Parse(expected.AsSpan(2, length).ToArray()));
        var extra = expected[2..].Concat(new byte[] { 0 }).ToArray();
        Expect<InvalidDataException>(() => MeleeAttributeResultPackets.Parse(extra));
        var mismatch = expected[2..];
        BinaryPrimitives.WriteUInt16LittleEndian(mismatch.AsSpan(14), 3);
        Expect<InvalidDataException>(() => MeleeAttributeResultPackets.Parse(mismatch));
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
