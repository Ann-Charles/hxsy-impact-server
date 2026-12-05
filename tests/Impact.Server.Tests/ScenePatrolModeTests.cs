using Impact.Server.Domain;

internal static class ScenePatrolModeTests
{
    public static void Run()
    {
        VerifyLoopModes();
        VerifyPingPongAndEvents();
        VerifyOneWayModesAndImmunity();
        VerifyMode6Retries();
        VerifySpeedRetentionAndJournal();
        VerifyCoarseSpecialModes();
        VerifyReturnContinuity();
    }

    private static void VerifyLoopModes()
    {
        foreach (var mode in new[] { 0, 2, 3 })
        {
            var clock = new Clock();
            var world = World(clock, mode, [Slot(0, 1), Slot(1, 3), Slot(2, 5)]);
            Require(Actor(world).PatrolMotion is { SourceSlot: 1, IsMoving: true }, "Loop did not start at slot1.");
            clock.Set(2);
            Require(Actor(world).PatrolMotion is { SourceSlot: 1, IsMoving: false }, "Loop did not rest at arrival.");
            clock.Set(4);
            Require(Actor(world).PatrolMotion is { SourceSlot: 2, IsMoving: true }, "Loop selected out of order.");
            clock.Set(8);
            Require(Actor(world).PatrolMotion is { SourceSlot: 0, IsMoving: true }
                && !State(world).Completed, "Loop did not wrap to slot0.");
        }
    }

    private static void VerifyPingPongAndEvents()
    {
        var clock = new Clock();
        var world = World(clock, 1, [Slot(7, 1, ev: 10), Slot(9, 3, ev: 20), Slot(12, 5, ev: 30), Slot(15, 7, ev: 40)]);
        Require(Events(world).Select(e => e.EventCandidate).SequenceEqual([10f]), "Initial arrived slot0 event was lost.");
        foreach (var (time, source) in new[] { (0d, 9), (4d, 12), (8d, 15), (12d, 12), (16d, 9), (20d, 7), (24d, 9) })
        {
            clock.Set(time);
            Require(Actor(world).PatrolMotion?.SourceSlot == source, "Ping-pong duplicated an endpoint or lost source identity.");
        }
        Require(Events(world).Select(e => e.EventCandidate).SequenceEqual([10f, 20f, 30f, 40f, 10f]),
            "Reverse internal points invented route events or forward arrival events were lost.");
    }

    private static void VerifyOneWayModesAndImmunity()
    {
        foreach (var mode in new[] { 4, 5 })
        {
            var clock = new Clock();
            var world = World(clock, mode, [Slot(0, 1, ev: 10), Slot(1, 3, ev: 20), Slot(2, 3, ev: 30), Slot(3, 5, ev: 40)]);
            var player = world.RegisterPlayer(1, 1, new(1, 1), 100, 100);
            var target = Actor(world).ActorId;
            Require(world.TryDamage(player, target, 1, 100).Accepted == (mode == 5), "Mode4 did not own movement immunity.");
            clock.Set(2);
            var duplicate = Actor(world);
            Require(duplicate.PatrolMotion is { SourceSlot: 2, IsMoving: false }, "Special route inserted ordinary arrival rest.");
            clock.Set(4);
            if (mode == 4) Require(Actor(world).PatrolMotion is { SourceSlot: 3, IsMoving: true },
                "Mode4 duplicate did not use only SleepTime.");
            clock.Set(20);
            var finished = Actor(world);
            var state = State(world);
            Require(state.Completed && state.Cursor == 4 && !state.OneMoveInvulnerable
                && state.LinkedCompletionSequence == (mode == 4 ? 1 : 0)
                && finished.Position == new ScenePoint(5, 1) && finished.PatrolMotion is { IsMoving: false },
                "One-way route wrapped, failed completion or did not release mode4 immunity.");
            Require(Events(world).Select(e => e.EventCandidate).SequenceEqual([10f, 20f, 30f, 40f]),
                "Mode4/5 duplicate arrival or final event was omitted.");
            Require(world.TryDamage(player, target, 1, 100).Accepted, "Completed route retained immunity.");
            clock.Set(10000);
            Require(Actor(world).PatrolMotion == finished.PatrolMotion && State(world) == state,
                "A completed route repeated linked completion or restarted.");
        }
    }

