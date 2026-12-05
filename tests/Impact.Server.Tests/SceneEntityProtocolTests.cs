using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static class SceneEntityProtocolTests
{
    public static Task Run()
    {
        // Independent fixed order from .58 reader 0x14046A770, with optional HP bits 0/1.
        var packet = SceneEntityPackets.Spawn(0xC0000001, 40325, 12.5f, -3.25f, 25020);
        Require(packet.Length == 83, "Minimal biology spawn width differs from its optional mask");
        var reader = new PacketReader(packet);
        Require(reader.U16() == 36124 && reader.U32() == 0xC0000001 && reader.U16() == 40325,
            "Instance and biology definition IDs were mixed or narrowed");
        Require(reader.Byte() == 0 && reader.U32() == BitConverter.SingleToUInt32Bits(12.5f)
            && reader.U32() == BitConverter.SingleToUInt32Bits(-3.25f) && reader.U32() == 0,
            "Biology XY or neutral height-offset fields differ");
        reader.U32();
        Require(reader.U32() == BitConverter.SingleToUInt32Bits(2) && reader.Byte() == 10,
            "Local movement factors were zeroed");
        Require(reader.U32() == 0 && reader.String() == "" && reader.U16() == 1
            && reader.U32() == 25020 && reader.U32() == BitConverter.SingleToUInt32Bits(1),
            "Model identity, scale or level fields differ");
        reader.U32(); reader.Raw(8); reader.Raw(8);
        Require(reader.U32() == 0xFFFFFF, "The biology model color was blackened by a zero baseline");
        Require(reader.U16() == 0 && reader.Raw(3).SequenceEqual(new byte[] { 3, 0, 0 })
            && reader.U32() == 1 && reader.U32() == 1,
            "Empty map or optional HP mask shifted the spawn record");
        reader.End();
        var alternate = SceneEntityPackets.Spawn(0x40000001, 10045, 0, 0, 129010,
            level: 3, currentHp: 7, maxHp: 10, actorFlags: 0x1234, modelScale: 1.5f,
            heading: 1.25f, heightOffset: .5f);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(alternate.AsSpan(30)) == 0x1234,
            "Actor flags do not occupy the confirmed fixed offset");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(alternate.AsSpan(17)) == BitConverter.SingleToUInt32Bits(.5f)
            && BinaryPrimitives.ReadUInt32LittleEndian(alternate.AsSpan(21)) == BitConverter.SingleToUInt32Bits(1.25f),
            "Height offset and the native heading setter were mixed");
        var enemy = SceneEntityPackets.Spawn(0xC0000002, 40325, 1, 2, 25020,
            currentHp: 7, maxHp: 10, interactionType: 5, interactionFlags: 0x80000003);
        Require(enemy.Length == 91 && enemy.AsSpan(72, 3).SequenceEqual(new byte[] { 0x93, 0, 0 })
            && BinaryPrimitives.ReadUInt32LittleEndian(enemy.AsSpan(75)) == 7
            && BinaryPrimitives.ReadUInt32LittleEndian(enemy.AsSpan(79)) == 10
            && BinaryPrimitives.ReadUInt32LittleEndian(enemy.AsSpan(83)) == 5
            && BinaryPrimitives.ReadUInt32LittleEndian(enemy.AsSpan(87)) == 0x80000003,
            "Interaction fields did not follow HP in the independent spawn reader's bit order");
        var npc = SceneEntityPackets.Spawn(0xC0000003, 15791, 1, 2, 129010,
            interactionType: 3, interactionFlags: 0x80000002);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(npc.AsSpan(83)) == 3
            && (BinaryPrimitives.ReadUInt32LittleEndian(npc.AsSpan(87)) & 1) == 0,
            "NPC interaction data enabled the attackable bit");
        var owned = SceneEntityPackets.Spawn(0xC0000004, 40325, 1, 2, 25020,
            currentHp: 7, maxHp: 10, interactionType: 4, masterActorId: 0x40000001);
        Require(owned.Length == 91 && owned.AsSpan(72, 3).SequenceEqual(new byte[] { 0x33, 0, 0 })
            && BinaryPrimitives.ReadUInt32LittleEndian(owned.AsSpan(87)) == 0x40000001,
            "An ordinary owned summon must publish its actor master at object104, not the template lookup field168");
        var referenced = SceneEntityPackets.Spawn(0xC0000004, 40325, 1, 2, 25020,
            currentHp: 7, maxHp: 10, interactionType: 4, masterActorId: 0x40000001, templateReferenceId: 15791);
        Require(referenced.Length == 95 && referenced.AsSpan(72, 3).SequenceEqual(new byte[] { 0x33, 1, 0 })
            && BinaryPrimitives.ReadUInt32LittleEndian(referenced.AsSpan(87)) == 0x40000001
            && BinaryPrimitives.ReadUInt32LittleEndian(referenced.AsSpan(91)) == 15791,
            "The actor master and C_Biology reference must remain independent values in current reader order");
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(0, 1, 0, 0, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(1, 0, 0, 0, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(1, 1, 0, 0, 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(1, 1, float.NaN, 0, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(1, 1, 0, 0, 1, modelScale: 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Spawn(1, 1, 0, 0, 1, currentHp: 2, maxHp: 1));
        VerifyMovementAndRemoval();
        VerifyNativeStop();
        return Task.CompletedTask;
    }

    private static void VerifyMovementAndRemoval()
    {
        var remove = new PacketReader(SceneEntityPackets.Remove(0xC0000001));
        Require(remove.U16() == 34024 && remove.U32() == 0xC0000001, "Biology removal lost the runtime identity");
        remove.End();
        var packet = SceneEntityPackets.Move(0xC0000001, 12.5f, 30, 14, 30);
        Require(packet.Length == 38, "Target-bearing compressed movement width differs");
        var move = new PacketReader(packet);
        Require(move.U16() == 44113 && move.U32() == 0xC0000001
            && move.U16() == 200 && move.U16() == 480 && move.U16() == 7,
            "Movement did not preserve the biology ID, 1/16 coordinates and ordinary mode");
        var packedHeading = move.U16();
        var heading = (float)BitConverter.UInt16BitsToHalf((ushort)(packedHeading & 0xFFFE));
        Require((packedHeading & 1) != 0 && Math.Abs(heading - 4.712389f) < .02f
            && move.U16() == 224 && move.U16() == 480, "Movement target bit or heading decode differs");
        Require(move.U32() == 0 && move.U32() == 100 && move.U32() == uint.MaxValue
            && move.U32() == uint.MaxValue && move.U32() == 0, "Ordinary movement trailing tuple differs");
        move.End();
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Move(1, -1, 0, 1, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Move(1, 0, 0, 4096, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Move(1, 0, 0, float.NaN, 1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Remove(0));
    }

    private static void VerifyNativeStop()
    {
        // Independent .58 S44113 reader: no target bit gives a 32-byte body;
        // biology mode101 cancels model/queued motion before applying source XY.
        var packet = SceneEntityPackets.Stop(0xC0000001, 12.5625f, 30);
        Require(packet.Length == 34, "Native stop added a target pair or changed its fixed body width");
        var stop = new PacketReader(packet);
        Require(stop.U16() == 44113 && stop.U32() == 0xC0000001
            && stop.U16() == 201 && stop.U16() == 480
            && stop.U16() == 101 && stop.U16() == 0,
            "Native stop lost its actor, 1/16 source XY, mode101 or clear target/heading bits");
        Require(stop.U32() == 0 && stop.U32() == 0 && stop.U32() == 0
            && stop.U32() == 0 && stop.U32() == 0,
            "Native stop carried ordinary movement opaque fields or enabled an effect");
        stop.End();

        var boundary = SceneEntityPackets.Stop(uint.MaxValue, 0, ushort.MaxValue / 16f);
        Require(boundary.Length == 34 && BinaryPrimitives.ReadUInt32LittleEndian(boundary.AsSpan(2)) == uint.MaxValue
            && BinaryPrimitives.ReadUInt16LittleEndian(boundary.AsSpan(6)) == 0
            && BinaryPrimitives.ReadUInt16LittleEndian(boundary.AsSpan(8)) == ushort.MaxValue,
            "Native stop narrowed the unsigned runtime ID or rejected an exact coordinate boundary");
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(0, 0, 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, -1, 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, 0, -1));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, 4096, 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, 0, 4096));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, float.NaN, 0));
        Expect<ArgumentOutOfRangeException>(() => SceneEntityPackets.Stop(1, 0, float.PositiveInfinity));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
