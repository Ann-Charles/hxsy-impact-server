namespace Impact.Server.Domain;

// V15 ordinary, passive no-selected-spell candidate: Hunt range/size geometry and Return
// flow are reused. Chase/Return remain local straight lines; keep-distance uses
// the shared current collision map, without transplanting old terrain/pathfinding.
// Caller owns target legality/hate, current world snapshots, health and transport.
public sealed partial class SceneOrdinaryAiController
{
    private const double ArrivalEpsilon = .00001;
    private readonly SceneOrdinaryAiProfile profile;
    private ScenePatrolController? patrol;
    private readonly ScenePoint birth;
    private SceneOrdinaryAiTarget? enemy;
    private ScenePoint attackStart;
    private ScenePoint? returnGoal;
    private SceneOrdinaryAiPhase phase;
    private SceneOrdinaryAiReason reason;
    private long revision;
    private long adoptedPatrolRevision = -1;
    private long returnCompletions;
    private double lastSeconds;
    private bool pursuitStarted;
    private bool movementBlocked;
    private float movementFactor = 1;
    private float RunSpeed => profile.RunSpeed * movementFactor;
    private float WalkSpeed => profile.WalkSpeed * movementFactor;
    internal void SetMovementFactor(TimeSpan now, float factor)
    {
        CheckTime(now);
        if (!float.IsFinite(factor) || factor is < .5f or > 10f) throw new InvalidDataException("biology-movement-factor-domain");
        if (factor == movementFactor) return;
        patrol?.SetMovementFactor(now, factor);
        Motion = Motion with { Speed = Motion.Speed * factor / movementFactor, Revision = ++revision };
        movementFactor = factor;
    }
    public float? SkillPursuitRange { get; set; }

    internal bool CanReplaceScriptedPatrol => phase == SceneOrdinaryAiPhase.Roam;
    internal void ReplaceScriptedPatrol(TimeSpan now, LocalScenePlacement placement, LocalScenePolicy policy)
    {
        CheckTime(now);
        if (!CanReplaceScriptedPatrol) throw new IOException("Scripted patrol awaits its original actor's Roam state.");
        patrol = new(placement with { Position = Position, WalkSpeed = profile.WalkSpeed, RunSpeed = profile.RunSpeed },
            policy, now, startAtFirstSlot: true);
        patrol.SetMovementFactor(now, movementFactor);
        patrol.SetMovementBlocked(now, movementBlocked);
        adoptedPatrolRevision = -1;
        AdoptPatrol();
    }

    public ScenePoint Position { get; private set; }
    public ScenePatrolMotion Motion { get; private set; }
    public SceneOrdinaryAiProfile Profile => profile;
    public ScenePatrolRuntimeState? PatrolState => patrol?.State;
    public IReadOnlyList<ScenePatrolPendingEvent> PendingPatrolEvents => patrol?.PendingEvents ?? [];
    public SceneOrdinaryAiState State => new(phase, enemy?.Identity,
        attackStart, returnGoal, reason, patrol?.Motion.SourceSlot ?? -1, returnCompletions)
    { KeepDistanceGoal = keepDistanceGoal, KeepDistanceIssue = keepDistanceIssue };

    public SceneOrdinaryAiController(LocalScenePlacement placement, SceneOrdinaryAiProfile profile,
        LocalScenePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(policy);
        ValidateProfile(profile);
        if (!Movable(placement.Position))
            throw new InvalidDataException("Ordinary AI birth must fit the current movement coordinate domain.");
        this.profile = profile;
        birth = attackStart = Position = placement.Position;
        phase = SceneOrdinaryAiPhase.Roam;
        Motion = new(Position, profile.WalkSpeed, false, 0, -1);
        if (placement.PatrolEnabled)
        {
            if (placement.PatrolRoute?.Slots.Any(slot => !Movable(slot.Position)) == true
                || placement.PatrolPoints?.Any(point => !Movable(point)) == true)
                throw new InvalidDataException("Ordinary AI patrol goals must fit current movement coordinates.");
            patrol = new(placement with { WalkSpeed = profile.WalkSpeed, RunSpeed = profile.RunSpeed }, policy);
            AdoptPatrol();
        }
    }

