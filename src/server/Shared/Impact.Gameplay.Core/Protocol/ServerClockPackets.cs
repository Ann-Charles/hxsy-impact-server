namespace Impact.Server.Protocol;

public static class ServerClockPackets
{
    // World23125 reader141194420: four DWORDs + byte; dispatch14119B630
    // -> bridge+144/140419850 -> clock1403B47C0, local offset1403B4060.
    // The third DWORD is opaque. Local policy keeps it zero, local time equal
    // to UTC and weather reset false. No Zone message with this ID is inferred.
    public const ushort Message = 23125;
    public static byte[] Synchronize(DateTimeOffset now)
    {
        var milliseconds = now.ToUnixTimeMilliseconds();
        if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(now));
        var seconds = checked((uint)(milliseconds / 1000));
        return new PacketWriter(Message).U32(seconds).U32(checked((uint)(milliseconds % 1000 * 1000)))
            .U32(0).U32(seconds).Byte(0).Build();
    }
}
