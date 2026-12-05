namespace Impact.Server.Protocol;

// Impact .58 game.bin SHA 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// Secondary bridge +1072, not the unrelated primary bridge's same slot.
public static class ActorAttributePackets
{
    public const ushort OverrideMessage = 36517;
    public const ushort NoOverride = ushort.MaxValue;

    // Reader 14112A4B0: actor u32, override WORD. 14042A820 writes
    // ActorData+848; FFFF restores template selection, never physical zero.
    // This only encodes a previously qualified committed state. It does not
    // execute macro2164 or choose an overlap/rollback policy for its caller.
    public static byte[] SetOverride(uint actorId, ushort nativeAttribute)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (nativeAttribute > 6 && nativeAttribute != NoOverride)
            throw new ArgumentOutOfRangeException(nameof(nativeAttribute));
        return new PacketWriter(OverrideMessage).U32(actorId).U16(nativeAttribute).Build();
    }
}
