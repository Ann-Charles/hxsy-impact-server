using System.Buffers.Binary;

namespace Impact.Server.Protocol;

// Impact .58 SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// C28526: UI 0x1405C9F10 -> 0x1403ABC70 -> writer 0x140389390.
// Slot values are client UI references, not permission to learn or cast a skill.
public sealed record HotbarSlotRequest(ushort Bar, ushort Slot, ulong Value);

public static class HotbarPackets
{
    public const ushort UpdateMessage = 28526;
    public const ushort InitialRequestMessage = 32821;
    public const ushort InitialMessage = 42299;
    public const int BarCount = 4;
    public const int SlotsPerBar = 8;
    public const ulong EmptySlot = ulong.MaxValue;

    public static HotbarSlotRequest ParseUpdate(PacketReader reader)
    {
        var request = new HotbarSlotRequest(reader.U16(), reader.U16(),
            BinaryPrimitives.ReadUInt64LittleEndian(reader.Raw(8)));
        reader.End();
        ValidateSlot(request.Bar, request.Slot);
        return request;
    }

    public static void ValidateSlot(ushort bar, ushort slot)
    {
        if (bar >= BarCount || slot >= SlotsPerBar)
            throw new InvalidDataException("Hotbar slot is outside the current client's four eight-slot bars.");
    }

    // .58 readers 0x141092D60/0x141090590: nested u16-counted u64 vectors.
    public static byte[] Initial(IReadOnlyList<IReadOnlyList<ulong>> bars)
    {
        if (bars.Count != 0 && bars.Count != BarCount)
            throw new InvalidDataException("Invalid hotbar count.");
        var packet = new PacketWriter(InitialMessage).U16(checked((ushort)bars.Count));
        foreach (var bar in bars)
        {
            if (bar.Count != SlotsPerBar) throw new InvalidDataException("Invalid hotbar capacity.");
            packet.U16(SlotsPerBar);
            foreach (var value in bar)
            {
                var bytes = new byte[8];
                BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
                packet.Raw(bytes);
            }
        }
        return packet.Build();
    }
}
