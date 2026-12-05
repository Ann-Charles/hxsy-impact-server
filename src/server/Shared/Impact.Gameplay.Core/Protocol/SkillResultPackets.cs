namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / game.bin SHA-256
// 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// Encoding only; the caller owns cast validation, damage calculation and authoritative HP commits.
public static class SkillResultPackets
{
    public const ushort Message = 8941;

    // Current presentation masks, not a server hit/critical calculation policy.
    public const uint HitPresentation = 0x1;
    public const uint MissPresentation = 0x8;
    public const uint HighlightedHitPresentation = 0x100;
    public const uint HealingPresentation = 0x200;
    // Current bridge140438860 -> text167 and formatter1404DD490.
    // This is a result presentation bit, independent of C_Spell bit45.
    public const uint BackAttackPresentation = 0x400;

    // Reader 0x14113E100 has target BEFORE source. Bridge 0x140438860 passes object+40
    // to command+12 (source), object+36 to command+16 (target); 0x14052C260 looks up
    // command+16 and passes command+12 to 0x1404D7830. Self-targeted jumps hid this order.
    // The result is consumed as signed int32; neither it nor these presentation flags change HP.
    // Field52 reaches the reaction/animation consumer; the two bytes remain explicit opaque inputs.
    public static byte[] Result(ushort skillId, uint sourceActorId, uint targetActorId, int resultValue,
        uint flags, uint field52, byte field56, byte field57)
    {
        if (skillId == 0) throw new ArgumentOutOfRangeException(nameof(skillId));
        if (sourceActorId == 0) throw new ArgumentOutOfRangeException(nameof(sourceActorId));
        if (targetActorId == 0) throw new ArgumentOutOfRangeException(nameof(targetActorId));
        return new PacketWriter(Message).U16(skillId)
            .U32(targetActorId).U32(sourceActorId).U32(unchecked((uint)resultValue))
            .U32(flags).U32(field52).Byte(field56).Byte(field57).Build();
    }
}
