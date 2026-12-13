namespace Impact.Server.Domain;

public sealed record SceneGatherSkill(ushort SkillId, uint PreparationTenths, float Range);
public sealed record SceneGatherPlan(ScenePlayerLease Source, uint TargetId, Guid TargetIncarnation,
    ScenePoint SourcePosition, uint SourceHp, TimeSpan Due, SceneGatherSkill Skill, float SourceBodyRadius)
{
    public bool Interrupted { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<ScenePlayerLease, SceneGatherPlan> playerGathering = new();
    public bool IsGathering(ScenePlayerLease source)
    { lock (gate) { RequireNoHealthTransaction(); return TryPlayer(source, out _) && playerGathering.ContainsKey(source); } }

    public bool TryBeginGather(ScenePlayerLease source, uint targetId, SceneGatherSkill skill,
        float sourceBodyRadius, out SceneGatherPlan? plan, out string? reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            plan = null;
            reason = GatherAvailability(source, targetId);
            if (reason is not null) return false;
            if (!scheduledSnapshots) UpdateActors();
            reason = GatherAdmission(source, targetId, skill, sourceBodyRadius);
            if (reason is not null) return false;
            if (playerGathering.ContainsKey(source) || playerTargetSkills.ContainsKey(source)
                || playerOrdinaryAttacks.ContainsKey(source)) { reason = "gather-action-pending"; return false; }
            var player = actors[source.ActorId]; var target = actors[targetId];
            plan = new(source, targetId, target.Incarnation, player.Actor.Position, player.Actor.CurrentHp,
                elapsed + TimeSpan.FromMilliseconds(skill.PreparationTenths * 100L), skill, sourceBodyRadius);
            player.AutomaticAttack = null;
            playerGathering.Add(source, plan); return true;
        }
    }

    // Null means still preparing; a terminal result is consumed exactly once.
    public bool? AdvanceGather(ScenePlayerLease source, out SceneGatherPlan? plan, out string? reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); reason = null;
            if (!playerGathering.TryGetValue(source, out plan)) return null;
            // Identity and ownership fences precede all potentially installed
            // HP/control/range reads. A real reservation suspends this exact
            // preparation; it neither interrupts nor consumes a new root.
            reason = GatherAvailability(source, plan.TargetId, plan.TargetIncarnation);
            if (reason is not null)
            {
                if (GatherBusy(reason)) return null;
                playerGathering.Remove(source); return false;
            }
            // Every online actor is polled for gathering. An idle role must
            // not perform a full-map AI/effect turn on each maintenance tick.
            if (!scheduledSnapshots) UpdateActors();
            reason = GatherAdmission(source, plan.TargetId, plan.Skill, plan.SourceBodyRadius, plan.TargetIncarnation);
            if (GatherBusy(reason)) return null;
            if (reason is null && (plan.Interrupted
                || actors[source.ActorId].Actor.Position != plan.SourcePosition
                || actors[source.ActorId].Actor.CurrentHp < plan.SourceHp)) reason = "gather-interrupted";
            if (reason is not null) { playerGathering.Remove(source); return false; }
            if (elapsed < plan.Due) return null;
            var target = actors[plan.TargetId];
            if (!TryReserveRewardDeaths([(target.Actor.ActorId, 0u, source.ActorId)], out var rewardReservation)) return null;
            using var rewardScope = rewardReservation;
            playerGathering.Remove(source);
            // Successful collection consumes this model through the ordinary
            // death/generator journal, but belongs to the completing gatherer.
            target.RewardOwnerCharacterId = actors[source.ActorId].CharacterId;
            CommitHealth(target, 0, target.Actor.MaxHp, source.ActorId);
            return true;
        }
    }

    private void InterruptGather(uint playerActorId)
    {
        foreach (var pair in playerGathering.Where(p => p.Key.ActorId == playerActorId).ToArray())
            playerGathering[pair.Key] = pair.Value with { Interrupted = true };
    }

    public bool IsSameGather(ScenePlayerLease source, uint targetId, ushort skillId)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return TryPlayer(source, out _) && playerGathering.TryGetValue(source, out var plan)
                && !plan.Interrupted && plan.TargetId == targetId && plan.Skill.SkillId == skillId;
        }
    }

    private string? GatherAvailability(ScenePlayerLease source, uint targetId, Guid? targetIncarnation = null)
    {
        if (!TryPlayer(source, out var player)) return "gather-source-unavailable";
        if (mapRetiringPlayers.Contains(source)) return "gather-source-retiring";
        if (mapInitializingPlayers.Contains(source) || mapBusinessUnpublishedBirths.Contains(Entity(player)))
            return "gather-source-initializing";
        if (!actors.TryGetValue(targetId, out var target)) return "gather-target-not-qualified";
        if (targetIncarnation is { } incarnation && target.Incarnation != incarnation)
            return "gather-target-incarnation-changed";
        if (MapActorRetiring(target)) return "gather-target-retiring";
        if (mapBusinessUnpublishedBirths.Contains(Entity(target))
            || target.Token is { } initializingToken && mapInitializingPlayers.Contains(new(targetId, initializingToken)))
            return "gather-target-initializing";
        if (mapActorReservations.ContainsKey(Entity(player))) return "gather-source-busy-map-reservation";
        if (targetHealthReservations.ContainsKey(Entity(player))) return "gather-source-busy-health-reservation";
        if (PlayerResourcesPending(source)) return "gather-source-busy-resources";
        if (mapActorReservations.ContainsKey(Entity(target))) return "gather-target-busy-map-reservation";
        if (targetHealthReservations.ContainsKey(Entity(target))) return "gather-target-busy-health-reservation";
        if (target.Token is { } targetToken && PlayerResourcesPending(new(targetId, targetToken)))
            return "gather-target-busy-resources";
        return null;
    }

    private static bool GatherBusy(string? reason) => reason is
        "gather-source-busy-map-reservation" or "gather-source-busy-health-reservation" or "gather-source-busy-resources"
        or "gather-target-busy-map-reservation" or "gather-target-busy-health-reservation" or "gather-target-busy-resources";

    private string? GatherAdmission(ScenePlayerLease source, uint targetId, SceneGatherSkill skill,
        float sourceBodyRadius, Guid? targetIncarnation = null)
    {
        var unavailable = GatherAvailability(source, targetId, targetIncarnation);
        if (unavailable is not null) return unavailable;
        var player = actors[source.ActorId]; var target = actors[targetId];
        if (!player.Actor.IsAlive) return "gather-source-unavailable";
        if (elapsed < player.NativeFloatUntil || elapsed < player.ForcedMoveUntil
            || !player.CombatControls.TryGet(CandidateEffectControl.NoMagic, out var magic) || magic != 0
            || !player.CombatControls.TryGet(CandidateEffectControl.NoKungfu, out var kungfu) || kungfu != 0)
            return "gather-source-controlled";
        if (!target.Actor.IsAlive
            || target.Placement is not { Gatherable: true, DeathCleanupProfile: not null, GeneratorProfile: not null }
            || target.IsMovingInvulnerable) return "gather-target-not-qualified";
        if (skill.SkillId == 0 || skill.PreparationTenths is 0 or > 36000 || !float.IsFinite(skill.Range) || skill.Range <= 0
            || !float.IsFinite(sourceBodyRadius) || sourceBodyRadius < 0) return "gather-invalid-skill-or-source-bounds";
        if (target.Placement.BodyRadius is not { } targetRadius || !float.IsFinite(targetRadius) || targetRadius < 0)
            return "gather-target-bounds-unavailable";
        // Impact collect worker 14052E4C0 -> 1403C1880 compares XY edge
        // distance after subtracting BOTH actors' model radii.
        var maximum = (double)skill.Range + sourceBodyRadius + targetRadius;
        if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, target.Actor.Position) > maximum * maximum)
            return $"gather-out-of-range: source={player.Actor.Position},target={target.Actor.Position},maximum={maximum:F3}";
        return null;
    }
}
