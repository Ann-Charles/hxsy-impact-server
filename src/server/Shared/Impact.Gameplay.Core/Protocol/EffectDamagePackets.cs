using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class EffectDamagePackets
{
    // Healing must not enter S45144's hit reaction / native damage chat chain.
    // S219 is presentation only, so advance HP once through S53742 first.
    public static IReadOnlyList<byte[]> CommittedHealth(uint sourceActorId, uint targetActorId,
        SceneHealthChange change, CurrentEffectDamagePresentation presentation)
    {
        Validate(sourceActorId, targetActorId, change, presentation);
        if (change.ActualHealing == 0 && presentation.SpellSource is { } spell)
        {
            // S45144 resolves Field40 in C_Enchant. A triggered C_Spell must
            // use the skill result lane; S8941 itself does not change HP.
            var metadata = spell.Presentation!;
            var flags = presentation.ResolvedOutcome switch
            {
                CandidateOrdinaryMeleeOutcome.Miss => SkillResultPackets.MissPresentation,
                CandidateOrdinaryMeleeOutcome.Critical => SkillResultPackets.HitPresentation | SkillResultPackets.HighlightedHitPresentation,
                CandidateOrdinaryMeleeOutcome.Hit => SkillResultPackets.HitPresentation,
                _ => throw new ArgumentException("A triggered skill requires its resolved outcome.")
            };
            var result = SkillResultPackets.Result(spell.SkillId, sourceActorId, targetActorId,
                checked((int)change.ActualDamage), flags, metadata.ReactionSelector, metadata.Field56, metadata.Field57);
            return change.ActualDamage == 0 ? [result]
                : [ActorStatePackets.CurrentHpDelta(targetActorId, -checked((int)change.ActualDamage)), result];
        }
        return change.ActualHealing > 0
            ? [ActorStatePackets.CurrentHpDelta(targetActorId, checked((int)change.ActualHealing)),
                HealingPackets.HpRecovery(targetActorId, change.ActualHealing)]
            : [CommittedHp(sourceActorId, targetActorId, change, presentation)];
    }

    // S45144 is an HP delta AND a cached numeric/reaction result, not a
    // presentation-only skill result. The view must advance its sent HP baseline
    // after this packet and let S53742 synchronize only any remaining difference.
    // This admission policy displays actual committed damage, including a lethal
    // HP clamp. Resolved overkill damage is not substituted for the native delta.
    public static byte[] CommittedHp(uint sourceActorId, uint targetActorId,
        SceneHealthChange change, CurrentEffectDamagePresentation presentation)
    {
        Validate(sourceActorId, targetActorId, change, presentation);
        if (change.ActualHealing != 0 || presentation.SpellSource is not null)
            throw new ArgumentException("Healing and triggered skills require their independent HP and presentation messages.");
        return MeleeAttributeResultPackets.Result(sourceActorId, targetActorId,
            checked((int)presentation.EffectId), presentation.AttributeKey,
            [-checked((int)change.ActualDamage)], presentation.Flags);
    }

    private static void Validate(uint sourceActorId, uint targetActorId,
        SceneHealthChange change, CurrentEffectDamagePresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(presentation);
        if (sourceActorId == 0 || targetActorId == 0 || change.ActorId != targetActorId
            || change.ActualDamage > int.MaxValue || change.ActualHealing > int.MaxValue
            || change.ActualDamage == 0 && change.ActualHealing == 0
                && presentation.ResolvedOutcome != CandidateOrdinaryMeleeOutcome.Miss
            || presentation.ResolvedOutcome == CandidateOrdinaryMeleeOutcome.Miss
                && (change.ActualDamage != 0 || change.ActualHealing != 0 || presentation.Flags != 0)
            || change.ActualDamage != 0 && change.ActualHealing != 0
            || (long)change.AfterHp - change.BeforeHp != (long)change.ActualHealing - change.ActualDamage
            || presentation.EffectId <= 0
            || presentation.SpellSource is { } spell && (spell.SkillId == 0 || spell.Presentation is null
                || presentation.ResolvedOutcome is null || presentation.Flags != 0)
            || presentation.AttributeKey != ActorStatePackets.CurrentHpProperty)
            throw new ArgumentException("A committed HP delta or explicitly resolved zero-HP Miss and exact current effect mapping are required.");
    }
}
