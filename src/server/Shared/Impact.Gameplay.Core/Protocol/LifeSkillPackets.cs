using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58/.63 S22751 (primary bridge slot640 -> 0x140412fc0 -> 0x1403d0350 -> 0x1404d52e0):
// copies 17 consecutive u32 life-skill/fishing attribute values into PlayerData+0x138..+0x178.
// Without this initialization packet, EquipmentWnd::UpdateFishingInfo reads uninitialized heap memory.
public static class LifeSkillPackets
{
    public const ushort LifeAttributesMessage = 22751;
    public const int LifeAttributeCount = 17;

    // Current .63 S51556: 141154530 reads count:u16, then key:u16,
    // two level words and exp:u64; 14042C5C0 installs PlayerData+1752 and
    // refreshes ProduceRankList. Type3 comes from C_ProduceRank.
    public static byte[] Gathering(GatheringProgress progress) => new PacketWriter(51556).U16(1)
        .U16(3).U16(progress.Level).U16(progress.Level).U32((uint)progress.Experience).U32((uint)(progress.Experience >> 32)).Byte(1).Build();

    public static byte[] ZeroAttributes()
    {
        var writer = new PacketWriter(LifeAttributesMessage);
        for (var i = 0; i < LifeAttributeCount; i++) writer.U32(0);
        return writer.Build();
    }
}
