namespace Impact.Server.Protocol;

public readonly record struct SessionExitRequest(uint Field8, byte Operation, uint Field16)
{
    public bool IsCharacterMenuExit => Operation == 1 && Field16 == uint.MaxValue;
}

public static class SessionExitRequests
{
    public const ushort RequestMessage = 25499;
    public const ushort CancelMessage = 45423;
    public const ushort ConfirmMessage = 80;

    public static bool IsLifecycleMessage(ushort message) =>
        message is RequestMessage or CancelMessage or ConfirmMessage;

    // .58 0x14038FBC0 / 0x1403885E8: a normalized boolean is written as u16.
    // LogoutWnd mode0 is the character menu; mode1 belongs to channel switching.
    public static bool ParseConfirmation(PacketReader reader)
    {
        var channelChange = reader.U16();
        reader.End();
        if (channelChange > 1)
            throw new InvalidDataException("The exit confirmation boolean must be zero or one.");
        return channelChange != 0;
    }

    // Impact .58 writer 0x140388620: u32, byte, u32. Both OptionMenuUI actions
    // send (selfData+152, 1, FFFFFFFF); a client-local flag selects the next page.
    // Operation2 is channel selection and requires a separate transition chain.
    public static SessionExitRequest Parse(PacketReader reader)
    {
        var request = new SessionExitRequest(reader.U32(), reader.Byte(), reader.U32());
        reader.End();
        return request;
    }

    public static SessionExitRequest Parse(byte[] body) => Parse(new PacketReader(body));
}