    // An explicit caller-qualified passive enemy, not an AOI notification or proactive scan.
    public bool Engage(TimeSpan now, SceneOrdinaryAiTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        CheckTime(now);
        if (patrol?.State.OneMoveInvulnerable == true)
        {
            Advance(now, true, null);
            if (patrol.State.OneMoveInvulnerable) return false;
        }
        if (phase is SceneOrdinaryAiPhase.Dead or SceneOrdinaryAiPhase.Return or SceneOrdinaryAiPhase.Hold)
            return false;
        if (profile.CandidateFlags.NoAttack)
        {
            Advance(now, true, null);
            reason = SceneOrdinaryAiReason.NoAttack;
            return false;
        }
        if (!ValidTarget(target)) return false;
        if (profile.ReturnPolicy == SceneOrdinaryAiReturnPolicy.Unknown)
        {
            if (phase == SceneOrdinaryAiPhase.Roam)
            {
                Advance(now, true, null);
                attackStart = Position;
                PausePatrol(now);
            }
            Hold(SceneOrdinaryAiReason.ReturnPolicyUnknown);
            lastSeconds = now.TotalSeconds;
            return false;
        }
        if (enemy is { } previous && previous.ActorId == target.ActorId && previous.LeaseToken != target.LeaseToken)
        {
            BeginReturn(SceneOrdinaryAiReason.TargetLeaseChanged, now);
            lastSeconds = now.TotalSeconds;
            return false;
        }
        if (phase == SceneOrdinaryAiPhase.Roam)
        {
            Advance(now, true, null);
            attackStart = Position;
            PausePatrol(now);
        }
        else
        {
            // The world integrates before a committed damage event. This also supports callers
            // that explicitly replace an eligible target between observations.
            Advance(now, true, enemy?.ActorId == target.ActorId ? target : enemy);
            if (phase is SceneOrdinaryAiPhase.Return or SceneOrdinaryAiPhase.Hold) return false;
        }
        var changed = enemy?.ActorId != target.ActorId || enemy?.LeaseToken != target.LeaseToken;
        enemy = target;
        if (changed) { pursuitStarted = false; ClearKeepDistance(); }
        if (changed || phase != SceneOrdinaryAiPhase.CombatAwaitExecution)
            phase = SceneOrdinaryAiPhase.Hunt;
        reason = SceneOrdinaryAiReason.None;
        returnGoal = null;
        AdvanceHunt(now, target, 0);
        lastSeconds = now.TotalSeconds;
        return phase is SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution;
    }

    public void Advance(TimeSpan now, bool ownerAlive, SceneOrdinaryAiTarget? target)
    {
        CheckTime(now);
        var delta = movementBlocked ? 0 : now.TotalSeconds - lastSeconds;
        if (!ownerAlive || phase == SceneOrdinaryAiPhase.Dead)
        {
            phase = SceneOrdinaryAiPhase.Dead;
            enemy = null;
            returnGoal = null;
            ClearKeepDistance();
            Stop(Motion.Speed);
            lastSeconds = now.TotalSeconds;
            return;
        }
        switch (phase)
        {
            case SceneOrdinaryAiPhase.Roam:
                if (patrol is not null)
                {
                    patrol.Advance(now);
                    AdoptPatrol();
                }
                break;
            case SceneOrdinaryAiPhase.Hunt:
            case SceneOrdinaryAiPhase.CombatAwaitExecution:
                if (TargetFailure(target) is { } failure) BeginReturn(failure, now);
                else AdvanceHunt(now, target!, delta);
                break;
            case SceneOrdinaryAiPhase.Return:
                if (!movementBlocked) AdvanceReturn(now, delta);
                break;
            case SceneOrdinaryAiPhase.Hold:
                // Unmapped guard/group semantics cannot manufacture movement or combat.
                if (enemy is not null && TargetFailure(target) is { } lost) BeginReturn(lost, now);
                break;
        }
        lastSeconds = now.TotalSeconds;
    }

    // The scene integrates up to the commit boundary before publishing controls.
    // Retain the enemy/Return goal and the patrol's independent combat pause.
    public void SetMovementBlocked(TimeSpan now, bool blocked)
    {
        CheckTime(now);
        if (movementBlocked == blocked) return;
        patrol?.SetMovementBlocked(now, blocked);
        movementBlocked = blocked;
        lastSeconds = now.TotalSeconds;
        if (blocked) Stop(Motion.Speed);
        else if (phase == SceneOrdinaryAiPhase.Roam && patrol is not null) AdoptPatrol();
        else if (phase == SceneOrdinaryAiPhase.Return && returnGoal is { } goal)
            Publish(goal, RunSpeed, Distance(Position, goal) > ArrivalEpsilon, -1);
    }

    public void ApplyDisplacement(TimeSpan now, ScenePoint position)
    {
        CheckTime(now);
        if (!Movable(position)) throw new ArgumentOutOfRangeException(nameof(position));
        Position = position;
        ClearKeepDistance();
        lastSeconds = now.TotalSeconds;
        patrol?.ApplyDisplacement(now, position);
        Stop(Motion.Speed);
    }