    private static void VerifyMode6Retries()
    {
        var clock = new Clock();
        var world = World(clock, 6, [Slot(0, 1), Slot(1, 3, ev: 20), Slot(2, 3, ev: 30), Slot(3, 5)]);
        clock.Set(2);
        Require(Actor(world).PatrolMotion is { SourceSlot: 2, IsMoving: false } && !State(world).Arrived,
            "Mode6 near goal was falsely marked arrived.");
        clock.Set(1000);
        Require(State(world) is { Cursor: 2, Arrived: false, Completed: false }
            && Events(world).Select(e => e.EventCandidate).SequenceEqual([20f]),
            "Mode6 advanced past an unarrived duplicate or fired its event.");
        var tailClock = new Clock();
        var tail = World(tailClock, 6, [Slot(0, 1), Slot(1, 3), Slot(2, 5, ev: 40)]);
        tailClock.Set(4);
        var firstTail = Actor(tail);
        Require(State(tail) is { Cursor: 2, Arrived: false, Completed: false }
            && Events(tail).Count == 1, "Mode6 did not clamp to the tail and enter retry wait.");
        tailClock.Set(1000);
        Require(Actor(tail).Position == firstTail.Position && Actor(tail).PatrolMotion is { IsMoving: false, SourceSlot: 2 }
            && Events(tail).Count == 1, "Mode6 wrapped from the tail or replayed its arrival event.");
        foreach (var mode in new[] { 4, 5, 6 })
        {
            var single = World(new Clock(), mode, [Slot(15, 1)]);
            Require(State(single).Completed == (mode != 6) && !Actor(single).PatrolMotion!.IsMoving,
                "Special single-slot terminal was not safe.");
        }
    }

    private static void VerifySpeedRetentionAndJournal()
    {
        var clock = new Clock();
        var world = World(clock, 3, [Slot(0, 1), Slot(1, 5, 1, 10), Slot(2, 9, 2, 20)]);
        clock.Set(4);
        Require(Actor(world).PatrolMotion is { SourceSlot: 2, Speed: 2 }, "Selector2 did not retain Run speed.");
        var prior = world.Snapshot().PatrolStates!.Single();
        clock.Set(1000);
        var current = world.Snapshot().PatrolStates!.Single();
        Require(current.PendingEvents.Count == 64 && current.State.LastEventSequence > 64
            && current.PendingEvents.Select(e => e.Sequence).SequenceEqual(Enumerable.Range(0, 64)
                .Select(i => current.State.LastEventSequence - 63 + i))
            && prior.PendingEvents.Count == 1 && prior.State.LastEventSequence == 1,
            "Pending event journal grew without bound, lost sequence continuity or mutated old snapshots.");
    }

    private static void VerifyCoarseSpecialModes()
    {
        foreach (var mode in Enumerable.Range(0, 7))
        {
            var coarseClock = new Clock(); var fineClock = new Clock();
            ScenePatrolSlot[] slots = [Slot(0, 1), Slot(1, 3), Slot(2, 3), Slot(3, 7)];
            var coarse = World(coarseClock, mode, slots); var fine = World(fineClock, mode, slots);
            for (var time = 0d; time <= 100; time += .25)
            {
                fineClock.Set(time); Actor(fine);
            }
            coarseClock.Set(100);
            Require(Actor(coarse) == Actor(fine) && State(coarse) == State(fine),
                "Tick cadence changed a special mode, duplicate wait or terminal state.");
        }
    }

    private static void VerifyReturnContinuity()
    {
        foreach (var mode in new[] { 5, 6 })
        {
            var placement = Placement(mode, [Slot(0, 1), Slot(1, 5), Slot(2, 9)]);
            var profile = new SceneOrdinaryAiProfile(1, 2, 1, 0, 100,
                SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
                new(false, false, false, false, false));
            var ai = new SceneOrdinaryAiController(placement, profile, new());
            ai.Advance(TimeSpan.FromSeconds(1), true, null);
            var target = new SceneOrdinaryAiTarget(new(1, Guid.NewGuid()), new(10, 1), 0, true);
            Require(ai.Engage(TimeSpan.FromSeconds(1), target), "Special route did not allow passive combat.");
            ai.Advance(TimeSpan.FromSeconds(2), true, null);
            ai.Advance(TimeSpan.FromSeconds(2.5), true, null);
            Require(ai.PatrolState is { Cursor: 1, Arrived: false }
                && ai.Motion is { SourceSlot: 1, Goal.X: 5 }, "Return skipped an unarrived mode5/6 slot.");
        }
    }

    private static ScenePatrolSlot Slot(int source, float x, int speed = 0, float ev = 0) => new(source, new(x, 1), speed, ev);
    private static LocalScenePlacement Placement(int mode, ScenePatrolSlot[] slots) => new(1, 40325, new(1, 1),
        IsOffensiveTarget: true, InitialMaxHp: 100, PatrolEnabled: true, PatrolRoute: new(mode, slots), WalkSpeed: 1, RunSpeed: 2);
    private static SharedSceneInstance World(Clock clock, int mode, ScenePatrolSlot[] slots) =>
        new(new("S002"), [Placement(mode, slots)], clock);
    private static SharedSceneActor Actor(SharedSceneInstance world) => world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
    private static ScenePatrolRuntimeState State(SharedSceneInstance world) => world.Snapshot().PatrolStates!.Single().State;
    private static IReadOnlyList<ScenePatrolPendingEvent> Events(SharedSceneInstance world) => world.Snapshot().PatrolStates!.Single().PendingEvents;
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
