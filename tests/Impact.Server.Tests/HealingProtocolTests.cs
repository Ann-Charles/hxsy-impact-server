using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class HealingProtocolTests
{
    internal static Task Run()
    {
        // Independent .58 reader 0x141136600 fixture; all actor IDs here are synthetic.
        byte[] expected =
        [
            0xDB,
            0x00,
            0x00,
            0x00,
            0x00,
            0x00,
            0x40,
            0x30,
            0x20,
            0x10,
            0x32,
            0x00,
            0x00,
            0x00,
            0x00,
            0x82,
            0xFF,
            0xFF,
            0x00,
            0x00
        ];
        var recovery = HealingPackets.HpRecovery(0x10203040, 50);
        Require(recovery.SequenceEqual(expected), "Native HP recovery presentation fixture differs");
        Require(recovery.Length == 20 && BinaryPrimitives.ReadUInt16LittleEndian(recovery) == 219,
            "Recovery presentation width or message ID differs");

        var reader = new PacketReader(recovery[2..]);
        Require(reader.U32() == 0 && reader.U32() == 0x10203040,
            "Recovery must omit the attacker and preserve the target actor");
        Require(reader.U32() == 50 && reader.U16() == 0x8200,
            "Recovery must use the committed positive amount and the native healing flag");
        Require(reader.U16() == ushort.MaxValue && reader.U16() == 0,
            "Recovery must select the direct result branch without an action animation");
        reader.End();
        // Independent current bridge fixture: movsx r9d,cx at 0x140423660.
        var nativeFlags = unchecked((uint)(int)(short)BinaryPrimitives.ReadUInt16LittleEndian(recovery.AsSpan(14)));
        Require((nativeFlags & 0x80000000) != 0 && (nativeFlags & 0x200) != 0
            && (nativeFlags & 0x808) == 0,
            "Recovery must suppress default hit FX, retain green style and avoid reaction selectors");

        // HP mutation and numeric presentation are distinct native messages.
        var delta = ActorStatePackets.CurrentHpDelta(0x10203040, 50);
        Require(delta.Length == 12 && BinaryPrimitives.ReadInt32LittleEndian(delta.AsSpan(8)) == 50,
            "The separate native HP update must carry the same committed increase");
        var largest = HealingPackets.HpRecovery(uint.MaxValue, int.MaxValue);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(largest.AsSpan(2)) == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(largest.AsSpan(6)) == uint.MaxValue
            && BinaryPrimitives.ReadInt32LittleEndian(largest.AsSpan(10)) == int.MaxValue,
            "The codec must preserve unsigned actor IDs and the largest positive signed amount");
        RequireThrows(() => HealingPackets.HpRecovery(0, 1));
        RequireThrows(() => HealingPackets.HpRecovery(1, 0));
        RequireThrows(() => HealingPackets.HpRecovery(1, (uint)int.MaxValue + 1));
        var heal = new SceneHealthChange(2, 95, 100, 100, 0, 5, 1, null);
        var packets = EffectDamagePackets.CommittedHealth(1, 2, heal, new(35001, 0, 0));
        Require(packets.Count == 2
            && BinaryPrimitives.ReadUInt16LittleEndian(packets[0]) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadInt32LittleEndian(packets[0].AsSpan(8)) == 5,
            "Buff healing must update HP exactly once with the capped committed amount");
        Require(packets[1].SequenceEqual(HealingPackets.HpRecovery(2, 5))
            && packets.All(p => BinaryPrimitives.ReadUInt16LittleEndian(p) != MeleeAttributeResultPackets.Message),
            "Buff healing entered the native hit reaction / damage chat chain");
        try
        {
            EffectDamagePackets.CommittedHp(1, 2, heal, new(35001, 0, 0));
            throw new InvalidOperationException("The damage-only result accepted healing");
        }
        catch (ArgumentException) { }
        var damage = new SceneHealthChange(2, 100, 95, 100, 5, 0, 2, null);
        var hit = EffectDamagePackets.CommittedHealth(1, 2, damage, new(51505, 0, 0));
        Require(hit.Count == 1 && BinaryPrimitives.ReadUInt16LittleEndian(hit[0]) == MeleeAttributeResultPackets.Message,
            "Actual periodic damage lost its native result path");
        return Task.CompletedTask;
    }

    private static void RequireThrows(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }
        throw new InvalidOperationException("Invalid recovery presentation was accepted");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
