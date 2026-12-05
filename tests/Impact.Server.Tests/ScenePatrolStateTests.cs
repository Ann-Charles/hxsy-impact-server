using Impact.Server.Domain;

internal static class ScenePatrolStateTests
{
    public static Task Run()
    {
        VerifyFirstGoalAndRest();
        VerifyCoarseAndFineElapsedTime();
        VerifyOfflineDayCatchup();
        VerifyIndependentActors();
        VerifyRepeatedGoalRest();
        VerifySingleSlot();
        VerifyDeathStopsMotion();
        VerifyRouteSnapshotAndValidation();
        ScenePatrolModeTests.Run();
        return Task.CompletedTask;
    }

    private static void VerifyFirstGoalAndRest()
    {
        var clock = new PatrolClock();
        var world = World(clock, Route(new(7, new(4, 4), 1, 0), new(9, new(4, 0), 0, 0)));
        var initial = Actor(world);
        Require(initial.Position == new ScenePoint(0, 0)
            && initial.PatrolMotion is { IsMoving: true, SourceSlot: 9, Speed: 1, Revision: 1, Goal: { X: 4, Y: 0 } },
            "The initial goal did not advance selector cursor 0 to the next source slot while retaining birth position.");
        clock.Set(2);
        var halfway = Actor(world);
        Require(halfway.Position == new ScenePoint(2, 0) && halfway.PatrolMotion == initial.PatrolMotion,
            "Actual elapsed integration changed a native goal revision during a segment.");
        clock.Set(4);
        var arrived = Actor(world);
        Require(arrived.Position == new ScenePoint(4, 0)
            && arrived.PatrolMotion is { IsMoving: false, SourceSlot: 9, Revision: 2 },
            "Arrival did not retain the completed source slot and enter rest.");
        clock.Set(5.999);
        Require(Actor(world) == arrived, "An ordinary actor left its goal before the two-second rest completed.");
        clock.Set(6);
        var next = Actor(world);
        Require(next.Position == arrived.Position
            && next.PatrolMotion is { IsMoving: true, SourceSlot: 7, Speed: 2, Revision: 3, Goal: { X: 4, Y: 4 } },
            "Rest completion at an unchanged position did not select the next goal and its Run speed.");
        clock.Set(7);
        Require(Actor(world).Position == new ScenePoint(4, 2), "Run speed was not applied to the next actual segment.");
        Require(initial.Position == new ScenePoint(0, 0) && initial.PatrolMotion?.Revision == 1,
            "Progressing the controller mutated a previously returned actor snapshot.");
    }

    private static void VerifyCoarseAndFineElapsedTime()
    {
        var route = Route(new(0, new(4, 4), 1, 0), new(1, new(4, 0), 0, 0), new(2, new(8, 0), 1, 0));
        var coarseClock = new PatrolClock();
        var fineClock = new PatrolClock();
        var coarse = World(coarseClock, route);
        var fine = World(fineClock, route);
        foreach (var at in new[] { 7.25, 19.5, 37.125, 61.75 })
        {
            var start = fineClock.Seconds;
            for (var sample = 1; sample <= 100; sample++)
            {
                fineClock.Set(start + (at - start) * sample / 100);
                fine.Snapshot();
            }
            coarseClock.Set(at);
            var left = Actor(coarse);
            var right = Actor(fine);
            Require(left.PatrolMotion == right.PatrolMotion && Near(left.Position, right.Position),
                "A delayed observation discarded elapsed movement/rest time or changed waypoint selection.");
            var unchanged = coarse.Snapshot();
            Require(unchanged.Version == coarse.Snapshot().Version && Actor(coarse) == left,
                "Repeating the same world time advanced the patrol controller.");
        }
    }

    private static void VerifyIndependentActors()
    {
        var clock = new PatrolClock();
        var route = Route(new(0, new(8, 8), 0, 0), new(1, new(8, 0), 0, 0));
        var world = new SharedSceneInstance(new("S002"),
            [Placement(1, route, 1, 1), Placement(2, route, 2, 2)], clock);
        clock.Set(5);
        var actors = world.Snapshot().Actors;
        Require(actors.Single(actor => actor.PlacementId == 1) is
        { Position: { X: 5, Y: 0 }, PatrolMotion: { IsMoving: true, SourceSlot: 1 } }
            && actors.Single(actor => actor.PlacementId == 2) is
            { Position: { X: 8, Y: 0 }, PatrolMotion: { IsMoving: false, SourceSlot: 1 } },
            "Actors shared a cursor or rest state despite different configured speeds.");
        clock.Set(7);
        actors = world.Snapshot().Actors;
        Require(actors.Single(actor => actor.PlacementId == 1).Position == new ScenePoint(7, 0)
            && actors.Single(actor => actor.PlacementId == 2).Position == new ScenePoint(8, 2),
            "One actor's rest completion reset another actor's movement segment.");
    }

    private static void VerifyOfflineDayCatchup()
    {
        var route = Route(new(0, new(3, 4), 0, 0), new(1, new(8, 7), 1, 0), new(2, new(2, 1), 0, 0));
        var coarseClock = new PatrolClock();
        var fineClock = new PatrolClock();
        var coarse = new SharedSceneInstance(new("S002"), [Placement(1, route, 2, 4)], coarseClock);
        var fine = new SharedSceneInstance(new("S002"), [Placement(1, route, 2, 4)], fineClock);
        for (var seconds = 10; seconds <= 86400; seconds += 10)
        {
            fineClock.Set(seconds);
            fine.Snapshot();
        }
        coarseClock.Set(86400);
        var caughtUp = Actor(coarse);
        var observed = Actor(fine);
        Require(caughtUp.PatrolMotion == observed.PatrolMotion
            && MathF.Abs(caughtUp.Position.X - observed.Position.X) <= .00001f
            && MathF.Abs(caughtUp.Position.Y - observed.Position.Y) <= .00001f,
            "An unobserved day changed patrol phase, source slot, goal, speed, revision or integrated position.");
    }

