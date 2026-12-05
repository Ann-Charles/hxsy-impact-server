using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class ActorStateProtocolTests
{
    internal static Task Run()
    {
        // Independent fixture from .58 reader 0x141133270; IDs here are synthetic.
        byte[] expected = [0xDD, 0xF8, 0x40, 0x30, 0x20, 0x10, 0x00, 0x00, 0x00, 0x01, 0x04];
        var unlocked = ActorStatePackets.ControlFlags(0x10203040, 0x01000000);
        Require(unlocked.SequenceEqual(expected), "Actor state wire fixture differs");
        Require(unlocked.Length == 11 && BinaryPrimitives.ReadUInt16LittleEndian(unlocked) == 63709,
            "Actor state width or message ID differs");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(unlocked.AsSpan(2)) == 0x10203040,
            "Actor ID must remain separate from flags");

        var loading = ActorStatePackets.ControlFlags(0xFEDCBA98, 0x01010000, 0x7E);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(loading.AsSpan(2)) == 0xFEDCBA98
            && BinaryPrimitives.ReadUInt32LittleEndian(loading.AsSpan(6)) == 0x01010000
            && loading[10] == 0x7E, "Actor state must preserve all flag bits and the independent byte");
        Require((BinaryPrimitives.ReadUInt32LittleEndian(unlocked.AsSpan(6)) & 0x10000) == 0,
            "The observed post-load state must clear the input-blocking flag");
        Require((BinaryPrimitives.ReadUInt32LittleEndian(loading.AsSpan(6)) & 0x10000) != 0,
            "The codec must not silently clear loading flags");

        // Independent .58 property-delta fixture: property 0 is current HP, and the value is additive.
        // A HUD refresh must send zero, rather than adding the profile's existing HP a second time.
        byte[] refreshExpected = [0xEE, 0xD1, 0x40, 0x30, 0x20, 0x10, 0, 0, 0, 0, 0, 0];
        var refresh = ActorStatePackets.RefreshOwnDisplay(0x10203040);
        Require(refresh.SequenceEqual(refreshExpected), "HUD refresh must preserve actor ID and use a zero HP delta");
        byte[] hpExpected = [0xEE, 0xD1, 0x40, 0x30, 0x20, 0x10, 0, 0, 50, 0, 0, 0];
        Require(ActorStatePackets.CurrentHpDelta(0x10203040, 50).SequenceEqual(hpExpected),
            "Recovery must send the committed HP increase rather than the new absolute HP");
        Require(BinaryPrimitives.ReadInt32LittleEndian(ActorStatePackets.CurrentHpDelta(1, -11).AsSpan(8)) == -11,
            "The signed native HP delta lost its negative bit pattern");
        // Independent current reader/float-consumer fixture: 4 units/sec -> float400.
        byte[] speedExpected = [0x67, 0xDF, 0x01, 0, 0, 0xC0, 0x02, 0, 0, 0, 0xC8, 0x43, 0];
        Require(ActorStatePackets.MovementSpeed(0xC0000001, 4).SequenceEqual(speedExpected),
            "Absolute movement speed used an old property key, integer payload or wrong multiplier.");
        var stopped = ActorStatePackets.MovementSpeed(1, 0);
        Require(stopped.Length == 13 && BinaryPrimitives.ReadUInt32LittleEndian(stopped.AsSpan(8)) == 0,
            "Absolute zero speed is a valid current float value.");
        foreach (var badSpeed in new[] { float.NaN, float.PositiveInfinity, -1f, float.MaxValue })
        {
            try { ActorStatePackets.MovementSpeed(1, badSpeed); throw new InvalidOperationException("Invalid speed was accepted."); }
            catch (ArgumentOutOfRangeException) { }
        }
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
