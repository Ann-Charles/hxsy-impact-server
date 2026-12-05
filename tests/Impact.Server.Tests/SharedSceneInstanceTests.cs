using System.Collections.Concurrent;
using Impact.Server.Domain;

internal static class SharedSceneInstanceTests
{
    public static async Task Run()
    {
        VerifySharedEpochAndIsolation();
        VerifyIndependentPatrolPermission();
        VerifyLeaseReplacement();
        VerifyHealthArithmetic();
        VerifyInitialTemplateHp();
        VerifyInitialTemplateLevel();
        VerifyPersistenceBoundary();
        VerifyDamageGates();
        await VerifySingleDeath();
        VerifyInvalidDefinitions();
    }

    private static void VerifyIndependentPatrolPermission()
    {
        var clock = new SceneClock();
        ScenePoint[] route = [new(10, 10), new(10, 0)];
        var stationary = new LocalScenePlacement(1, 40338, new(0, 0), route, IsOffensiveTarget: true);
        var moving = new LocalScenePlacement(2, 40323, new(0, 0), route, PatrolEnabled: true);
        var world = new SharedSceneInstance(new("S002"), [stationary, moving], clock, new(PatrolSpeed: 1));
        clock.Advance(TimeSpan.FromSeconds(5));
        var actors = world.Snapshot().Actors;
        Require(actors.Single(actor => actor.PlacementId == 1).Position == new ScenePoint(0, 0),
            "An attackable static object started moving merely because it had route coordinates.");
        Require(actors.Single(actor => actor.PlacementId == 1).PatrolMotion is null,
            "A static object retained a native movement goal despite lacking patrol permission.");
        Require(actors.Single(actor => actor.PlacementId == 2).Position == new ScenePoint(5, 0),
            "Explicit patrol permission was incorrectly coupled to offensive target permission.");
    }

