using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58: UI140C6F050 -> 1403A7950 -> writer140388280; reset1403A7850.
// S59686 reader141138950 -> dispatcher141173D10 -> primary+1640/140418020.
public static class PlayerStatPointPackets
{
    public const ushort AllocateRequest = 2180;
    public const ushort ResetRequest = 49976;
    public const ushort StateMessage = 59686;

    public static (byte Side, byte First, byte Second, byte Third) ReadAllocation(PacketReader reader)
    {
        var result = (reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte());
        reader.End();
        if (result.Item1 > 1) throw new InvalidDataException("stat-points-invalid-side");
        return result;
    }

    public static byte ReadReset(PacketReader reader)
    {
        var side = reader.Byte();
        reader.End();
        if (side > 1) throw new InvalidDataException("stat-points-invalid-side");
        return side;
    }

    public static byte[] State(PlayerStatPoints points, byte side)
    {
        points.Validate();
        if (side > 1) throw new ArgumentOutOfRangeException(nameof(side));
        var packet = new PacketWriter(StateMessage).Byte(side);
        if (side == 0) packet.U16(points.Damage).U16(points.Critical).U16(points.Speed).U16(checked((ushort)points.AttackRemaining));
        else packet.U16(points.Hp).U16(points.Defence).U16(points.Dodge).U16(checked((ushort)points.DefenceRemaining));
        return packet.Build();
    }
}
