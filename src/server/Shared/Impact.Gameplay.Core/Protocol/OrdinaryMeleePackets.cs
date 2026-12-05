using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class OrdinaryMeleePackets
{
    public const ushort Message = 219;

    // Current .58 reader 0x141136600 has exactly 18 body bytes. Positive action
    // starts native command 0x1404736B0; FFFF directly displays 0x1404DD950.
    // Both are presentation only: S53742 independently synchronizes committed HP.
    public static byte[] FromEvent(SceneOrdinaryCombatEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Encode(item.AttackerId, item.Target.ActorId, item.Kind, item.ActionId,
            item.Outcome, item.PresentationAmount);
    }

    // Player source and biology target use the same current S219 wire fields.
    // Source lease / target incarnation are qualified by the scene view, not serialized.
    public static byte[] FromEvent(ScenePlayerOrdinaryCombatEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Encode(item.Source.ActorId, item.TargetActorId, item.Kind, item.ActionId,
            item.Outcome, item.PresentationAmount);
    }

    private static byte[] Encode(uint sourceActorId, uint targetActorId, SceneOrdinaryCombatEventKind kind,
        int actionId, CandidateOrdinaryMeleeOutcome outcome, int amount)
    {
        if (sourceActorId == 0 || targetActorId == 0 || amount < 0 || actionId is <= 0 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(sourceActorId));
        ushort action = kind switch
        {
            SceneOrdinaryCombatEventKind.Started => checked((ushort)actionId),
            SceneOrdinaryCombatEventKind.CutCommitted => ushort.MaxValue,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        // V15 business result masks with verified current presentation subsets.
        // Bit4 death is unqualified; authoritative HP controls death separately.
        ushort flags = outcome switch
        {
            CandidateOrdinaryMeleeOutcome.Miss => 8,
            CandidateOrdinaryMeleeOutcome.Hit => 1,
            CandidateOrdinaryMeleeOutcome.Critical => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
        return new PacketWriter(Message).U32(sourceActorId).U32(targetActorId)
            .U32(checked((uint)amount)).U16(flags).U16(action).U16(0).Build();
    }
}
