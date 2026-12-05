using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class JumpPackets
{
    public const ushort AirMotionMessage = 47983;
    public const ushort SkillStartMessage = 40994;
    public const ushort SkillActionMessage = 16863;
    public const ushort SkillResultMessage = SkillResultPackets.Message;
    public const ushort OrdinaryJumpMode = 4;
    public const float GroundJumpParameter = 0.88f;

    // Own official stream 2477: 15 ground 62005 replies have height 0, field2 ~.88,
    // field3 .88 and mode 4. Normalize field2's observed 1-2 us differences to .88.
    // 0x1404E6570 selects the profession/mounted animation table for mode 4;
    // 0x14047B280/0x14047C880 use the ordinary parabola, v0 = -.5 * -35 * .88 = 15.4.
    // Field3 activates motion; the client uses its own clock and clears state on landing.
    // This aligns the observed ground reply. LocalJumpState supplies a bounded local air policy.
    public static byte[] GroundJump(uint actorId) =>
        AirMotion(actorId, 0, GroundJumpParameter, GroundJumpParameter, OrdinaryJumpMode);

    public static byte[] Jump(uint actorId, JumpMotion motion) =>
        AirMotion(actorId, motion.RelativeHeight, motion.VelocityParameter,
            motion.ActivationParameter, motion.Mode);

    // Reader 0x14113DFD0: u16, u32, u32, bool, bool. All 22 own official jumps
    // use these two zero words and true/false. This is the skill start, not air physics.
    public static byte[] SkillStart(ushort skillId)
    {
        RequireJumpSkill(skillId);
        return new PacketWriter(SkillStartMessage).U16(skillId).U32(0).U32(0).Byte(1).Byte(0).Build();
    }

    // Reader 0x14113DC80 and bridge 0x140436E50. The bridge obtains the own actor;
    // the first word is a cast ID, not an actor ID. Both vectors/tail flags are empty/zero
    // in all 22 official jump replies. UI timing is explicitly zero for local no-cooldown jumps.
    // 0x1404D8380 maps explicit selector 602/603 through virtual+256/+264; 62006 needs
    // the 603 skill animation in addition to S47983 mode 4. The bridge uses X/Y with Z=0;
    // relative height is retained on the wire but is not read by this bridge.
    public static byte[] SkillAction(uint castId, ushort skillId, float x, float y, float relativeHeight)
    {
        RequireJumpSkill(skillId);
        if (castId == 0) throw new ArgumentOutOfRangeException(nameof(castId));
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(relativeHeight))
            throw new ArgumentOutOfRangeException(nameof(x), "Skill-action coordinates must be finite.");
        var animation = skillId == JumpRequests.GroundJumpSkill ? 602u : 603u;
        return new PacketWriter(SkillActionMessage)
            .U32(castId).U32(0).U16(skillId).U32(0)
            .U32(FloatBits(x)).U32(FloatBits(y)).U32(FloatBits(relativeHeight)).U32(animation)
            .U16(0).U16(0).Byte(0).Byte(0).Byte(0).Build();
    }

    // Reader 0x14113E100: u16 skill, five u32 words, two bytes. The own official
    // jumps target self and use zero/1/zero, then zero/1. This encodes only the observed
    // no-damage jump result; it is not a general combat or skill-effect implementation.
    public static byte[] SkillResult(uint actorId, ushort skillId)
    {
        RequireJumpSkill(skillId);
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        return SkillResultPackets.Result(skillId, actorId, actorId, 0,
            SkillResultPackets.HitPresentation, 0, 0, 1);
    }

    // Reader 0x141134390: u32 actor, three raw float32 words, u16 mode; 20 bytes including ID.
    // 0x1411720C0 -> 0x14041FFF0 -> 0x1403EE4D0 -> 0x14047B280 changes existing actor air physics.
    // Field1 supplies the height origin, field2 sets initial velocity using fixed gravity,
    // and field3 > 0 activates air motion.
    // These are not XYZ. Mode/float values remain an explicit caller policy, not official jump constants.
    public static byte[] AirMotion(uint actorId, float field1, float field2, float field3, ushort mode)
    {
        if (!float.IsFinite(field1) || !float.IsFinite(field2) || !float.IsFinite(field3))
            throw new ArgumentOutOfRangeException(nameof(field1), "Air-motion fields must be finite.");
        return new PacketWriter(AirMotionMessage)
            .U32(actorId)
            .U32(unchecked((uint)BitConverter.SingleToInt32Bits(field1)))
            .U32(unchecked((uint)BitConverter.SingleToInt32Bits(field2)))
            .U32(unchecked((uint)BitConverter.SingleToInt32Bits(field3)))
            .U16(mode)
            .Build();
    }

    private static uint FloatBits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));

    private static void RequireJumpSkill(ushort skillId)
    {
        if (skillId is not (JumpRequests.GroundJumpSkill or JumpRequests.AirJumpSkill))
            throw new ArgumentOutOfRangeException(nameof(skillId), "Only ground and air jump replies are supported.");
    }
}
