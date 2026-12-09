using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class WeaponClassPackets
{
    // Current float absolute setter -> self integer setter1403D8610:
    // key1046 writes PlayerData+2192. Qualified current reward bits0..5 are exact f32 integers.
    public static byte[] Qualification(uint actorId, uint flags)
    {
        if (actorId == 0 || flags > 0xFFFFFF) throw new InvalidDataException("Class qualification flags are not exactly representable by the current absolute channel.");
        return new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actorId).U16(1046)
            .U32(BitConverter.SingleToUInt32Bits(flags)).Byte(0).Build();
    }
    public const ushort ChangedMessage = 65017;
    public const ushort OpenSelectionMessage = 51692;

    // Current Zone ordinal756, factory1410E5200 -> reader141022BE0: one u16.
    // Consumer1404109D0 mode2 opens SetWeaponWnd event1056 with secondary index1;
    // mode3 emits UI event 0x3f4 (EquipmentWnd::UpdateEquipScore 0x140c8c0d0 in .63).
    public static byte[] OpenSecondarySelection() => new PacketWriter(OpenSelectionMessage).U16(2).Build();
    public static byte[] RefreshEquipmentWindow() => new PacketWriter(OpenSelectionMessage).U16(3).Build();

    // .58 14112B950 reads mode, actor, class index, class mask, then u16/u32 map.
    // 141173D40 -> 14041E210 mode0 stores index1 at PlayerData+1964 and refreshes skill/equipment UI.
    public static byte[] SecondaryChanged(uint actorId, uint primary, uint secondary)
    {
        CharacterClassRules.ValidateSecondary(primary, secondary);
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        return new PacketWriter(ChangedMessage).U16(0).U32(actorId).U16(1).U32(secondary).U16(0).Build();
    }

    public static byte[] Changed(uint actorId, ushort index, uint primary, uint secondary)
    {
        CharacterClassRules.ValidateSecondary(primary, secondary);
        if (actorId == 0 || index > 1) throw new ArgumentOutOfRangeException(nameof(index));
        return new PacketWriter(ChangedMessage).U16(0).U32(actorId).U16(index)
            .U32(index == 0 ? primary : secondary).U16(0).Build();
    }

    public static byte[] Swapped(uint actorId, uint primary, uint secondary)
    {
        CharacterClassRules.ValidateSecondary(primary, secondary);
        if (actorId == 0 || secondary == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        return new PacketWriter(ChangedMessage).U16(1).U32(actorId).U16(0).U32(0)
            .U16(2).U16(0).U32(primary).U16(1).U32(secondary).Build();
    }
}
