namespace Impact.Server.Protocol;

// Impact .58 S23855: reader141082720 -> handler141168840 -> 140414A20
// forwards literal text to ChannelWnd event1. Channel0 is the existing local
// output choice for legacy callers. Reward/combat logs use PlayerNotificationPackets.
public static class ChannelTextPackets
{
    public const ushort Message = 23855;

    public static byte[] Literal(string text, byte channel = 0)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 1024 || text.Contains('\0')) throw new ArgumentException("Invalid channel text.", nameof(text));
        return new PacketWriter(Message).Byte(channel).String(text).Byte(0).Byte(0).U32(0).Build();
    }
}
