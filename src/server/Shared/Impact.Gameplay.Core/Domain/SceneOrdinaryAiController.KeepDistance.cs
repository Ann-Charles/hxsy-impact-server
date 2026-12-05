namespace Impact.Server.Domain;

public sealed partial class SceneOrdinaryAiController
{
    private ScenePoint? keepDistanceGoal;
    private SceneCollisionMap? keepDistanceCollision;
    private long lastKeepDistanceCheck;
    private string? keepDistanceIssue;
    public bool IsKeepingDistance => keepDistanceGoal is not null;

    // V15 CheckKeepDistance A727B0: GetAttackRange's MAX output, not GetSize.
    // Current MaxAttackRange is the existing base-range candidate. Movement is
    // adapted to this world's authoritative XY and common current SMP collision.
    public bool TryKeepDistance(TimeSpan now, SceneOrdinaryAiTarget target,
        ICandidateOrdinaryMeleeRandom random, SceneCollisionMap? collision, string? collisionIssue = null,
        float hpPercent = 100)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(random);
        CheckTime(now);
        // Integrate the old motion before admitting a new segment, including
        // direct callers outside the scheduled shared-scene update.
        if (now.TotalSeconds > lastSeconds) Advance(now, phase != SceneOrdinaryAiPhase.Dead, target);
        if (phase is not (SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution)
            || TargetFailure(target) is not null || movementBlocked || IsKeepingDistance
            || profile.CandidateFlags.NoAttack || profile.KeepDistanceChance <= 0)
            return false;
        if (!float.IsFinite(hpPercent) || hpPercent is < 0 or > 100
            || profile.KeepDistanceHpThresholds is not { Count: 3 } thresholds)
            return Reject("keep-distance-phase-input-unavailable");
        // DetermineAttackMode A767A0 calls this only with no HP phase;
        // Combat::CheckBehavior A80230 separately permits hp>=any threshold.
        // A cooling/missing/unexecutable skill does not erase an active phase.
        if (phase == SceneOrdinaryAiPhase.CombatAwaitExecution)
        {
            if (!thresholds.Any(threshold => hpPercent >= threshold)) return false;
        }
        else if (thresholds.Any(threshold => threshold >= hpPercent)) return false;
        var halfRange = profile.MaxAttackRange * .5f;
        var near = halfRange * .95f;
        if (halfRange <= 0 || LocalScenePatrolPosition.DistanceSquared(Position, target.Position) > near * near)
            return false;
        var seconds = now.Ticks / TimeSpan.TicksPerSecond;
        if (seconds <= lastKeepDistanceCheck + 3) return false;
        // A failed probability check also consumes this interval.
        lastKeepDistanceCheck = seconds;
        if (CombatDamageMath.Draw(random, 100) >= profile.KeepDistanceChance) return false;
        // GetAwayAngle consumes a second draw. Its old vector is not used by
        // SetOppositeEnemyGoal's directly normalized owner-minus-enemy direction.
        _ = CombatDamageMath.Draw(random, 7);
        if (collision is null) return Reject(collisionIssue ?? "collision-map-not-bound");
        var dx = Position.X - (double)target.Position.X;
        var dy = Position.Y - (double)target.Position.Y;
        var squared = dx * dx + dy * dy;
        var goal = squared < .1
            ? new ScenePoint(Position.X + halfRange, Position.Y + halfRange)
            : new ScenePoint((float)(Position.X + dx / Math.Sqrt(squared) * halfRange),
                (float)(Position.Y + dy / Math.Sqrt(squared) * halfRange));
        var clipped = collision.ClipMove(Position, goal);
        goal = clipped.Position;
        if (!Movable(goal) || OutsideGuard(goal)) return Reject("keep-distance-goal-unsupported");
        // TryMoveAwayFromEnemy2 returns its completion code below one XY unit.
        if (LocalScenePatrolPosition.DistanceSquared(Position, goal) < 1)
            return Reject(clipped.Reason ?? "keep-distance-goal-too-close");
        keepDistanceIssue = null;
        keepDistanceGoal = goal;
        keepDistanceCollision = collision;
        phase = SceneOrdinaryAiPhase.Hunt;
        reason = SceneOrdinaryAiReason.None;
        Publish(goal, RunSpeed, true, -1);
        return true;

        bool Reject(string issue) { keepDistanceIssue = issue; return false; }
    }

    private void AdvanceKeepDistance(SceneOrdinaryAiTarget target, double delta)
    {
        if (movementBlocked) return;
        var goal = keepDistanceGoal!.Value;
        var remaining = Distance(Position, goal);
        if (remaining < 1 || LocalScenePatrolPosition.DistanceSquared(Position, target.Position)
            >= (double)profile.MaxAttackRange * profile.MaxAttackRange)
        {
            ClearKeepDistance();
            Stop(RunSpeed);
            return;
        }
        var step = Math.Min(remaining, delta * RunSpeed);
        var next = Between(Position, goal, step / remaining);
        var clipped = keepDistanceCollision!.ClipMove(Position, next);
        Position = clipped.Position;
        if (clipped.Blocked || step >= remaining - ArrivalEpsilon)
        {
            ClearKeepDistance();
            keepDistanceIssue = clipped.Reason;
            Stop(RunSpeed);
        }
        else Publish(goal, RunSpeed, true, -1);
    }

    private void ClearKeepDistance()
    {
        keepDistanceGoal = null;
        keepDistanceCollision = null;
        keepDistanceIssue = null;
    }
}
