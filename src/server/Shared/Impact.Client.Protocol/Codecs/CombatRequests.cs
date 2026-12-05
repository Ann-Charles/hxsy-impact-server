namespace Impact.Server.Protocol;

public readonly record struct TargetedSkillRequest(ushort SkillId, uint TargetActorId, ushort Field24);
public readonly record struct OrdinaryAttackRequest(uint TargetActorId, byte Mode);
public readonly record struct CenteredSkillRequest(ushort SkillId, uint RawFloatBits, ushort ControlFlags);

public static class CombatRequests
{
    // Short release passes r9w=1 to1403DB050, held timer1404EE7F0
    // passes0. The word flows through1404EBA60+1142 and14052F2F0+86
    // into C59811. This bypasses preparation, never spell eligibility.
    public const ushort DirectReleaseFlag = 1;
    public const ushort TargetedSkillMessage = 59811;
    public const ushort OrdinaryAttackMessage = 31053;
    public const ushort CenteredSkillMessage = 41097;
    public const ushort LocationSkillMessage = 28196;
    // Current1403ADA70 -> writer140398070, global14174C4C8, registration
    // 14114EDDB=AE5F. Empty C44639 is emitted by held-input release.
    public const ushort ReleasePreparationMessage = 44639;
    // Current key release1405D0AE0 ->1403ADC40 ->writer140398120;
    // global14174C4CC registration14114EEFD, empty C52904.
    public const ushort StopKeepingMessage = 52904;

    // Impact .58 14052F2F0 modes0..3 -> inline CC4A0; global14174C7E0,
    // frozen Zone ordinal17 (41097). Writer1404EB160 sends u16/f32/u16.
    // The float is model facing, never authoritative movement. Ordinal16
    // (28196) is the distinct XY request constructed by14052DB30.
    public static CenteredSkillRequest ParseCentered(PacketReader reader)
    {
        var result = new CenteredSkillRequest(reader.U16(), reader.U32(), reader.U16()); reader.End(); return result;
    }

    // Impact .58 writer 0x140385160 and Zone ordinal5: u32 target, u8 mode.
    // Observed commands use 0/1 and target0/mode2 cancellation. Other values
    // remain raw; neither this byte nor the runtime ID supplies damage.
    public static OrdinaryAttackRequest ParseOrdinary(PacketReader reader)
    {
        var request = new OrdinaryAttackRequest(reader.U32(), reader.Byte());
        reader.End();
        return request;
    }

    public static OrdinaryAttackRequest ParseOrdinary(byte[] body) => ParseOrdinary(new PacketReader(body));

    // Impact .58 writer 0x140531EC0: u16 skill, u32 runtime target, opaque u16.
    // Bit0 of the trailing word is direct/short release (see DirectReleaseFlag);
    // other bits remain raw. No damage or authoritative hit result is supplied.
    public static TargetedSkillRequest ParseTargeted(PacketReader reader)
    {
        var request = new TargetedSkillRequest(reader.U16(), reader.U32(), reader.U16());
        reader.End();
        return request;
    }

    public static TargetedSkillRequest ParseTargeted(byte[] body) => ParseTargeted(new PacketReader(body));
}
