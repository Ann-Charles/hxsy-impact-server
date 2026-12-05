using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class BuffProtocolTests
{
    public static Task Run()
    {
        Require(BuffPackets.AddMessage == 17501 && BuffPackets.RemoveMessage == 28356,
            "Native ordinary buff IDs changed.");
        // Independent .58 reader fixture: synthetic actor/source, genuine effect ID35001,
        // finite 10 seconds. No official actor identity or payload is retained here.
        byte[] add = [
            0x5D,
            0x44,
            0x44,
            0x33,
            0x22,
            0x11,
            0xB9,
            0x88,
            0,
            0,
            0x64,
            0,
            0,
            0,
            0xFE,
            1,
            0,
            0,
            0,
            0,
            0,
            1,
            0,
            0xFF,
            0xFF,
            0xDD,
            0xCC,
            0xBB,
            0xAA,
            0,
            0,
            0,
            0,
            0
        ];
        Require(BuffPackets.AddOrRefresh(0x11223344, 35001, 10000, 0xAABBCCDD, 0xFE)
            .SequenceEqual(add), "Add/refresh body order differs from141130260.");
        Require(add.Length == 34, "Absent optional buff field must produce exactly34 bytes including ID.");
        var reader = new PacketReader(add);
        Require(reader.U16() == 17501 && reader.U32() == 0x11223344 && reader.U32() == 35001
            && reader.U32() == 100 && reader.Byte() == 0xFE && reader.U16() == 1 && reader.U32() == 0
            && reader.U16() == 1 && reader.U16() == ushort.MaxValue && reader.U32() == 0xAABBCCDD
            && reader.U32() == 0 && reader.Byte() == 0, "Add/refresh fields shifted or lost defaults.");
        reader.End();

        byte[] remove = [
            0xC4,
            0x6E,
            0x44,
            0x33,
            0x22,
            0x11,
            0xB9,
            0x88,
            0,
            0,
            0xFF,
            0,
            0,
            0,
            0,
            0xDD,
            0xCC,
            0xBB,
            0xAA,
            0,
            0,
            0,
            0
        ];
        Require(BuffPackets.Remove(0x11223344, 35001, 0xAABBCCDD, 0xFF).SequenceEqual(remove),
            "Remove must preserve group/source/flags order from141130390.");
        Require(remove.Length == 23, "Remove body must produce exactly23 bytes including ID.");
        var removed = new PacketReader(remove);
        Require(removed.U16() == 28356 && removed.U32() == 0x11223344 && removed.U32() == 35001
            && removed.Byte() == 0xFF && removed.U32() == 0 && removed.U32() == 0xAABBCCDD
            && removed.U32() == 0, "Native remove did not match the added source key.");
        removed.End();

        var removal = BuffPackets.RemoveWithPresentationRefresh(0x11223344, 35001, 0xAABBCCDD, 0xFF);
        byte[] reset = [0xB0, 0x6E, 0x44, 0x33, 0x22, 0x11, 0xB9, 0x88, 0, 0, 0xFF, 0, 0, 0, 0];
        Require(removal.Count == 2 && removal[0].SequenceEqual(remove) && removal[1].SequenceEqual(reset),
            "The native empty-window refresh must follow the unchanged source-aware removal.");
        var resetReader = new PacketReader(removal[1]);
        Require(resetReader.U16() == 28336 && resetReader.U32() == 0x11223344
            && resetReader.U32() == 35001 && resetReader.Byte() == 0xFF && resetReader.U32() == 0,
            "S28336 fields differ from the independent native reader141130330.");
        resetReader.End();
        // A refresh is another add with the same effect/source; it does not create a second ID.
        var refresh = BuffPackets.AddOrRefresh(0x11223344, 35001, 7901, 0xAABBCCDD, 0);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(refresh.AsSpan(6)) == 35001
            && BinaryPrimitives.ReadUInt32LittleEndian(refresh.AsSpan(10)) == 80
            && refresh[14] == 0 && BinaryPrimitives.ReadUInt32LittleEndian(refresh.AsSpan(25)) == 0xAABBCCDD,
            "Refresh changed its key, lost byte-counter wrap, or rounded time down.");
        Require(BuffPackets.DurationTicks(1) == 1 && BuffPackets.DurationTicks(99) == 1
            && BuffPackets.DurationTicks(100) == 1 && BuffPackets.DurationTicks(101) == 2
            && BuffPackets.DurationTicks(BuffPackets.MaximumRemainingMilliseconds) == int.MaxValue,
            "Finite buff time boundary conversion is incorrect.");
        var maximum = BuffPackets.AddOrRefresh(1, 35001, BuffPackets.MaximumRemainingMilliseconds, 1);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(maximum.AsSpan(10)) == int.MaxValue,
            "Largest finite duration was narrowed into a native sentinel.");
        foreach (var invalid in new long[] { 0, -1, BuffPackets.MaximumRemainingMilliseconds + 1, (long)uint.MaxValue * 100, long.MaxValue })
            Expect<ArgumentOutOfRangeException>(() => BuffPackets.AddOrRefresh(1, 35001, invalid, 1));
        Expect<ArgumentOutOfRangeException>(() => BuffPackets.AddOrRefresh(0, 35001, 100, 0));
        Expect<ArgumentOutOfRangeException>(() => BuffPackets.AddOrRefresh(1, 0, 100, 1));
        Expect<ArgumentOutOfRangeException>(() => BuffPackets.Remove(1, uint.MaxValue, 1));
        // Actor IDs and source discriminators preserve their entire unsigned wire domain.
        Require(BuffPackets.Remove(uint.MaxValue, 35001, uint.MaxValue).Length == 23,
            "Negative-domain actor or source identity was incorrectly narrowed.");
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
