namespace Impact.Server.Protocol;

public sealed record TransportRequest(ushort TargetMapId, byte Mode);

// Impact 18.0.1.63 / SHA-256 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2.
// S14600: reader 0x1411435F0, consumer 0x14040D910, TransportWnd 0x140660AD0 case 0xC7.
// C42954: sender 0x1403901F0, callers 0x140660A80 / 0x140660AD0 / 0x140661AE0.
public static class TransportPackets
{
    public const ushort OpenMessage = 14600;
    public const ushort RequestMessage = 42954;

    public static byte[] Open(IReadOnlyList<ushort> mapIds, uint npcActorId = 0)
    {
        ArgumentNullException.ThrowIfNull(mapIds);
        var writer = new PacketWriter(OpenMessage).U16(checked((ushort)mapIds.Count));
        foreach (var mapId in mapIds) writer.U16(mapId);
        return writer.U32(npcActorId).Build();
    }

    public static TransportRequest Read(PacketReader reader)
    {
        var targetMapId = reader.U16();
        var mode = reader.Byte();
        reader.End();
        return new(targetMapId, mode);
    }
}