    private void AdvanceHunt(TimeSpan now, SceneOrdinaryAiTarget target, double delta)
    {
        enemy = target;
        if (!profile.CandidateFlags.DisableGuard && profile.EffectiveGuardRadius is null)
        {
            Hold(SceneOrdinaryAiReason.GuardDefaultUnknown);
            return;
        }
        if (OutsideGuard(target.Position))
        {
            BeginReturn(SceneOrdinaryAiReason.GuardExceeded, now);
            return;
        }
        if (IsKeepingDistance)
        {
            AdvanceKeepDistance(target, delta);
            return;
        }
        if (profile.CandidateFlags.NoMeleeAttack && SkillPursuitRange is null)
        {
            reason = SceneOrdinaryAiReason.NoMeleeAttack;
            phase = SceneOrdinaryAiPhase.Hunt;
            Stop(RunSpeed);
            return;
        }
        var distance = Distance(Position, target.Position);
        var sizes = (double)profile.BodyRadius + target.Radius;
        var attackRange = SkillPursuitRange ?? profile.MaxAttackRange;
        var fullRange = sizes + attackRange;
        if ((!pursuitStarted || phase == SceneOrdinaryAiPhase.CombatAwaitExecution) && distance <= fullRange)
        {
            AwaitExecution();
            return;
        }
        pursuitStarted = true;
        phase = SceneOrdinaryAiPhase.Hunt;
        reason = SceneOrdinaryAiReason.None;
        var adjusted = attackRange > .5f ? attackRange - .5f : attackRange;
        var edge = sizes + adjusted;
        if (distance <= edge + ArrivalEpsilon)
        {
            AwaitExecution();
            return;
        }
        var goal = Between(Position, target.Position, (distance - edge) / distance);
        if (!Movable(goal))
        {
            Hold(SceneOrdinaryAiReason.MotionGoalUnsupported);
            return;
        }
        var step = Math.Min(distance - edge, delta * RunSpeed);
        var next = Between(Position, target.Position, step / distance);
        if (OutsideGuard(next))
        {
            BeginReturn(SceneOrdinaryAiReason.GuardExceeded, now);
            return;
        }
        Position = next;
        if (step >= distance - edge - ArrivalEpsilon)
        {
            AwaitExecution();
            return;
        }
        // V15 chase broadcasts a changed direction/goal above distance-square1.
        // Authority still integrates toward the latest current-world target at every step.
        if (!Motion.IsMoving || LocalScenePatrolPosition.DistanceSquared(Motion.Goal, goal) > 1)
            Publish(goal, RunSpeed, true, -1);
    }

    private void AwaitExecution()
    {
        phase = SceneOrdinaryAiPhase.CombatAwaitExecution;
        reason = SceneOrdinaryAiReason.None;
        Stop(RunSpeed);
        // No spell, attack animation, hit result, cooldown or HP commit is implied here.
    }

    private void BeginReturn(SceneOrdinaryAiReason cause, TimeSpan now)
    {
        ClearKeepDistance();
        enemy = null;
        pursuitStarted = false;
        reason = cause;
        returnGoal = profile.ReturnPolicy switch
        {
            SceneOrdinaryAiReturnPolicy.GroupNoneBirth => birth,
            SceneOrdinaryAiReturnPolicy.GroupAttackStart => attackStart,
            _ => null
        };
        if (returnGoal is not { } goal)
        {
            Hold(SceneOrdinaryAiReason.ReturnPolicyUnknown);
            return;
        }
        phase = SceneOrdinaryAiPhase.Return;
        Publish(goal, RunSpeed, Distance(Position, goal) > ArrivalEpsilon, -1);
        if (Distance(Position, goal) <= ArrivalEpsilon) FinishReturn(now);
    }

    private void AdvanceReturn(TimeSpan now, double delta)
    {
        var goal = returnGoal!.Value;
        var distance = Distance(Position, goal);
        var step = Math.Min(distance, delta * RunSpeed);
        Position = distance <= ArrivalEpsilon ? goal : Between(Position, goal, step / distance);
        if (step >= distance - ArrivalEpsilon)
        {
            Position = goal;
            // Only time after actual Return arrival belongs to Roam. Never replay the
            // earlier Hunt/Return period through the paused selector.
            var arrived = TimeSpan.FromSeconds(Math.Min(now.TotalSeconds,
                lastSeconds + distance / RunSpeed));
            FinishReturn(arrived);
            if (patrol is not null)
            {
                patrol.Advance(now);
                AdoptPatrol();
            }
        }
    }

