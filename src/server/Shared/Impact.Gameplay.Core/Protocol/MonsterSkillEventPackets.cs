using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class MonsterSkillEventPackets
{
    public const ushort ActionMessage = 47988;
    public const ushort PreparationMessage = 50740;
    public const ushort CancellationMessage = 63186;
    // Impact .58 reader14113DD50, bridge1404371B0 -> component140473880.
    // Cast/skill/source/target/XY/action offsets are current MCP-confirmed.
    // Remaining fields are explicit local zero candidates; no player UI gate.
    public static byte[] FromEvent(SceneMonsterSkillEvent e)
    {
        // Current 14113DEE0 -> 1404374B0 -> 140475DB0 -> 14052C040;
        // native actor virtual232 clears its warning. Reason0 is local candidate.
        if (e.Kind == SceneOrdinaryCombatEventKind.Cancelled)
            return new PacketWriter(CancellationMessage).U32(e.SourceId).U16(e.Action.Definition.SkillId).Byte(0).Build();
        // Current reader14113DF30 -> 14116C6A0 -> 1404377E0 ->
        // biology virtual208/14045C7C0. Native actor draws its mapped shape.
        if (e.Kind == SceneOrdinaryCombatEventKind.Preparing)
            return new PacketWriter(PreparationMessage).U16(e.Action.Definition.SkillId)
                .U32(e.SourceId).U32(e.Target.ActorId).Byte(1)
                .U32(BitConverter.SingleToUInt32Bits(e.Aim.X)).U32(BitConverter.SingleToUInt32Bits(e.Aim.Y))
                .U32(0).Byte(1).Build();
        if (e.Kind == SceneOrdinaryCombatEventKind.Started)
            return new PacketWriter(ActionMessage).U32(e.CastId).U16(e.Action.Definition.SkillId)
                .U32(e.SourceId).U32(0).U32(0).U32(0).U32(e.Target.ActorId)
                .U32(BitConverter.SingleToUInt32Bits(e.Aim.X)).U32(BitConverter.SingleToUInt32Bits(e.Aim.Y))
                .U32(0).U32(e.Action.Definition.AnimationSelector).Byte(0).Build();
        var flags = e.Outcome switch
        {
            CandidateOrdinaryMeleeOutcome.Miss => SkillResultPackets.MissPresentation,
            CandidateOrdinaryMeleeOutcome.Critical => SkillResultPackets.HitPresentation | SkillResultPackets.HighlightedHitPresentation,
            _ => SkillResultPackets.HitPresentation
        };
        return SkillResultPackets.Result(e.Action.Definition.SkillId, e.SourceId, e.Target.ActorId,
            e.Amount, flags, e.Action.Reactions[e.Slice], 0, e.Slice == 0 ? (byte)1 : (byte)0);
    }
}
