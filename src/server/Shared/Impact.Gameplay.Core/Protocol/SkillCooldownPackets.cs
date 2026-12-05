namespace Impact.Server.Protocol;

// Impact .58 Zone929, factory1410CE880, reader141129D80.
// Callback141176D60 -> bridge14042DBD0 clears the old entry before
// optionally setting a positive remaining duration. Both vectors are DWORDs;
// each has an outer WORD and the collection's own WORD element count.
public static class SkillCooldownPackets
{
    public const ushort UpdateMessage = 3857;
    public const ushort PartnerUpdateMessage = 3098;
    // Zone647, reader141138AC0 ->141170EE0 ->140436670. Positive
    // partner byte selects namespace3 and the sourcegod toolbar event218.
    // The second byte clears the prior entry before setting its new value.
    public static byte[] PartnerUpdate(ushort skillId, uint remainingTenths)
    {
        if (skillId == 0) throw new ArgumentOutOfRangeException(nameof(skillId));
        return new PacketWriter(PartnerUpdateMessage).U16(skillId).U32(remainingTenths).Byte(1).Byte(1).Build();
    }
    public static byte[] Update(ushort skillId, uint remainingTenths)
    {
        if (skillId == 0) throw new ArgumentOutOfRangeException(nameof(skillId));
        return new PacketWriter(UpdateMessage).U16(1).U16(1).U32(remainingTenths)
            .U16(1).U16(1).U32(skillId).Build();
    }
}
