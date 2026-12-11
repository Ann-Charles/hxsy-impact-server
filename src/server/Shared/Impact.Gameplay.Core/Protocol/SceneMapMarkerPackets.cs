using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact63 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2.
// Reader141155C50, bridge1404200D0, ZoneMap14078FE30/Radar event500.
public static class SceneMapMarkerPackets
{
    public const ushort Message = 25514;
    public static byte[] Set(uint actorId, ushort biologyId, ScenePoint position, bool remove = false)
    {
        if (actorId == 0 || biologyId == 0 || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new InvalidDataException("Map marker requires a real actor, native biology key and finite position.");
        return new PacketWriter(Message).U32(actorId).U16(biologyId).U16(remove ? (ushort)1 : (ushort)0)
            .U32(BitConverter.SingleToUInt32Bits(position.X)).U32(BitConverter.SingleToUInt32Bits(position.Y)).Build();
    }
}
