namespace Impact.Server.Domain;

// V15 modes 0..6 Roam candidates adapted to current fields and world units/second.
// Explicit local startup; straight-line traversal has no recovered collision/pathfinding.
internal sealed class ScenePatrolController
{
    private readonly ScenePatrolRoute route;
    private readonly float walkSpeed;
    private readonly float runSpeed;
    private float movementFactor = 1;
    internal float MovementFactor => movementFactor;
    internal void SetMovementFactor(TimeSpan now, float factor)
    {
        if (!float.IsFinite(factor) || factor is < .5f or > 10f) throw new InvalidDataException("biology-movement-factor-domain");
        if (factor == movementFactor) return;
        Advance(now);
        var speed = motion.Speed * factor / movementFactor;
        movementFactor = factor;
        motion = motion with { Speed = speed, Revision = ++revision };
        if (motion.IsMoving)
        {
            segmentStart = Position;
            segmentStartSeconds = now.TotalSeconds;
            arrivalSeconds = segmentStartSeconds + Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(Position, motion.Goal)) / speed;
        }
    }
    private readonly int restSeconds;
    private readonly int sameGoalExtraSeconds;
    private readonly Random random;
    private readonly double deterministicCycleSeconds;
    private readonly bool scriptedTraversal;
    private int cursor;
    private double simulatedSeconds;
    private double readySeconds;
    private long revision;
    private ScenePoint segmentStart;
    private ScenePoint previousGoal;
    private double segmentStartSeconds;
    private double arrivalSeconds;
    private bool paused;
    private bool movementBlocked;
    private bool arrived = true;
    private bool completed;
    private bool running;
    private bool oneMoveInvulnerable;
    private long linkedCompletionSequence;
    private long eventSequence;
    private readonly Queue<ScenePatrolPendingEvent> pendingEvents = new();

    public ScenePoint Position { get; private set; }
    private ScenePatrolMotion motion;
    public ScenePatrolMotion Motion => movementBlocked
        ? motion with { Goal = Position, IsMoving = false } : motion;
    public bool IsPaused => paused;
    public ScenePatrolRuntimeState State => new(route.Mode, cursor, arrived, completed,
        oneMoveInvulnerable, linkedCompletionSequence, eventSequence);
    public IReadOnlyList<ScenePatrolPendingEvent> PendingEvents => Array.AsReadOnly(pendingEvents.ToArray());

    public ScenePatrolController(LocalScenePlacement placement, LocalScenePolicy policy,
        TimeSpan initialTime = default, bool startAtFirstSlot = false, long initialRevision = 0)
    {
        route = placement.PatrolRoute ?? new(3, Array.AsReadOnly((placement.PatrolPoints ?? [])
            .Select((point, index) => new ScenePatrolSlot(index, point, 0, 0)).ToArray()));
        if (!LocalScenePatrol.SupportsPatrol(route))
            throw new InvalidDataException("Patrol requires a valid current route and a mapped mode in 0..6.");
        route = LocalScenePatrol.ExpandRoute(route);
        walkSpeed = placement.WalkSpeed ?? policy.PatrolSpeed;
        runSpeed = placement.RunSpeed ?? policy.PatrolSpeed;
        if (!float.IsFinite(walkSpeed * 100) || walkSpeed <= 0 || !float.IsFinite(runSpeed * 100) || runSpeed <= 0)
            throw new InvalidDataException("Patrol speeds must be finite and positive.");
        restSeconds = policy.PatrolRestSeconds;
        sameGoalExtraSeconds = policy.SameGoalRestExtraSeconds;
        random = new(unchecked((int)placement.PlacementId));
        scriptedTraversal = startAtFirstSlot;
        revision = initialRevision;
        deterministicCycleSeconds = DeterministicCycleSeconds();
        Position = previousGoal = placement.Position;
        motion = new(Position, walkSpeed, false, 0, -1);
        oneMoveInvulnerable = route.Mode == 4;
        if (initialTime < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(initialTime));
        simulatedSeconds = initialTime.TotalSeconds;
        if (startAtFirstSlot) cursor = -1;
        SelectNext(simulatedSeconds);
    }

    public void Advance(TimeSpan now)
    {
        var seconds = now.TotalSeconds;
        if (seconds < simulatedSeconds) throw new InvalidOperationException("Patrol time must be monotonic.");
        if (movementBlocked)
        {
            // Freeze the segment/rest clock, independently of Hunt/Return's pause.
            var frozen = seconds - simulatedSeconds;
            segmentStartSeconds += frozen;
            arrivalSeconds += frozen;
            readySeconds += frozen;
            simulatedSeconds = seconds;
            return;
        }
        if (paused || completed)
        {
            simulatedSeconds = seconds;
            return;
        }
        while (true)
        {
            if (completed) break;
            if (!motion.IsMoving)
            {
                if (seconds < readySeconds) break;
                SkipCompletedCycles(seconds);
                SelectNext(readySeconds);
                continue;
            }
            if (seconds < arrivalSeconds)
            {
                var fraction = (seconds - segmentStartSeconds) / (arrivalSeconds - segmentStartSeconds);
                Position = new((float)(segmentStart.X + ((double)motion.Goal.X - segmentStart.X) * fraction),
                    (float)(segmentStart.Y + ((double)motion.Goal.Y - segmentStart.Y) * fraction));
                break;
            }
            Position = motion.Goal;
            arrived = true;
            motion = motion with { IsMoving = false, Revision = ++revision };
            readySeconds = arrivalSeconds + ArrivalRestSeconds;
            if (seconds < readySeconds) break;
        }
        simulatedSeconds = seconds;
    }

    public void Pause(TimeSpan now)
    {
        Advance(now);
        if (paused) return;
        paused = true;
        motion = motion with { IsMoving = false, Revision = ++revision };
    }

    public void SetMovementBlocked(TimeSpan now, bool blocked)
    {
        if (movementBlocked == blocked) return;
        Advance(now);
        movementBlocked = blocked;
        motion = motion with { Revision = ++revision };
    }

    public void ApplyDisplacement(TimeSpan now, ScenePoint position)
    {
        Position = segmentStart = position;
        simulatedSeconds = segmentStartSeconds = now.TotalSeconds;
        if (motion.IsMoving)
            arrivalSeconds = segmentStartSeconds + Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(position, motion.Goal)) / motion.Speed;
        motion = motion with { Revision = ++revision };
    }

    // Return leaves the selector, RNG and previous goal intact. Select the next source
    // slot now, without replaying Hunt/Return time or adding an arrival rest here.
    public void Resume(TimeSpan now, ScenePoint position)
    {
        if (now.TotalSeconds < simulatedSeconds) throw new InvalidOperationException("Patrol time must be monotonic.");
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new ArgumentOutOfRangeException(nameof(position));
        if (!paused) throw new InvalidOperationException("Only a paused patrol can resume.");
        Position = position;
        simulatedSeconds = now.TotalSeconds;
        paused = false;
        // Completed one-way routes stay complete even after Hunt/Return.
        if (completed) motion = motion with { Goal = position, IsMoving = false, Revision = ++revision };
        else SelectNext(simulatedSeconds);
    }

    private int ArrivalRestSeconds => route.Mode is 4 or 5 or 6 ? 0 : restSeconds;

    private double DeterministicCycleSeconds()
    {
        if (route.Mode >= 4 || route.Slots.Any(slot => slot.EventCandidate != 0 || slot.WalkRunMode is not (0 or 1))) return 0;
        double cycle = 0;
        for (var index = 0; index < route.Slots.Count; index++)
        {
            var next = route.Slots[(index + 1) % route.Slots.Count];
            var distance = Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(route.Slots[index].Position, next.Position));
            // Near/duplicate goals consume random waiting. Their sequence must be replayed normally.
            if (distance <= .1) return 0;
            cycle += distance / (next.WalkRunMode == 1 ? runSpeed : walkSpeed) + restSeconds;
        }
        return cycle;
    }

    private void SkipCompletedCycles(double seconds)
    {
        if (movementFactor != 1 || deterministicCycleSeconds <= 0 || Position != route.Slots[cursor].Position) return;
        // A long period without observers must not replay every deterministic circuit.
        // Leave one whole circuit for normal integration to avoid rounding near the final boundary.
        var cycles = Math.Floor((seconds - readySeconds) / deterministicCycleSeconds) - 1;
        if (cycles <= 0) return;
        var increments = checked((long)cycles * (2L * route.Slots.Count));
        revision = checked(revision + increments);
        readySeconds += cycles * deterministicCycleSeconds;
        arrivalSeconds = readySeconds - restSeconds;
        motion = motion with { Revision = revision };
    }

    private void SelectNext(double startSeconds)
    {
        // V15 cursor=0; effective ordinary selection increments before choosing.
        // Use each current source slot's speed, avoiding the old compressed-vector mismatch.
        if (arrived && cursor >= 0 && cursor < route.Slots.Count && route.Slots[cursor].EventCandidate != 0)
        {
            pendingEvents.Enqueue(new(++eventSequence, route.Slots[cursor].SourceSlot,
                route.Slots[cursor].EventCandidate, TimeSpan.FromSeconds(startSeconds)));
            if (pendingEvents.Count > 64) pendingEvents.Dequeue();
        }
        var next = cursor + 1;
        // Mode5/6 only advance after an actual arrival. Duplicate/near goals
        // mark mode5 arrived below, while mode6 keeps retrying the same slot.
        if (route.Mode is 5 or 6 && !arrived) next = cursor;
        if (next >= route.Slots.Count)
        {
            if (route.Mode is 4 or 5)
            {
                cursor = route.Slots.Count;
                completed = true;
                if (route.Mode == 4)
                {
                    oneMoveInvulnerable = false;
                    linkedCompletionSequence++;
                }
                motion = motion with { Goal = Position, IsMoving = false, Revision = ++revision };
                return;
            }
            next = route.Mode == 6 ? route.Slots.Count - 1 : 0;
        }
        cursor = next;
        var slot = route.Slots[cursor];
        if (slot.WalkRunMode is 0 or 1) running = slot.WalkRunMode == 1;
        var speed = (running ? runSpeed : walkSpeed) * movementFactor;
        var distance = Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(Position, slot.Position));
        // V15 mode5/6 can decline a same-goal selection. Roam then compares
        // against the body's position, so an interrupted goal remains movable
        // after Return even when the goal value itself has not changed.
        var noMotion = (route.Mode is not (5 or 6) && previousGoal == slot.Position) || distance <= .1;
        motion = new(slot.Position, speed, !noMotion, ++revision, slot.SourceSlot);
        previousGoal = slot.Position;
        arrived = false;
        if (noMotion)
        {
            // Ordinary duplicate/nearby slots do not count as an actual arrival.
            readySeconds = scriptedTraversal ? startSeconds
                : startSeconds + restSeconds + (route.Mode == 4 ? 0 : sameGoalExtraSeconds + random.Next(5));
            if (route.Mode is 4 or 5) arrived = true;
            // Zero-rest mode4 duplicates still make finite cursor progress.
            return;
        }
        segmentStart = Position;
        segmentStartSeconds = startSeconds;
        arrivalSeconds = startSeconds + distance / speed;
    }
}
