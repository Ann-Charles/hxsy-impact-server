using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Decode current complete native shapes only. Classification, exact actor
    // ownership, encounter lifetime and target membership remain the caller's
    // responsibility. Preparation/action/Miss are activity, not positive HP or
    // damage proof; anonymous HP messages cannot supply an attack source here.
    private static (uint Source, uint Target, ushort? Skill, string Kind)? ReadBossIsolationCombat(BossNativeFrame frame)
    {
        var packet = Convert.FromHexString(frame.Hex);
        if (packet.Length < 2 || BinaryPrimitives.ReadUInt16LittleEndian(packet) != frame.Opcode) return null;
        switch (frame.Opcode)
        {
            case MonsterSkillEventPackets.PreparationMessage when packet.Length == 26:
                return (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)), "skill-preparation");
            case MonsterSkillEventPackets.ActionMessage when packet.Length == 45:
                return (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(24)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)), "skill-action");
            case OrdinaryMeleePackets.Message when packet.Length == 20:
            {
                var flags = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14));
                if ((flags & HealingPackets.RecoveryFlag) != 0) return null;
                var cut = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) == ushort.MaxValue;
                var miss = (flags & SkillResultPackets.MissPresentation) != 0;
                return (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), null,
                    cut ? miss ? "ordinary-cut-miss" : "ordinary-cut" : miss ? "ordinary-started-miss" : "ordinary-started");
            }
            case SkillResultPackets.Message when packet.Length == 26:
            {
                var result = WhipReadDamage(packet);
                if (result is null || (result.Flags & SkillResultPackets.HealingPresentation) != 0) return null;
                return (result.Source, result.Target, checked((ushort)result.Skill),
                    (result.Flags & SkillResultPackets.MissPresentation) != 0 ? "skill-result-miss" : "skill-result");
            }
            default:
                return null;
        }
    }
}
