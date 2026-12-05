namespace Impact.Server.Protocol;

// Impact .58, game.bin 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// ChatWnd 1405A0660 -> 1403B2000 -> 1403989C0/140389030: C62137 is one native string.
// S23855 reader141082720 -> handler141168840 -> 140414A20 -> ChannelWnd event1.
public static class GmChatPackets
{
    public const ushort RequestMessage = 62137;
    public const ushort ReplyMessage = ChannelTextPackets.Message;

    // Plain text only: output channel0, log byte0, format byte0 and template index0;
    // therefore the reader consumes no optional argument vector.
    public static byte[] Reply(string text) => ChannelTextPackets.Literal(text);
}
