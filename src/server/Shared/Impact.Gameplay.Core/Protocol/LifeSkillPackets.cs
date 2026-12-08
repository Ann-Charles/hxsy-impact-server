namespace Impact.Server.Protocol;

// Impact .58/.63 S22751 (primary bridge slot640 -> 0x140412fc0 -> 0x1403d0350 -> 0x1404d52e0):
// copies 17 consecutive u32 life-skill/fishing attribute values into PlayerData+0x138..+0x178.
// Without this initialization packet, EquipmentWnd::UpdateFishingInfo reads uninitialized heap memory.
public static class LifeSkillPackets
{
    public const ushort LifeAttributesMessage = 22751;
    public const int LifeAttributeCount = 17;

    public static byte[] ZeroAttributes()
    {
        var writer = new PacketWriter(LifeAttributesMessage);
        for (var i = 0; i < LifeAttributeCount; i++) writer.U32(0);
        return writer.Build();
    }
}
