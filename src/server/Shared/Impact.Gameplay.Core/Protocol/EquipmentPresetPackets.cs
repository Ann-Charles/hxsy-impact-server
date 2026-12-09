using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .63 EquipmentWnd SwitchEquipBtn1..3 (0x140c7ce0e..0x140c7ceb6) -> sender 0x1403ab2c0 -> C59155.
// S36394 (0x8e2a, reader 0x1411506f0 -> handler 0x1404352f0) updates [actor+0xc86] and refreshes EquipmentWnd.
public static class EquipmentPresetPackets
{
    public const ushort SwitchRequestMessage = 59155;
    public const ushort SwitchReplyMessage = 36394;

    public static ushort ReadGroup(PacketReader reader)
    {
        var group = reader.U16();
        reader.End();
        if (!InventoryEquipmentScope.IsCombatEquipmentPage(group))
            throw new InvalidDataException($"equipment-preset/unsupported-group:{group}");
        return group;
    }

    public static byte[] Switched(ushort group) =>
        new PacketWriter(SwitchReplyMessage)
            .U16(0).U16(0).U16(0).U16(0).U16(0).U16(0)
            .Byte(1)
            .U16(group)
            .Build();

    public static byte[] Rejected(ushort currentGroup) =>
        new PacketWriter(SwitchReplyMessage)
            .U16(0).U16(0).U16(0).U16(0).U16(0).U16(0)
            .Byte(0)
            .U16(currentGroup)
            .Build();
}
