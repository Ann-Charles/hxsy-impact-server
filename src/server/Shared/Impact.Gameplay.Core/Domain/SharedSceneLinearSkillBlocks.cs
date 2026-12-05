namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record LinearSkillBarrier(CombatEffectEntity Owner, CandidateLinearBlockState State,
        float Distance, ScenePoint Origin, ScenePoint Aim, float Width, float Range);

    private float? LinearBodyRadius(Entry entry) => entry.Actor.Kind == SceneActorKind.Player
        ? policy.PlayerAiRadius : entry.Placement?.BodyRadius;

    private bool TryReadLinearBarrier(Entry source, ScenePoint origin, ScenePoint aim, float width, float range,
        out LinearSkillBarrier? barrier, out string? reason, float minimumDistance = 0, float? maximumDistance = null,
        bool targetBiologies = true)
    {
        barrier = null; reason = null;
        if (!CandidateLinearSkillGeometry.TryContact(origin, aim, origin, width, range, 0, out _))
        { reason = "linear-skill-geometry-unavailable"; return false; }
        foreach (var (entity, runtime) in combatEffectOwners.OrderBy(pair => pair.Key.ActorId))
        {
            if (!TryControlOwner(entity, out var owner) || !owner!.Actor.IsAlive || owner.IsMovingInvulnerable
                || MapActorRetiring(owner) || ReferenceEquals(source, owner)
                || (targetBiologies ? owner.Actor.Kind != SceneActorKind.Biology || owner.Summon is not null || !owner.Actor.IsOffensiveTarget
                    : FriendlyPlayerOwner(owner) is null)
                || LinearBodyRadius(owner) is not { } body
                || !CandidateLinearSkillGeometry.TryContact(origin, aim, owner.Actor.Position, width, range, body, out var distance)
                || distance < minimumDistance || distance > (maximumDistance ?? range)) continue;
            if (runtime.LinearBlockSourceFailure(entity) is { } sourceFailure)
            { reason = sourceFailure; return false; }
            var states = runtime.LinearBlockSnapshot(entity, elapsed);
            if (states.Count == 0) continue;
            foreach (var state in states)
            {
                // A known effect ID never supplies an owner/caster/instance. A
                // removed/dead source cannot bind an actor with the same number.
                if (!TryControlOwner(state.Instance.Caster, out var caster) || !caster!.Actor.IsAlive
                    || MapActorRetiring(caster)) continue;
                if (barrier is null || distance < barrier.Distance
                    || distance == barrier.Distance && (entity.ActorId < barrier.Owner.ActorId
                        || entity.ActorId == barrier.Owner.ActorId
                            && state.Instance.InstanceId.CompareTo(barrier.State.Instance.InstanceId) < 0))
                    barrier = new(entity, state, distance, origin, aim, width, range);
            }
        }
        if (barrier is not null)
        {
            var runtime = combatEffectOwners[barrier.Owner];
            if (!TryControlOwner(barrier.Owner, out var owner)
                || !TryControlOwner(barrier.State.Instance.Caster, out var caster)
                || !runtime.ContainsOwner(barrier.State.Instance.Caster))
            { reason = "linear-block-exact-source-owner-unavailable"; return false; }
            if (ActorReserved(owner!) || ActorReserved(caster!) || runtime.IsOwnerReserved(barrier.Owner)
                || runtime.IsOwnerReserved(barrier.State.Instance.Caster)
                || targetHealthReservations.ContainsKey(barrier.Owner)
                || targetHealthReservations.ContainsKey(barrier.State.Instance.Caster))
            { reason = "effect-participant-reservation-deferred"; return false; }
            if (runtime.IsClockFaulted(barrier.Owner) || runtime.IsClockFaulted(barrier.State.Instance.Caster))
            { reason = "linear-block-owner-clock-faulted"; return false; }
        }
        return true;
    }

    private bool IsBehindLinearBarrier(LinearSkillBarrier? barrier, Entry target)
        => barrier is not null && Entity(target) != barrier.Owner && LinearBodyRadius(target) is { } radius
            && CandidateLinearSkillGeometry.TryContact(barrier.Origin, barrier.Aim, target.Actor.Position,
                barrier.Width, barrier.Range, radius, out var distance) && distance > barrier.Distance;

    private void RecordLinearBlock(LinearSkillBarrier? barrier, uint skill, uint cast, int slice,
        IEnumerable<uint> excluded, bool stoppedProjectile = false)
    {
        if (barrier is null) return;
        var targets = excluded.Distinct().Order().ToArray();
        if (targets.Length == 0 && !stoppedProjectile) return;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] linear skill blocked: skill={skill}, cast={cast}, slice={slice}, "
            + $"owner=0x{barrier.Owner.ActorId:X8}/{barrier.Owner.Incarnation:N}, "
            + $"effect={barrier.State.Instance.Definition.EffectId}, slot={barrier.State.Command.SourceSlot}, "
            + $"instance={barrier.State.Instance.InstanceId:N}, caster=0x{barrier.State.Instance.Caster.ActorId:X8}/"
            + $"{barrier.State.Instance.Caster.Incarnation:N}, expires={barrier.State.Instance.ExpiresAt}, "
            + $"distance={barrier.Distance:F4}, excluded={string.Join(',', targets)}, projectileStopped={stoppedProjectile}");
    }

    private bool TryReadPlayerLineBarrier(PendingPlayerTargetSkill pending,
        out LinearSkillBarrier? barrier, out string? reason)
    {
        barrier = null; reason = null;
        var area = pending.Plan.Profile.Area;
        if (area is not { ShapeMode: 1 } || pending.Plan.Profile.Definition.Damage.Attribute == 7) return true;
        if (!TryPlayer(pending.Plan.Source, out var source)
            || !actors.TryGetValue(pending.Plan.TargetActorId, out var primary)
            || primary.Incarnation != pending.Plan.TargetIncarnation)
        { reason = "linear-skill-exact-source-or-aim-unavailable"; return false; }
        return TryReadLinearBarrier(source, pending.Plan.SourcePosition,
            pending.Plan.DirectionalVisualEnd ?? primary.Actor.Position,
            area.Radius, area.ForwardRange, out barrier, out reason);
    }
}
