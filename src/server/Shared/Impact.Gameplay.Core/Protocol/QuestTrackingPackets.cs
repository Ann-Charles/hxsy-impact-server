using Impact.Server.Domain.Quests;

namespace Impact.Server.Protocol;

public static class QuestTrackingPackets
{
    public const ushort UpdateMessage = 63028;

    // .58 sender1403ACE70 -> writer140388C30: u32 count, (u32 ID,u8 type).
    public static IReadOnlyList<QuestTrackingSlot> ReadUpdate(PacketReader reader)
    {
        var count = reader.U32();
        if (count > QuestTracking.MaximumSlots) throw new InvalidDataException("Quest tracking exceeds ten slots.");
        var slots = new QuestTrackingSlot[count];
        for (var index = 0; index < slots.Length; index++) slots[index] = new(reader.U32(), reader.Byte());
        reader.End();
        return QuestTracking.Freeze(slots);
    }
}
