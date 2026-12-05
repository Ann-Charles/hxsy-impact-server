using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class SkillResultProtocolTests
{
    internal static Task Run()
    {
        // Fixed wire fixture: official stream2477 packet4389, skill51502, value165,
        // flags1, Field52=1012, bytes0/1. Replace only the two private instance IDs.
        // This catches the former source/target annotation reversal; no decoder/builder round trip.
        var packet = SkillResultPackets.Result(51502, 0x10203040, 0xC0000001, 165, 1, 1012, 0, 1);
        var expected = Convert.FromHexString("ED22" + "2EC9" + "010000C0" + "40302010"
            + "A5000000" + "01000000" + "F4030000" + "0001");
        Require(packet.SequenceEqual(expected), "Skill result must put the biology target before the player source.");

        // Official packet4730 is the opposite direction (skill58018, value25).
        var incoming = SkillResultPackets.Result(58018, 0xC0000001, 0x10203040, 25, 1, 0, 0, 1);
        Require(incoming.SequenceEqual(Convert.FromHexString("ED22A2E240302010010000C0"
            + "1900000001000000000000000001")),
            "A biology source must remain valid and must not be swapped with the player target.");

        // Official secondary result packet5175 has Field52=201 and final byte0.
        var secondary = SkillResultPackets.Result(51502, 1, 0xFFFFFFFF, 159, 1, 201, 0, 0);
        Require(secondary.Length == 26 && BinaryPrimitives.ReadUInt32LittleEndian(secondary.AsSpan(4)) == uint.MaxValue
            && BinaryPrimitives.ReadUInt32LittleEndian(secondary.AsSpan(8)) == 1
            && BinaryPrimitives.ReadUInt32LittleEndian(secondary.AsSpan(20)) == 201 && secondary[25] == 0,
            "Secondary-result tail or full unsigned biology identity was lost.");
        foreach (var value in new[] { int.MinValue, -1, 0, int.MaxValue })
        {
            var signed = SkillResultPackets.Result(51501, 1, 2, value, 0x80000000, 0, 0xAA, 0xBB);
            Require(BinaryPrimitives.ReadInt32LittleEndian(signed.AsSpan(12)) == value
                && BinaryPrimitives.ReadUInt32LittleEndian(signed.AsSpan(16)) == 0x80000000
                && signed[24] == 0xAA && signed[25] == 0xBB,
                "The codec must preserve signed result bits and explicit, still-opaque fields.");
        }
        // Existing, real-client-validated jump bytes remain exactly the same.
        Require(JumpPackets.SkillResult(0x10203040, 62006).SequenceEqual(Convert.FromHexString(
            "ED2236F240302010403020100000000001000000000000000001")),
            "Shared result encoding changed the existing double-jump reply.");
        Expect<ArgumentOutOfRangeException>(() => SkillResultPackets.Result(0, 1, 2, 1, 1, 0, 0, 1));
        Expect<ArgumentOutOfRangeException>(() => SkillResultPackets.Result(51501, 0, 2, 1, 1, 0, 0, 1));
        Expect<ArgumentOutOfRangeException>(() => SkillResultPackets.Result(51501, 1, 0, 1, 1, 0, 0, 1));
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
