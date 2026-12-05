namespace Impact.Server.Protocol;

// Impact .58 factories1410F6F70/1410F7090; readers1411439D0/14112B7C0;
// dispatch14116F570/14116F590 -> current item casting bar/inventory consumers.
public static class ItemCastPackets
{
    public static byte[] Start(uint actor, uint item, ushort tenths, ushort group, ushort slot)
        => new PacketWriter(34132).U32(actor).U32(item).U32(tenths).U32(0).U16(group).U16(slot).Build();
    public static byte[] End(uint actor, uint item)
        => new PacketWriter(50777).U32(actor).U32(item).Byte(0).Build();
}
