using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class AchievementPackets
{
    public const ushort QueryMessage = 59265;
    // .63:141165FB8 / word141F75424, body14113B9F0,
    // dispatch1411824C0 -> bridge14043EBB0 (completed mode0 / acquired mode1).
    public static byte[] State(CharacterAchievements state, uint points, bool acquired = false)
    {
        var packet = new PacketWriter(20249).Byte(acquired ? (byte)1 : (byte)0)
            .U32(checked((uint)state.Completed.Count));
        foreach(var entry in state.Completed.OrderBy(a => a.Id)) packet.U32(entry.Id).U32(entry.CompletedUtcSeconds);
        return packet.U32(acquired ? 0u : 1u).U32(0).U32(0).U32(points).Build();
    }
    // .63 registry141169500 -> factory1410B2E70 -> reader140547370:
    // u16 count followed by the owned u32 title set. Consumer140426DD0.
    public static byte[] Titles(CharacterAchievements state)
    {
        var packet = new PacketWriter(4446).U16(checked((ushort)state.Titles.Count));
        foreach(var id in state.Titles.Order()) packet.U32(id);
        return packet.Build();
    }
}
