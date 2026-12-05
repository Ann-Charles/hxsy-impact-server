namespace Impact.Server.Protocol;

public static class ZonePackets
{
    public const ushort LoginMessage = 56142;

    // .58 MCP 0x14108F780 / 0x141087F50; captured ticket forwarded verbatim by the client.
    public static byte[] Redirect(byte[] ticket)
    {
        if (ticket.Length != 22)
            throw new ArgumentException("Zone redirect requires a 22-byte ticket.", nameof(ticket));
        return new PacketWriter(56472).Raw(ticket).Build();
    }

    // .58 Zone factory 0x1410DD850 defaults the DWORD to float 1.0.
    // Zone handler 0x141168990 sends empty C->S 43672; World uses a different class with the same ID.
    public static byte[] AuthenticationReady() => new PacketWriter(12767).U32(0x3F800000).Build();

    // .58 reader 0x1411368E0: u16, byte, byte. Handler 0x14116F0B0 invokes MigrationDone.
    // These scalars are local policy. Bridge 0x14040EC40 reads the two bytes for an optional SDK branch;
    // zero both bytes to leave it inactive while completing the scene migration.
    // Only send after the selected player's data and the client's scene-ready request.
    public static byte[] MigrationDone() => new PacketWriter(55735).U16(1).Byte(0).Byte(0).Build();
}
