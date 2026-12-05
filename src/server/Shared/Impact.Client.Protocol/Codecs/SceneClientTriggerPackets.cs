namespace Impact.Server.Protocol;

// Current Impact: Zone851/S37838 arms a single own-player u16 token;
// Zone307/C30079 echoes it once mode1 NewCutScene is no longer playing.
public static class SceneClientTriggerPackets
{
    public const ushort RegisterMessage = 37838;
    public const ushort CompleteMessage = 30079;

    public static bool IsCompletion(byte[] frame)
        => frame.Length >= 2 && new PacketReader(frame).U16() == CompleteMessage;

    public static ushort ReadCompletion(byte[] frame)
    {
        var reader = new PacketReader(frame);
        if (reader.U16() != CompleteMessage) throw new InvalidDataException("Not a native client-trigger completion.");
        var token = reader.U16(); reader.End();
        if (token == 0) throw new InvalidDataException("A native client-trigger token must be nonzero.");
        return token;
    }

    public static byte[] Register(ushort token)
    {
        if (token == 0) throw new InvalidDataException("A native client-trigger token must be nonzero.");
        return new PacketWriter(RegisterMessage).U16(token).Build();
    }
}
