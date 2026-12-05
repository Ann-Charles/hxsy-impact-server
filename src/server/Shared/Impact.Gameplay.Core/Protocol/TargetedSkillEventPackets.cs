using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Current .58 native transport for qualified shared player skills.
// Timing/damage comes from the shared scene; these packets never commit HP.
public static class TargetedSkillEventPackets
{
    public static IReadOnlyList<byte[]> FromEvent(ScenePlayerTargetSkillEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var plan = item.Plan;
        if (plan.Profile.Definition.Presentation is null)
            throw new ArgumentException("Explicit current native skill result metadata is required.", nameof(item));
        return item.Kind switch
        {
            SceneOrdinaryCombatEventKind.ResourcesCommitted => [],
            SceneOrdinaryCombatEventKind.Preparing when plan.Profile.Preparation is { } preparation =>
            [SkillCastPackets.Preparation(preparation.SkillId, checked((uint)preparation.Tenths),
                plan.TargetActorId, playPreparationAction: true)],
            // S63186 terminates the exact actor's native preparing/action
            // context for an actual interruption.
            SceneOrdinaryCombatEventKind.Cancelled =>
            [SkillCastPackets.ClearPreparation(plan.Source.ActorId,
                plan.Profile.Preparation?.SkillId ?? plan.Profile.Definition.SkillId)],
            SceneOrdinaryCombatEventKind.Completed => [SkillCastPackets.KeepingEnd(plan)],
            SceneOrdinaryCombatEventKind.Started => Started(plan),
            SceneOrdinaryCombatEventKind.CutCommitted => item.Plan.Result is null ? [] : [Result(item)],
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };
    }

    private static IReadOnlyList<byte[]> Started(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.Profile.KeepingArea && plan.KeepingCycle > 0) return [];
        if (plan.RadialPresentation is not null) return [SkillCastPackets.RadialAction(plan)];
        if (plan.TriggeredProjectile) return [SkillCastPackets.TriggeredProjectile(plan)];
        if (plan.ChainPrevious is not null) return [SkillCastPackets.ChainHop(plan)];
        var packets = new List<byte[]>(3);
        if (plan.Profile.Preparation is null && plan.KeepingCycle == 0 && !plan.TriggeredAction)
            packets.Add(SkillCastPackets.InstantStart(plan.Profile.Definition.SkillId));
        if (plan.Profile.Definition.IsActionlessSelfEffect || plan.Profile.Definition.IsActionlessTargetCommand)
        {
            if (plan.Profile.Charge is { UsedPreparation: true })
                packets.Add(SkillCastPackets.BuiltInActionEnd(plan.CastId, plan.TargetActorId,
                    plan.Profile.Definition.SkillId, plan.ActionPosition ?? plan.SourcePosition));
            packets.Add(SkillCooldownPackets.Update(plan.Profile.Definition.SkillId,
                checked((uint)plan.Profile.CooldownTenths)));
            return packets.AsReadOnly();
        }
        if (plan.Profile.Movement?.ConcurrentActionVisual is not null)
        {
            // S44113 owns the action and its effect timeline directly. A full
            // S42606 here would queue another stab behind the linear move.
            packets.Add(SkillCooldownPackets.Update(plan.Profile.Definition.SkillId,
                checked((uint)plan.Profile.CooldownTenths)));
            return packets.AsReadOnly();
        }
        // V15 chain starts with the scalar action; each subsequent hop uses
        // the current BlastToLife notification, not MultiSpellBlastOK.
        var keeping = plan.Profile.KeepingInterval is not null;
        // Bounded keeping retains its ordinary cooldown, installed once on
        // admission. Later cycles skip native recalculation without resetting
        // that deadline. Zero-cooldown form keeping retains its existing clear.
        var skipCooldown = keeping && (plan.KeepingCycle > 0 || plan.Profile.CooldownTenths == 0);
        // A keeping action must enter the player's scalar ACTOR224 path:
        // 1403C5730 ->1404D8380 sets actor+508 from Spell flag41. Hit callbacks
        // then skip ACTOR88/1403ED340's 70ms local hit stop. S42606 calls the
        // base1404DC2D0 directly, which never sets that keeping state.
        // An explicit current selector still starts the complete action and
        // resource timeline; do not use the scalar's default-action branch.
        packets.Add(!keeping && plan.DirectionalVisualEnd is not null ? SkillCastPackets.DirectionalAction(plan)
            : SkillCastPackets.TargetAction(plan.CastId, plan.TargetActorId,
                plan.Profile.Definition.SkillId, checked((uint)plan.Profile.CooldownTenths),
                plan.ActionPosition ?? plan.SourcePosition, plan.Profile.Definition.AnimationSelector, skipCooldown));
        // The scalar's byte114 suppresses its default calculation. Clear any
        // earlier predicted entry through the common S3857 keeping path.
        if (keeping && plan.Profile.CooldownTenths == 0)
            packets.Add(SkillCooldownPackets.Update(plan.Profile.Definition.SkillId, 0));
        return packets.AsReadOnly();
    }

    private static byte[] Result(ScenePlayerTargetSkillEvent item)
    {
        if (item.PresentationAmount < 0) throw new ArgumentOutOfRangeException(nameof(item));
        var result = item.Plan.Result ?? throw new ArgumentException("A committed cut requires an actual impact result.", nameof(item));
        var flags = result.Outcome switch
        {
            CandidateOrdinaryMeleeOutcome.Hit => SkillResultPackets.HitPresentation,
            CandidateOrdinaryMeleeOutcome.Miss => SkillResultPackets.MissPresentation,
            CandidateOrdinaryMeleeOutcome.Critical => SkillResultPackets.HitPresentation
                | SkillResultPackets.HighlightedHitPresentation,
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };
        // The scene has already qualified and resolved this hit. Preserve its
        // back result through the common codec; never re-read definition bits,
        // repeat damage arithmetic or replace per-cut byte57 here.
        if (result.BackAttack && result.Outcome != CandidateOrdinaryMeleeOutcome.Miss)
            flags |= SkillResultPackets.BackAttackPresentation;
        var presentation = item.Plan.Profile.CutPresentations is { } cuts
            ? cuts[item.SliceIndex] : item.Plan.Profile.Definition.Presentation!;
        // Metadata is supplied by the current mapping, never an inferred
        // per-class default. Field52=0 uses spell+180 in1404D7830; byte57 gates
        // optional flags400 text in140438860. Critical priority stays native.
        return SkillResultPackets.Result(item.Plan.Profile.Definition.SkillId,
            item.Plan.Source.ActorId, item.Plan.TargetActorId, item.PresentationAmount,
            flags, presentation.ReactionSelector, presentation.Field56, presentation.Field57);
    }
}
