namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// The short request is used by learned centered skills too. ZoneSession sends
// those through common skill admission; LocalJumpState owns only jump behavior.
public sealed record JumpActionRequest(ushort SkillId, float Heading, ushort Field16);
public readonly record struct JumpRelativeHeightReport(float RelativeHeight);

public static class JumpRequests
{
    public const ushort ActionMessage = 41097;
    public const ushort RelativeHeightMessage = 36684;
    public const ushort GroundJumpSkill = 62005;
    public const ushort AirJumpSkill = 62006;
    // Current1404EBA60 reserves62005..62008 for built-in movement.
    public static bool IsBuiltInMovement(ushort skillId) => skillId is >= GroundJumpSkill and <= 62008;

    // Writer 0x1404EB160: u16 skill, float32 facing, u16 sender field; body is exactly eight bytes.
    // Ground trigger 0x1403D6110 -> 0x1403DB050(62005, 0, 0). Field16 is not a confirmed air-motion mode.
    public static JumpActionRequest ParseAction(PacketReader reader)
    {
        var skillId = reader.U16();
        var heading = BitConverter.Int32BitsToSingle(unchecked((int)reader.U32()));
        if (!float.IsFinite(heading))
            throw new InvalidDataException("Skill-action heading must be finite.");
        var field16 = reader.U16();
        reader.End();
        return new(skillId, heading, field16);
    }

    public static JumpActionRequest ParseAction(byte[] body) => ParseAction(new PacketReader(body));

    // 0x1404EBF15 reads the current model Z; 0x1404EBF5B/0x1404EBF80 subtract terrain Z.
    // 0x1403A5FB0 sends the resulting float. All 22 own official jump replies echo it as field1.
    // A report is not an authoritative position and has no confirmed standalone ACK.
    public static JumpRelativeHeightReport ParseRelativeHeight(PacketReader reader)
    {
        var height = BitConverter.Int32BitsToSingle(unchecked((int)reader.U32()));
        if (!float.IsFinite(height))
            throw new InvalidDataException("Jump relative height must be finite.");
        reader.End();
        return new(height);
    }

    public static JumpRelativeHeightReport ParseRelativeHeight(byte[] body) =>
        ParseRelativeHeight(new PacketReader(body));
}