    private void FinishReturn(TimeSpan now)
    {
        returnCompletions = checked(returnCompletions + 1);
        enemy = null;
        returnGoal = null;
        attackStart = birth;
        phase = SceneOrdinaryAiPhase.Roam;
        reason = SceneOrdinaryAiReason.None;
        if (patrol is not null)
        {
            patrol.Resume(now, Position);
            AdoptPatrol();
        }
        else Stop(WalkSpeed);
        // Caller observes ReturnCompletions and CandidateFlags.SkipReturnRecovery.
        // This controller never changes health, effects, rewards or cooldown storage.
    }

    private void Hold(SceneOrdinaryAiReason cause)
    {
        ClearKeepDistance();
        phase = SceneOrdinaryAiPhase.Hold;
        reason = cause;
        Stop(RunSpeed);
    }

    private SceneOrdinaryAiReason? TargetFailure(SceneOrdinaryAiTarget? target)
    {
        if (target?.Identity is null || enemy is null || target.ActorId != enemy.ActorId) return SceneOrdinaryAiReason.TargetLost;
        if (target.LeaseToken != enemy.LeaseToken) return SceneOrdinaryAiReason.TargetLeaseChanged;
        if (!target.IsAlive) return SceneOrdinaryAiReason.TargetDead;
        if (!ValidTarget(target)) return SceneOrdinaryAiReason.TargetPositionUnsupported;
        return null;
    }

    private bool OutsideGuard(ScenePoint point)
    {
        if (profile.CandidateFlags.DisableGuard) return false;
        if (profile.EffectiveGuardRadius is not { } radius) return true;
        var anchor = profile.CandidateFlags.GuardFromBirth ? birth : attackStart;
        return LocalScenePatrolPosition.DistanceSquared(point, anchor) > (double)radius * radius;
    }

    private void AdoptPatrol()
    {
        Position = patrol!.Position;
        var source = patrol.Motion;
        if (source.Revision != adoptedPatrolRevision)
        {
            var increments = adoptedPatrolRevision < 0 ? Math.Max(1, source.Revision)
                : source.Revision - adoptedPatrolRevision;
            adoptedPatrolRevision = source.Revision;
            revision = checked(revision + increments);
            Motion = source with { Revision = revision };
        }
    }

    private void PausePatrol(TimeSpan now)
    {
        if (patrol is null) return;
        patrol.Pause(now);
        // Pause's private revision is replaced by this controller's Hunt/Hold motion.
        adoptedPatrolRevision = patrol.Motion.Revision;
    }

    private void Stop(float speed) => Publish(Position, speed, false, -1);

    private void Publish(ScenePoint goal, float speed, bool moving, int sourceSlot)
    {
        if (movementBlocked && moving) { goal = Position; moving = false; }
        if (Motion.Goal == goal && Motion.Speed == speed
            && Motion.IsMoving == moving && Motion.SourceSlot == sourceSlot) return;
        Motion = new(goal, speed, moving, revision = checked(revision + 1), sourceSlot);
    }

    private void CheckTime(TimeSpan now)
    {
        if (now < TimeSpan.Zero || now.TotalSeconds < lastSeconds)
            throw new InvalidOperationException("Ordinary AI time must be monotonic.");
    }

    private static bool ValidTarget(SceneOrdinaryAiTarget target) => target.Identity is { ActorId: > 0 } identity
        && identity.LeaseToken != Guid.Empty && target.IsAlive && Movable(target.Position)
        && float.IsFinite(target.Radius) && target.Radius >= 0;

    private static bool Movable(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y)
        && point.X >= 0 && point.Y >= 0 && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;

    private static double Distance(ScenePoint left, ScenePoint right) =>
        Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(left, right));

    private static ScenePoint Between(ScenePoint start, ScenePoint end, double fraction) =>
        new((float)(start.X + ((double)end.X - start.X) * fraction),
            (float)(start.Y + ((double)end.Y - start.Y) * fraction));

    private static void ValidateProfile(SceneOrdinaryAiProfile profile)
    {
        if (profile.CandidateFlags is null || !Enum.IsDefined(profile.GuardDefault) || !Enum.IsDefined(profile.ReturnPolicy)
            || !float.IsFinite(profile.WalkSpeed * 100) || profile.WalkSpeed <= 0
            || !float.IsFinite(profile.RunSpeed * 100) || profile.RunSpeed <= 0
            || !float.IsFinite(profile.MaxAttackRange) || profile.MaxAttackRange < 0
            || !float.IsFinite(profile.BodyRadius) || profile.BodyRadius < 0
            || !float.IsFinite(profile.GuardRadius) || profile.GuardRadius < 0)
            throw new InvalidDataException("Ordinary AI requires finite typed inputs and explicit candidate policies.");
    }
}
