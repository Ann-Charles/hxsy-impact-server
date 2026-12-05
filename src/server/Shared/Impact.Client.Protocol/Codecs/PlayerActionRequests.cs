namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// Kind is not an item or skill enum here; the remaining names retain message object offsets.
public sealed record PlayerActionRequest(byte Kind, uint Field12, uint Field16, uint Field20, ushort Field24);

public static class PlayerActionRequests
{
    public const ushort ActionMessage = 51826;

    // Writer 0x140387F70: byte, three u32, u16. Accepts the 15-byte body without its message ID.
    public static PlayerActionRequest Parse(PacketReader reader)
    {
        var request = new PlayerActionRequest(reader.Byte(), reader.U32(), reader.U32(), reader.U32(), reader.U16());
        reader.End();
        return request;
    }

    public static PlayerActionRequest Parse(byte[] body) => Parse(new PacketReader(body));
}