    private static void VerifyInitialTemplateLevel()
    {
        var placements = new LocalScenePlacement[]
        {
            new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 140, InitialLevel: 3),
            new(2, 48365, new(1, 0), InitialMaxHp: 74465, InitialLevel: 20),
            new(3, 40338, new(2, 0), InitialMaxHp: 5, InitialLevel: 0),
            new(4, 41047, new(3, 0), InitialMaxHp: 5),
            new(5, 63499, new(4, 0), InitialMaxHp: 1000000, InitialLevel: 20),
            new(6, 63500, new(5, 0), InitialMaxHp: 1000000, InitialLevel: 255)
        };
        var world = new SharedSceneInstance(new("S002"), placements, new SceneClock());
        var source = world.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        var initial = world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        Require(initial.Select(actor => actor.Level).SequenceEqual(new ushort[] { 3, 20, 1, 1, 1, 1 })
            && initial.Select(actor => actor.MaxHp).SequenceEqual(new uint[] { 140, 74465, 5, 5, 1000000, 1000000 })
            && world.TemplateLevelFallbackPlacementCount == 4 && world.TemplateHpFallbackPlacementCount == 0,
            "Ordinary template levels, missing/zero fallback or special initialization boundaries changed HP.");
        var rabbit = initial.Single(actor => actor.BiologyId == 40323);
        Require(world.TryDamage(source, rabbit.ActorId, 10, 1).Change is { AfterHp: 130, MaxHp: 140 },
            "Template level initialization changed existing damage or HP behavior.");
        placements[0] = placements[0] with { InitialLevel = 255, InitialMaxHp = 99999 };
        Require(world.UnregisterPlayer(source), "The original observer failed to leave the scene.");
        var replacement = world.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        Require(world.TrySnapshot(replacement, out var observed)
            && observed.Scene.Actors.Single(actor => actor.ActorId == rabbit.ActorId) is { Level: 3, CurrentHp: 130, MaxHp: 140 },
            "Reconnect or external source mutation reset ordinary authoritative level or damaged HP.");
    }

    private static void VerifyInitialTemplateHp()
    {
        var placements = new LocalScenePlacement[]
        {
            new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 140),
            new(2, 41071, new(1, 0), InitialMaxHp: 4149),
            new(3, 40338, new(2, 0)),
            new(4, 41047, new(3, 0), InitialMaxHp: 0)
        };
        var world = new SharedSceneInstance(new("S002"), placements, new SceneClock());
        var source = world.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        var initial = world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        Require(initial.Select(actor => actor.MaxHp).SequenceEqual(new uint[] { 140, 4149, 1, 1 })
            && initial.All(actor => actor.CurrentHp == actor.MaxHp && actor.Level == 1)
            && world.TemplateHpFallbackPlacementCount == 2,
            "Template HP, explicit fallback count or unmapped level baseline changed.");
        var rabbit = initial.Single(actor => actor.BiologyId == 40323);
        Require(world.TryDamage(source, rabbit.ActorId, 10, 1).Change is { AfterHp: 130, MaxHp: 140 },
            "Authoritative damage did not use template-initialized HP.");
        placements[0] = placements[0] with { InitialMaxHp = 99999 };
        var second = world.RegisterPlayer(2, 2, new(0, 0), 10, 10);
        Require(world.TrySnapshot(second, out var observed)
            && observed.Scene.Actors.Single(actor => actor.ActorId == rabbit.ActorId) is { CurrentHp: 130, MaxHp: 140 },
            "A new observer or external definition change reinitialized authoritative HP.");
    }

    private static void VerifySharedEpochAndIsolation()
    {
        var clock = new SceneClock();
        var points = new ScenePoint[] { new(3, 0), new(3, 4) };
        var placements = new LocalScenePlacement[] { new(30, 40325, new(0, 0), points, PatrolEnabled: true), new(10, 10027, new(8, 0)) };
        var world = new SharedSceneInstance(new("S002"), placements, clock, new(PatrolSpeed: 1));
        var first = world.RegisterPlayer(1, 1, new(0, 0), 362, 351);
        var second = world.RegisterPlayer(2, 2, new(20, 0), 351, 351);
        var initial = world.Snapshot();
        var initialBiology = initial.Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        Require(initialBiology.Select(actor => actor.PlacementId).SequenceEqual(new uint[] { 10, 30 }),
            "Placement sorting or stable biology identities changed");
        Require(initialBiology.All(actor => actor.CurrentHp == 1 && actor.MaxHp == 1 && actor.Level == 1
            && unchecked((int)actor.ActorId) < 0), "Unmapped biology stats did not retain explicit local placeholders");
        points[0] = new(300, 0);
        placements[0] = new(30, 40325, new(500, 500));
        clock.Advance(TimeSpan.FromSeconds(5));
        if (!world.TrySnapshot(first, out var firstView) || !world.TrySnapshot(second, out var secondView))
            throw new Exception("Registered players cannot observe the scene");
        // The first V15 candidate selection advances cursor 0 to slot 1.
        // Five seconds at one unit/second reaches (3,4), then starts the two-second rest.
        var patrolling = firstView.Scene.Actors.Single(actor => actor.PlacementId == 30);
        Require(patrolling.Position == new ScenePoint(3, 4), "External placement mutation changed shared patrol state");
        Require(firstView.Scene.Elapsed == secondView.Scene.Elapsed
            && firstView.Scene.Version == secondView.Scene.Version
            && firstView.Scene.Actors.SequenceEqual(secondView.Scene.Actors),
            "Sessions with different observers did not receive the same world time and actors");
        Require(firstView.Player.Position == new ScenePoint(0, 0) && secondView.Player.Position == new ScenePoint(20, 0),
            "A player's observer position contaminated another player");
        Require(initial.Actors.Single(actor => actor.PlacementId == 30).Position == new ScenePoint(0, 0),
            "A previously returned immutable snapshot changed after patrol advancement");
        var immutable = (IList<SharedSceneActor>)firstView.Scene.Actors;
        Expect<NotSupportedException>(() => immutable[0] = immutable[0] with { CurrentHp = 0 });
        Require(world.UnregisterPlayer(first), "Current lease did not release its player");
        clock.Advance(TimeSpan.FromSeconds(6));
        Require(world.TrySnapshot(second, out var remaining)
            && remaining.Scene.Actors.Single(actor => actor.PlacementId == 30).Position == new ScenePoint(3, 0)
            && remaining.Scene.Actors.Count(actor => actor.Kind == SceneActorKind.Biology) == 2,
            "Disconnecting one view reset or deleted shared biology state");
        Require(world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology)
                .Select(actor => actor.ActorId).SequenceEqual(initialBiology.Select(actor => actor.ActorId)),
            "Biology actor IDs changed when a player disconnected");
    }

    private static void VerifyLeaseReplacement()
    {
        var world = new SharedSceneInstance(new("S002"), [], new SceneClock());
        var old = world.RegisterPlayer(1, 11, new(1, 2), 351, 351);
        var latest = world.RegisterPlayer(1, 11, new(3, 4), 362, 351);
        Require(old.Token != latest.Token && world.Snapshot().Actors.Count == 1,
            "Reconnecting created duplicate players or reused an old generation token");
        Require(!world.MovePlayer(old, new(100, 100)) && !world.UnregisterPlayer(old)
            && !world.TrySnapshot(old, out _), "A stale lease changed, removed or observed the new session");
        var called = false;
        Require(!world.TryCommitPlayerHealth<int>(old, _ =>
        {
            called = true;
            return new(0, 0, 351);
        }, out _) && !called, "A stale lease ran a persistent transaction");
        Require(world.MovePlayer(latest, new(5, 6)) && world.TrySnapshot(latest, out var snapshot)
            && snapshot.Player.Position == new ScenePoint(5, 6) && snapshot.Player.CurrentHp == 362,
            "Lease replacement changed the over-max baseline or rejected the current session");
        Expect<InvalidOperationException>(() => world.RegisterPlayer(1, 22, new(0, 0), 1, 1));
        Expect<InvalidOperationException>(() => world.RegisterPlayer(2, 11, new(0, 0), 1, 1));
        var other = new SharedSceneInstance(new("S002", 7), [], new SceneClock());
        other.RegisterPlayer(1, 11, new(0, 0), 1, 1);
        Require(!other.MovePlayer(latest, new(5, 6)), "A lease from another instance was accepted");
        Require(world.UnregisterPlayer(latest) && !world.UnregisterPlayer(latest),
            "Player release was not idempotent for an already removed generation");
    }

    private static void VerifyHealthArithmetic()
    {
        Require(CombatHealthMath.Damage(362, 10) == new HealthAmount(352, 10),
            "Damage silently clamped the historical over-max HP baseline");
        Require(CombatHealthMath.Damage(10, uint.MaxValue) == new HealthAmount(0, 10),
            "Damage did not clamp actual subtraction to existing HP");
        Require(CombatHealthMath.Heal(362, 351, uint.MaxValue) == new HealthAmount(362, 0),
            "Recovery reduced over-max HP");
        Require(CombatHealthMath.Heal(0, 351, 100) == new HealthAmount(0, 0), "Ordinary recovery revived a dead actor");
        Require(CombatHealthMath.Heal(351, 351, 100) == new HealthAmount(351, 0), "Full-health recovery added HP");
        Require(CombatHealthMath.Heal(uint.MaxValue - 5, uint.MaxValue, 100) == new HealthAmount(uint.MaxValue, 5),
            "Recovery overflowed instead of filling the remaining capacity");
        Expect<ArgumentOutOfRangeException>(() => CombatHealthMath.Heal(1, 0, 1));
    }

    private static void VerifyPersistenceBoundary()
    {
        var world = new SharedSceneInstance(new("S002"), [], new SceneClock());
        var lease = world.RegisterPlayer(1, 1, new(0, 0), 10, 100);
        var initial = world.Snapshot();
        Expect<IOException>(() => world.TryCommitPlayerHealth<int>(lease, _ => throw new IOException("test rollback"), out _));
        var afterFailure = world.Snapshot();
        Require(afterFailure.Version == initial.Version && afterFailure.Actors.SequenceEqual(initial.Actors),
            "A failed persistence callback changed the shared registry");
        Expect<InvalidOperationException>(() => world.TryCommitPlayerHealth<int>(lease, _ =>
        {
            world.MovePlayer(lease, new(100, 100));
            return new(1, 20, 100);
        }, out _));
        Require(world.Snapshot().Version == initial.Version && world.Snapshot().Actors.Single().Position == new ScenePoint(0, 0),
            "A reentrant transaction mutated scene state before failing");
        Require(world.TryCommitPlayerHealth(lease, actor =>
        {
            Require(actor.CurrentHp == 10, "Persistence callback did not see the authoritative HP");
            var recovery = CombatHealthMath.Heal(actor.CurrentHp, actor.MaxHp, 200);
            return new ScenePersistedHealth<string>("committed", recovery.CurrentHp, actor.MaxHp);
        }, out var heal) && heal.Result == "committed" && heal.Change.AfterHp == 100
            && heal.Change.ActualHealing == 90 && heal.Change.ActualDamage == 0 && heal.Change.Death is null,
            "Health commit did not publish the actual persisted recovery and payload");
        Require(world.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(7, 0, actor.MaxHp), out var killed)
            && killed.Change.BeforeHp == 100 && killed.Change.ActualDamage == 100
            && killed.Change.Death is { ActorId: 1, Sequence: 1, KillerActorId: null },
            "Persisted alive-to-zero transition did not create exactly one death event");
        var version = world.Snapshot().Version;
        Require(world.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(8, 0, actor.MaxHp), out var repeat)
            && repeat.Change.Death is null && repeat.Change.ActualDamage == 0 && repeat.Change.Version == version,
            "Unchanged dead HP created a duplicate death or unnecessary state version");
        Require(world.Snapshot().Actors.Single().CurrentHp == 0, "Committed HP and snapshot disagree");
    }

    private static void VerifyDamageGates()
    {
        var clock = new SceneClock();
        var world = new SharedSceneInstance(new("S002"),
            [new(1, 10027, new(0, 0)), new(2, 40325, new(3, 4), IsOffensiveTarget: true)], clock);
        var lease = world.RegisterPlayer(1, 1, new(0, 0), 10, 10);
        var actors = world.Snapshot().Actors;
        var friendly = actors.Single(actor => actor.PlacementId == 1);
        var hostile = actors.Single(actor => actor.PlacementId == 2);
        Require(world.TryDamage(default, hostile.ActorId, 1, 10).Error == SceneDamageError.StaleSource,
            "Unregistered source was allowed to attack");
        Require(world.TryDamage(lease, 99, 1, 10).Error == SceneDamageError.UnknownTarget,
            "An actor outside the shared registry was targeted");
        Require(world.TryDamage(lease, friendly.ActorId, 1, 10).Error == SceneDamageError.TargetNotOffensive
            && world.TryDamage(lease, lease.ActorId, 1, 10).Error == SceneDamageError.TargetNotOffensive,
            "Neutral biology or an unsupported player target took damage");
        Require(world.TryDamage(lease, hostile.ActorId, 1, 4.99f).Error == SceneDamageError.OutOfRange,
            "Range validation ignored Euclidean distance");
        Require(world.TryDamage(lease, hostile.ActorId, 1, float.NaN).Error == SceneDamageError.InvalidRange
            && world.TryDamage(lease, hostile.ActorId, 1, -1).Error == SceneDamageError.InvalidRange,
            "An invalid server range was accepted");
        var zero = world.TryDamage(lease, hostile.ActorId, 0, 5);
        Require(zero.Accepted && zero.Change is { BeforeHp: 1, AfterHp: 1, ActualDamage: 0, Death: null },
            "Zero server damage created HP loss or death");
        var hit = world.TryDamage(lease, hostile.ActorId, uint.MaxValue, 5);
        Require(hit.Accepted && hit.Change is { ActualDamage: 1, AfterHp: 0, Death.KillerActorId: 1 },
            "An in-range authoritative hit did not commit bounded damage and its killer");
        Require(world.TryDamage(lease, hostile.ActorId, 1, 5).Error == SceneDamageError.TargetDead,
            "A dead target accepted another hit");
        world.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _);
        Require(world.TryDamage(lease, friendly.ActorId, 1, 10).Error == SceneDamageError.SourceDead,
            "A dead source was allowed to attack");
        // Target range is evaluated after integrating actual elapsed time, before the hit.
        var moving = new SharedSceneInstance(new("S002", 2),
            [new(1, 40325, new(0, 0), [new(3, 0), new(3, 4)], true, PatrolEnabled: true)], clock, new(PatrolSpeed: 1));
        var mover = moving.RegisterPlayer(1, 1, new(0, 0), 1, 1);
        var movingId = moving.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        clock.Advance(TimeSpan.FromSeconds(5));
        Require(moving.TryDamage(mover, movingId, 1, 1).Error == SceneDamageError.OutOfRange,
            "A hit used a stale patrol position");
    }

    private static async Task VerifySingleDeath()
    {
        var world = new SharedSceneInstance(new("S002"), [new(1, 40325, new(0, 0), IsOffensiveTarget: true)], new SceneClock());
        var first = world.RegisterPlayer(1, 1, new(0, 0), 1, 1);
        var second = world.RegisterPlayer(2, 2, new(0, 0), 1, 1);
        var target = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        var outcomes = new ConcurrentBag<SceneDamageResult>();
        await Task.WhenAll(Enumerable.Range(0, 24).Select(index => Task.Run(() =>
            outcomes.Add(world.TryDamage(index % 2 == 0 ? first : second, target, 1, 0)))));
        Require(outcomes.Count(result => result.Accepted) == 1
            && outcomes.Count(result => result.Change?.Death is not null) == 1,
            "Concurrent hits committed damage or death more than once");
        Require(world.TrySnapshot(first, out var left) && world.TrySnapshot(second, out var right)
            && left.Scene.Actors.Single(actor => actor.ActorId == target).CurrentHp == 0
            && right.Scene.Actors.Single(actor => actor.ActorId == target).CurrentHp == 0,
            "Observers did not share the same dead target state");
        world.UnregisterPlayer(first);
        world.UnregisterPlayer(second);
        Require(world.Snapshot().Actors.Single().CurrentHp == 0, "Removing all views resurrected or removed a dead entity");
    }

    private static void VerifyInvalidDefinitions()
    {
        Expect<ArgumentOutOfRangeException>(() => new SharedSceneInstance(new(""), []));
        Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"), [new(1, 1, new(0, 0)), new(1, 2, new(1, 1))]));
        Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"), [new(1, 0, new(0, 0))]));
        Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"), [new(1, 1, new(float.NaN, 0))]));
        Expect<InvalidDataException>(() => new SharedSceneInstance(new("S002"),
            [new(1, 1, new(0, 0), [new(float.PositiveInfinity, 0)])]));
        Expect<ArgumentOutOfRangeException>(() => new SharedSceneInstance(new("S002"), [], policy: new(SpawnRadius: 20, DespawnRadius: 10)));
        var clock = new SceneClock();
        var world = new SharedSceneInstance(new("S002"), [], clock);
        Expect<ArgumentOutOfRangeException>(() => world.RegisterPlayer(0xC0000000, 1, new(0, 0), 1, 1));
        Expect<ArgumentOutOfRangeException>(() => world.RegisterPlayer(1, 1, new(0, 0), 1, 0));
        var lease = world.RegisterPlayer(1, 1, new(0, 0), 1, 1);
        Expect<ArgumentOutOfRangeException>(() => world.MovePlayer(lease, new(float.NaN, 0)));
        clock.Advance(TimeSpan.FromSeconds(2));
        world.Snapshot();
        clock.Set(TimeSpan.FromSeconds(1));
        Expect<InvalidOperationException>(() => world.Snapshot());
    }

    private sealed class SceneClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan value) => Interlocked.Add(ref timestamp, value.Ticks);
        public void Set(TimeSpan value) => Interlocked.Exchange(ref timestamp, value.Ticks);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