    private static void VerifyRepeatedGoalRest()
    {
        var clock = new PatrolClock();
        var world = World(clock, Route(new(0, new(10, 0), 0, 0), new(1, new(4, 0), 0, 0), new(2, new(4, 0), 0, 0)));
        clock.Set(6);
        var duplicate = Actor(world);
        Require(duplicate.Position == new ScenePoint(4, 0)
            && duplicate.PatrolMotion is { IsMoving: false, SourceSlot: 2, Revision: 3 },
            "A repeated source slot was discarded or treated as another moving segment.");
        clock.Set(12.999);
        Require(Actor(world) == duplicate, "A repeated goal skipped the minimum seven-second no-motion rest.");
        clock.Set(17);
        var resumed = Actor(world);
        Require(resumed.PatrolMotion is { IsMoving: true, SourceSlot: 0, Revision: 4 },
            "A repeated goal did not resume after the maximum eleven-second no-motion rest.");
    }

    private static void VerifySingleSlot()
    {
        var clock = new PatrolClock();
        var world = World(clock, Route(new ScenePatrolSlot(15, new(3, 4), 0, 0)));
        Require(Actor(world).PatrolMotion is { IsMoving: true, SourceSlot: 15 },
            "A one-slot route could not move from its distinct birth position.");
        clock.Set(5);
        Require(Actor(world).Position == new ScenePoint(3, 4) && Actor(world).PatrolMotion is { IsMoving: false },
            "A one-slot route failed to arrive and rest.");
        clock.Set(7);
        var duplicate = Actor(world);
        Require(duplicate.PatrolMotion is { IsMoving: false, SourceSlot: 15, Revision: 3 },
            "A one-slot route started another movement toward the same goal.");
        clock.Set(13.999);
        Require(Actor(world) == duplicate, "A one-slot route skipped its duplicate-goal pause.");
        clock.Set(120);
        Require(Actor(world).Position == new ScenePoint(3, 4) && Actor(world).PatrolMotion is { IsMoving: false },
            "A one-slot route manufactured motion or returned to its birth position.");
    }

    private static void VerifyDeathStopsMotion()
    {
        var clock = new PatrolClock();
        var world = World(clock, Route(new(0, new(10, 10), 0, 0), new(1, new(10, 0), 0, 0)));
        var lease = world.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        var actorId = Actor(world).ActorId;
        clock.Set(2);
        Require(world.TryDamage(lease, actorId, 10, 100).Change?.Death is not null,
            "The moving hostile actor did not commit a death transition.");
        var dead = Actor(world);
        Require(dead.Position == new ScenePoint(2, 0) && dead.PatrolMotion is { IsMoving: false },
            "Death retained an active goal or used the pre-integration position.");
        clock.Set(100);
        Require(Actor(world) == dead, "A dead actor advanced movement, rest or route selection.");
    }

    private static void VerifyRouteSnapshotAndValidation()
    {
        var slots = new[] { new ScenePatrolSlot(0, new(4, 4), 0, 0), new ScenePatrolSlot(1, new(4, 0), 0, 0) };
        var clock = new PatrolClock();
        var world = World(clock, new(3, slots));
        slots[0] = new(0, new(900, 900), 0, 0);
        slots[1] = new(1, new(900, 900), 0, 0);
        clock.Set(7);
        Require(Actor(world).Position == new ScenePoint(4, 1)
            && Actor(world).PatrolMotion?.Goal == new ScenePoint(4, 4),
            "Mutable source route slots changed an already-created authoritative controller.");
        foreach (var route in new[]
        {
            new ScenePatrolRoute(7, [new(0, new(4, 4), 0, 0)]),
            Route(new ScenePatrolSlot(0, new(4, 4), 0, float.NaN)), new ScenePatrolRoute(3, [])
        })
            Expect<InvalidDataException>(() => World(new PatrolClock(), route));
        foreach (var speed in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.MaxValue })
            Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"),
                [Placement(1, Route(new ScenePatrolSlot(0, new(4, 4), 0, 0)), speed, 1)], new PatrolClock()));
        Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"),
            [Placement(1, Route(new ScenePatrolSlot(0, new(4, 4), 1, 0)), 1, float.MaxValue)], new PatrolClock()));
        Expect<ArgumentOutOfRangeException>(() => new SharedSceneInstance(new("S002"), [], policy: new(PatrolRestSeconds: -1)));
        Expect<ArgumentOutOfRangeException>(() => new LocalSceneState(1, new(SameGoalRestExtraSeconds: 0)));
    }

    private static LocalScenePlacement Placement(uint id, ScenePatrolRoute route, float walk = 1, float run = 2) =>
        new(id, 40325, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10, PatrolEnabled: true,
            PatrolRoute: route, WalkSpeed: walk, RunSpeed: run);

    private static SharedSceneInstance World(PatrolClock clock, ScenePatrolRoute route) =>
        new(new("S002"), [Placement(1, route)], clock);

    private static ScenePatrolRoute Route(params ScenePatrolSlot[] slots) => new(3, slots);

    private static SharedSceneActor Actor(SharedSceneInstance world) =>
        world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology);

    private static bool Near(ScenePoint left, ScenePoint right) =>
        MathF.Abs(left.X - right.X) < .0001f && MathF.Abs(left.Y - right.Y) < .0001f;

    private sealed class PatrolClock : TimeProvider
    {
        private long ticks;
        public double Seconds => (double)ticks / TimeSpan.TicksPerSecond;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
