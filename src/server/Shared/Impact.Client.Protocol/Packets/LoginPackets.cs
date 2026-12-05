namespace Impact.Server.Protocol;

public static class LoginPackets
{
    // Current Impact .58 layouts, shared with the legacy compatibility adapter.
    public static byte[] Ready() => new PacketWriter(3).U32(0x40E33333).Build();
    public static byte[] WorldTicket(byte[] token)
    {
        if (token.Length != 22) throw new InvalidDataException("The current native World ticket is exactly 22 bytes.");
        return new PacketWriter(6).Raw(token).Build();
    }
    // .58 0x14108F4C0 / 0x140453410: one world record, last-world ID and flag.
    public static byte[] WorldList(ushort port, string host = "127.0.0.1") => new PacketWriter(5).U16(1)
        .U16(1).String("Local Impact").U32(0).String(host).U16(port).U32(0)
        .U16(0).U16(1).U16(1).U16(1).U16(1).U16(0).U16(0)
        .U16(1).Byte(0).Build();
}
