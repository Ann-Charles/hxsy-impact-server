using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Hosting;

internal static class SharedSceneAiTests
{
    public static Task Run()
    {
        VerifyPassiveVisibilityAndStaticObjects();
        VerifySharedHuntReturnAndRecovery();
        VerifyReturnRecoveryGates();
        VerifyThreatWeightsAndCurrentRawBaseline();
        VerifySameClockTargetInvalidation();
        VerifyProductionPlacementEligibility();
        VerifySharedKeepDistance();
        var retreatSource = SourcePlacement().Definition;
        var retreatMovement = retreatSource.CandidateAiMovement!;
        retreatSource = retreatSource with { CandidateAiMovement = retreatMovement with
        { Runtime = retreatMovement.Runtime! with { Field9 = 50 } } };
        Require(SceneOrdinaryAiProfileFactory.Create(retreatSource) is { KeepDistanceChance: 50 },
            "The shared retreat adapter still withheld an ordinary positive-chance template.");
        return Task.CompletedTask;
    }

    private static void VerifyPassiveVisibilityAndStaticObjects()
    {
        var clock = new ManualClock();
        var world = new SharedSceneInstance(new("S002"),
            [Monster(),
                new(2, 10027, new(10, 10), InitialMaxHp: 50),
                new(3, 40338, new(10, 10), [new(14, 10), new(18, 10)],
                    IsOffensiveTarget: true, InitialMaxHp: 50)], clock);
        var first = world.RegisterPlayer(1, 1, new(11, 10), 100, 100);
        var second = world.RegisterPlayer(2, 2, new(12, 10), 100, 100);
        var left = new LocalSceneState(first.ActorId);
        var right = new LocalSceneState(second.ActorId);
        var initial = world.Snapshot();
        left.Advance(initial, new(11, 10));
        right.Advance(initial, new(12, 10));
        clock.Advance(TimeSpan.FromMinutes(5));
        var visible = world.Snapshot();
        left.Advance(visible, new(500, 500));
        right.Advance(visible, new(12, 10));
        Require(Actor(visible, 1) is
        {
            CurrentHp: 100, AiState: { Phase: SceneOrdinaryAiPhase.Roam, TargetIdentity: null },
            PatrolMotion.IsMoving: false, Position: { X: 10, Y: 10 }
        },
            "Player registration, proximity or AOI visibility invented passive monster aggro.");

        var monster = Actor(visible, 1);
        var zero = world.TryDamage(first, monster.ActorId, 0, 100);
        Require(zero.Accepted && zero.Change is { ActualDamage: 0, AfterHp: 100 }
            && Actor(world.Snapshot(), 1).AiState is { Phase: SceneOrdinaryAiPhase.Roam, TargetIdentity: null },
            "A zero-damage commit created hate or a combat target.");
        Require(world.TryDamage(first, Actor(visible, 2).ActorId, 1, 100).Error == SceneDamageError.TargetNotOffensive,
            "An ordinary neutral NPC accepted offensive damage.");
        Require(world.TryDamage(first, Actor(visible, 3).ActorId, 5, 100).Change is { AfterHp: 45 },
            "Separating attackable objects from AI made a valid static box immune to damage.");
        clock.Advance(TimeSpan.FromMinutes(5));
        var final = world.Snapshot();
        Require(Actor(final, 2) is { CurrentHp: 50, Position: { X: 10, Y: 10 }, PatrolMotion: null, AiState: null }
            && Actor(final, 3) is { CurrentHp: 45, Position: { X: 10, Y: 10 }, PatrolMotion: null, AiState: null },
            "An object/NPC without AiProfile moved, acquired a target or lost unrelated HP.");
    }

    private static void VerifySharedHuntReturnAndRecovery()
    {
        var clock = new ManualClock();
        var world = new SharedSceneInstance(new("S002"), [Monster(patrol: true)], clock);
        var attacker = world.RegisterPlayer(1, 1, new(30, 10), 100, 100);
        var left = world.RegisterPlayer(2, 2, new(11, 10), 100, 100);
        var right = world.RegisterPlayer(3, 3, new(40, 10), 100, 100);
        clock.Advance(TimeSpan.FromSeconds(2));
        var beforeHit = Actor(world.Snapshot(), 1);
        Require(beforeHit.Position == new ScenePoint(12, 10) && beforeHit.PatrolMotion?.SourceSlot == 1,
            "The shared AI wrapper changed the ordinary initial patrol selector.");
        Require(world.TryDamage(attacker, beforeHit.ActorId, 10, 100).Change is { AfterHp: 90, ActualDamage: 10 },
            "The shared passive engagement fixture did not commit actual damage.");
        clock.Advance(TimeSpan.FromSeconds(2));
        var hunt = SharedObservation(world, left, right);
        Require(Actor(hunt, 1) is
        {
            CurrentHp: 90, Position: { X: 16, Y: 10 },
            AiState: { Phase: SceneOrdinaryAiPhase.Hunt, RetainedPatrolSourceSlot: 1 },
            PatrolMotion: { Speed: 2, IsMoving: true, Goal: { X: 26, Y: 10 } }
        }
            && Actor(hunt, 1).AiState!.TargetIdentity == new SceneOrdinaryAiTargetIdentity(attacker.ActorId, attacker.Token),
            "Two observers did not share the actual-damage target, run speed, HP or chase position.");
        Require(world.UnregisterPlayer(attacker), "The current target did not leave its shared world.");
        var returning = SharedObservation(world, left, right);
        Require(Actor(returning, 1) is
        {
            CurrentHp: 90, Position: { X: 16, Y: 10 },
            AiState: { Phase: SceneOrdinaryAiPhase.Return, TargetIdentity: null, ReturnGoal: { X: 10, Y: 10 } },
            PatrolMotion: { Speed: 2, IsMoving: true }
        },
            "Target exit did not enter a shared return at the same clock or changed retained HP.");
        clock.Advance(TimeSpan.FromSeconds(3));
        var resumed = SharedObservation(world, left, right);
        Require(Actor(resumed, 1) is
        {
            CurrentHp: 100, MaxHp: 100, Position: { X: 10, Y: 10 },
            AiState: { Phase: SceneOrdinaryAiPhase.Roam, TargetIdentity: null, ReturnCompletions: 1 },
            PatrolMotion: { SourceSlot: 2, Speed: 1, IsMoving: true, Goal: { X: 18, Y: 10 } }
        },
            "Completed Return failed shared recovery, reset the patrol cursor or added an arrival rest.");
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(Actor(SharedObservation(world, left, right), 1).Position == new ScenePoint(11, 10),
            "Patrol replayed the paused Hunt/Return interval instead of resuming at the return point.");
    }

    private static void VerifyReturnRecoveryGates()
    {
        foreach (var cause in new[] { "recover", "skip", "dead", "unknown" })
        {
            var clock = new ManualClock();
            var profile = Profile() with
            {
                CandidateFlags = Profile().CandidateFlags with { SkipReturnRecovery = cause == "skip" },
                ReturnPolicy = cause == "unknown" ? SceneOrdinaryAiReturnPolicy.Unknown
                    : SceneOrdinaryAiReturnPolicy.GroupNoneBirth
            };
            var world = new SharedSceneInstance(new("S002"), [Monster() with { AiProfile = profile }], clock);
            var attacker = world.RegisterPlayer(1, 1, new(30, 10), 100, 100);
            var observer = world.RegisterPlayer(2, 2, new(10, 10), 100, 100);
            var id = Actor(world.Snapshot(), 1).ActorId;
            Hit(world, attacker, id, 10);
            clock.Advance(TimeSpan.FromSeconds(1));
            var hunted = Actor(world.Snapshot(), 1);
            Require(hunted.CurrentHp == 90 && hunted.MaxHp == 100,
                "Hunt recovered HP before a completed Return.");
            Require(world.UnregisterPlayer(attacker), "The recovery fixture target did not leave.");
            var returning = Actor(world.Snapshot(), 1);
            Require(returning.CurrentHp == 90 && (cause == "unknown"
                ? returning.AiState is { Phase: SceneOrdinaryAiPhase.Hold, ReturnCompletions: 0 }
                : returning.AiState is { Phase: SceneOrdinaryAiPhase.Return, ReturnCompletions: 0 }),
                "Return start or unknown Return policy recovered HP without arrival.");
            if (cause == "dead")
                Require(world.TryDamage(observer, id, 100, 100).Change is { ActualDamage: 90, AfterHp: 0, Death: not null },
                    "The returning owner death fixture did not commit actual death.");
            clock.Advance(TimeSpan.FromMilliseconds(500));
            var midway = Actor(world.Snapshot(), 1);
            Require(midway.CurrentHp == (cause == "dead" ? 0u : 90u)
                && midway.AiState!.ReturnCompletions == 0,
                "Incomplete Return, death or unknown policy recovered HP prematurely.");
            clock.Advance(TimeSpan.FromMilliseconds(500));
            var completed = world.Snapshot();
            var actor = Actor(completed, 1);
            var expectedHp = cause == "recover" ? 100u : cause == "dead" ? 0u : 90u;
            Require(actor.CurrentHp == expectedHp && actor.MaxHp == 100
                && actor.AiState!.ReturnCompletions == (cause is "recover" or "skip" ? 1 : 0)
                && (cause != "dead" || actor.AiState.Phase == SceneOrdinaryAiPhase.Dead),
                "Return recovery ignored skip/death/unknown policy or changed the shared maximum.");
            for (var index = 0; index < 3; index++)
            {
                Require(world.TrySnapshot(observer, out var repeated)
                    && repeated.Scene.Version == completed.Version
                    && repeated.Scene.Actors.SequenceEqual(completed.Actors),
                    "Repeated observers committed recovery twice or changed an unchanged scene version.");
            }
        }

        var immediate = new SharedSceneInstance(new("S002"), [Monster()], new ManualClock());
        var nearby = immediate.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var nearbyId = Actor(immediate.Snapshot(), 1).ActorId;
        Hit(immediate, nearby, nearbyId, 10);
        Require(Actor(immediate.Snapshot(), 1) is { CurrentHp: 90, AiState.Phase: SceneOrdinaryAiPhase.CombatAwaitExecution },
            "A nearby target fabricated healing or attack execution.");
        Require(immediate.UnregisterPlayer(nearby)
            && Actor(immediate.Snapshot(), 1) is { CurrentHp: 100, AiState: { ReturnCompletions: 1, Phase: SceneOrdinaryAiPhase.Roam } },
            "A Return already at its goal did not complete and recover at the same authoritative clock.");
    }

    private static void VerifyThreatWeightsAndCurrentRawBaseline()
    {
        var world = new SharedSceneInstance(new("S002"), [Monster()], new ManualClock());
        var far = world.RegisterPlayer(1, 1, new(20, 10), 100, 100);
        var near = world.RegisterPlayer(2, 2, new(11, 10), 100, 100);
        var id = Actor(world.Snapshot(), 1).ActorId;
        Hit(world, far, id, 13);
        Hit(world, near, id, 13);
        Require(Target(world) == far, "A 13/1.1 nearby challenger bypassed the current raw hate13 baseline.");
        Hit(world, near, id, 2);
        Require(Target(world) == near, "A nearby 15/1.1 challenger above raw hate13 did not replace the target.");
        Hit(world, far, id, 6);
        Require(Target(world) == near,
            "Think compared a far19/1.3 challenger with adjusted current15/1.1 instead of raw current15.");
        Hit(world, far, id, 1);
        Require(Target(world) == far && Actor(world.Snapshot(), 1).CurrentHp == 65,
            "A far20/1.3 challenger above raw current15 did not replace it or hate changed actual HP damage.");

        var tied = new SharedSceneInstance(new("S002"), [Monster()], new ManualClock());
        var original = tied.RegisterPlayer(1, 1, new(20, 10), 100, 100);
        var challenger = tied.RegisterPlayer(2, 2, new(30, 10), 100, 100);
        var tiedId = Actor(tied.Snapshot(), 1).ActorId;
        Hit(tied, original, tiedId, 10);
        Hit(tied, challenger, tiedId, 13);
        Require(Target(tied) == original, "An equal13/1.3 candidate replaced a target despite the strict greater-than rule.");
        Hit(tied, challenger, tiedId, 1);
        Require(Target(tied) == challenger, "A 14/1.3 candidate failed the mapped far-distance weight.");
    }

    private static void VerifySameClockTargetInvalidation()
    {
        foreach (var cause in new[] { "dead", "left", "replacement" })
        {
            var clock = new ManualClock();
            var world = new SharedSceneInstance(new("S002"), [Monster()], clock);
            var old = world.RegisterPlayer(1, 1, new(30, 10), 100, 100);
            var id = Actor(world.Snapshot(), 1).ActorId;
            Hit(world, old, id, 1);
            clock.Advance(TimeSpan.FromSeconds(1));
            var pursued = Actor(world.Snapshot(), 1);
            Require(pursued.Position == new ScenePoint(12, 10), "The target invalidation fixture did not pursue.");
            ScenePlayerLease? replacement = null;
            if (cause == "dead")
                Require(world.TryCommitPlayerHealth(old,
                    actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _), "Target death was not committed.");
            else if (cause == "left") Require(world.UnregisterPlayer(old), "Target unregister was rejected.");
            else replacement = world.RegisterPlayer(old.ActorId, 1, new(40, 10), 100, 100);

            var returning = Actor(world.Snapshot(), 1);
            Require(returning.Position == pursued.Position && returning.CurrentHp == 99
                && returning.AiState is { Phase: SceneOrdinaryAiPhase.Return, TargetIdentity: null }
                && returning.PatrolMotion is { IsMoving: true, Goal: { X: 10, Y: 10 } }
                && returning.PatrolMotion.Revision > pursued.PatrolMotion!.Revision,
                "Death/exit/replacement at the same clock retained a target, backfilled pursuit or missed Return.");
            if (replacement is { } latest)
            {
                Require(latest.Token != old.Token && !world.MovePlayer(old, new(200, 200))
                    && !world.UnregisterPlayer(old) && !world.TrySnapshot(old, out _)
                    && world.TryDamage(old, id, 20, 100).Error == SceneDamageError.StaleSource
                    && world.TrySnapshot(latest, out var observed) && observed.Player.Position == new ScenePoint(40, 10)
                    && Actor(observed.Scene, 1).AiState!.TargetIdentity is null,
                    "An old login lease altered its replacement or inherited its new combat identity.");
            }
            clock.Advance(TimeSpan.FromSeconds(1));
            Require(Actor(world.Snapshot(), 1) is
            {
                CurrentHp: 100, Position: { X: 10, Y: 10 },
                AiState: { Phase: SceneOrdinaryAiPhase.Roam, ReturnCompletions: 1, TargetIdentity: null }
            },
                "An invalid target survived completed Return or the shared HP baseline was not restored.");
        }
    }

    private static void VerifyProductionPlacementEligibility()
    {
        var valid = SourcePlacement();
        var boxFields = valid.Definition.RawFields.ToArray(); boxFields[10] = "2";
        var npcFields = valid.Definition.RawFields.ToArray(); npcFields[10] = "3";
        var sources = new List<SceneBiologyPlacement>
        {
            valid,
            WithId(valid with { Patrol = null, PatrolClientKey = "-1" }, 2),
            WithId(valid with { Definition = valid.Definition with { RawFields = boxFields } }, 3),
            WithId(valid with { Definition = valid.Definition with { RawFields = npcFields } }, 4)
        };
        foreach (var mode in new[] { 0, 4, 5, 6 }) sources.Add(WithId(WithRoute(valid, mode: mode), (uint)sources.Count + 1));
        sources.Add(WithId(WithRoute(valid, eventCandidate: 1), 9));
        sources.Add(WithId(WithRoute(valid, walkRun: 2), 10));
        sources.Add(WithId(WithRoute(valid, x: -1), 11));
        sources.Add(WithId(valid with { Patrol = null, PatrolClientKey = "999" }, 12));
        var clock = new ManualClock();
        var map = new SceneMapData(2, "Synthetic", "S002", sources, [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map, clock);
        Require(scene.World.CandidateAiPlacementCount == 8 && scene.PlacementCount == sources.Count
            && scene.PatrolPlacementCount == 7, "Factory withheld a supported mode/event/speed or activated malformed/missing-route AI.");
        var attacker = scene.World.RegisterPlayer(1, 1, new(30, 10), 100, 100);
        var initial = scene.World.Snapshot();
        foreach (var source in sources)
        {
            var actor = Actor(initial, source.ClientId!.Value);
            var hit = scene.World.TryDamage(attacker, actor.ActorId, 1, 100);
            Require(source.ClientId is 4 or 6 ? hit.Error == SceneDamageError.TargetNotOffensive
                : hit.Change is { ActualDamage: 1, AfterHp: 99 }, "Factory gating changed valid object damage or neutral NPC protection.");
        }
        clock.Advance(TimeSpan.FromSeconds(2));
        var final = scene.World.Snapshot();
        Require(Actor(final, 1).AiState is { Phase: SceneOrdinaryAiPhase.Hunt }
            && Actor(final, 2).AiState is { Phase: SceneOrdinaryAiPhase.Hunt },
            "A mapped ordinary route or explicit-1 no-route failed passive Hunt qualification.");
        Require(final.Actors.Where(actor => actor.PlacementId is 3 or 4 or 11 or 12).All(actor =>
            actor.Position == new ScenePoint(10, 10) && actor.AiState is null && actor.PatrolMotion is null)
            && Actor(final, 3).CurrentHp == 99 && Actor(final, 4).CurrentHp == 100,
            "A box/NPC/malformed or missing route pursued after damage or received an autonomous goal.");
    }

    private static SharedSceneSnapshot SharedObservation(SharedSceneInstance world, ScenePlayerLease left, ScenePlayerLease right)
    {
        if (!world.TrySnapshot(left, out var first) || !world.TrySnapshot(right, out var second))
            throw new InvalidOperationException("A current shared observer was rejected.");
        Require(first.Scene.Elapsed == second.Scene.Elapsed && first.Scene.Version == second.Scene.Version
            && first.Scene.Actors.SequenceEqual(second.Scene.Actors), "Observers received different authority, HP or AI state.");
        return first.Scene;
    }

    private static void VerifySharedKeepDistance()
    {
        var clock = new ManualClock(); var random = new SharedRetreatRandom();
        var collision = new SceneCollisionMap(new SceneCollisionGrid(0, 0, 32, 32, 0x40, new byte[1024]));
        var world = new SharedSceneInstance(new("S002"),
            [Monster() with { AiProfile = Profile() with { MaxAttackRange = 8, KeepDistanceChance = 100,
                KeepDistanceHpThresholds = new sbyte[] { 0, 0, 0 } } }],
            clock, combatRandom: random, collision: collision);
        var first = world.RegisterPlayer(1, 1, new(11, 10), 100, 100);
        var second = world.RegisterPlayer(2, 2, new(12, 10), 100, 100);
        Hit(world, first, Actor(world.Snapshot(), 1).ActorId, 1);
        clock.Advance(TimeSpan.FromSeconds(4));
        var started = SharedObservation(world, first, second);
        Require(Actor(started, 1).AiState is { KeepDistanceGoal: { X: 6, Y: 10 }, Phase: SceneOrdinaryAiPhase.Hunt }
            && random.Bounds.SequenceEqual(new[] { 100, 7 }),
            "Shared retreat was missing or repeated for each observer.");
        SharedObservation(world, first, second);
        Require(random.Bounds.Count == 2, "Same-clock observers rerolled retreat probability.");
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(Actor(SharedObservation(world, first, second), 1).Position == new ScenePoint(8, 10),
            "Shared retreat did not publish its authoritative intermediate position.");
        world.UnregisterPlayer(first);
        Require(Actor(world.Snapshot(), 1).AiState?.KeepDistanceGoal is null,
            "A retiring player lease retained a shared retreat target.");
    }

    private sealed class SharedRetreatRandom : ICandidateOrdinaryMeleeRandom
    {
        public List<int> Bounds { get; } = [];
        public int Next(int exclusiveUpperBound) { Bounds.Add(exclusiveUpperBound); return 0; }
    }

    private static void Hit(SharedSceneInstance world, ScenePlayerLease source, uint id, uint amount) =>
        Require(world.TryDamage(source, id, amount, 100).Change?.ActualDamage == amount, "A valid threat fixture hit did not commit actual damage.");

    private static ScenePlayerLease? Target(SharedSceneInstance world) => Actor(world.Snapshot(), 1).AiState!.TargetIdentity
        is { } target ? new ScenePlayerLease(target.ActorId, target.LeaseToken) : null;

    private static SharedSceneActor Actor(SharedSceneSnapshot snapshot, uint placementId) =>
        snapshot.Actors.Single(actor => actor.Kind == SceneActorKind.Biology && actor.PlacementId == placementId);

    private static SceneOrdinaryAiProfile Profile() => new(1, 2, 2, 1, 100,
        SceneOrdinaryAiGuardDefault.Unknown, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
        new(false, false, false, false, false));

    private static LocalScenePlacement Monster(bool patrol = false) => new(1, 40325, new(10, 10),
        IsOffensiveTarget: true, InitialMaxHp: 100, PatrolEnabled: patrol, AiProfile: Profile(),
        PatrolRoute: patrol ? new ScenePatrolRoute(3, [new(0, new(14, 14), 1, 0),
            new(1, new(14, 10), 0, 0),
            new(2, new(18, 10), 0, 0)]) : null);

    private static SceneBiologyPlacement SourcePlacement()
    {
        var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "40325"; fields[1] = "M2010"; fields[10] = "5";
        var rawAi = Enumerable.Repeat("", 44).ToArray(); rawAi[0] = "1";
        var runtime = new CandidateAiRuntimeDefinition(1, 0, 0, false, 0, 0, false, 100, false, 0, 0,
            "1", 0, "C_Ai.ini", "V2", new string('a', 64), rawAi);
        var movement = new CandidateAiMovementDefinition(1, 1, 2, "1", 0, "C_Ai.ini", "V2", new string('a', 64), rawAi, runtime);
        var bounds = new CandidateModelBoundsDefinition(2010, ModelBoundsKind.Biology, "m2010", "model.nif",
            [0, 0, 0, 0, 0, 1, 0], 1, 0, "BoundInfo.ini", "ini", new string('b', 64), new string('c', 16), []);
        var definition = new SceneBiologyDefinition(40325, "Synthetic", null, "1", fields, TemplateMaxHp: 100,
            TemplateLevel: 1, TemplateAiClientId: 1, CandidateAiMovement: movement, TemplateAttackRange: 2,
            TemplateCategory: 1, TemplateFlags: 0, CandidateModelBounds: bounds);
        var source = new SceneBiologyPlacement("1", 1, 0, definition.ClientId, "1", 10, 10, definition,
            null, Enumerable.Repeat("0", 30).ToArray(), null, new(8, 30, 1, 0, 0, 1, [], false));
        return WithRoute(source);
    }

    private static SceneBiologyPlacement WithId(SceneBiologyPlacement source, uint id) =>
        source with { ClientKey = id.ToString(CultureInfo.InvariantCulture), ClientId = id, SourceRow = checked((int)id) };

    private static SceneBiologyPlacement WithRoute(SceneBiologyPlacement source, int mode = 3,
        int eventCandidate = 0, int walkRun = 0, int x = 14)
    {
        var fields = Enumerable.Repeat("0", 115).ToArray(); fields[0] = "1";
        fields[1] = x.ToString(CultureInfo.InvariantCulture); fields[2] = "14";
        fields[6] = eventCandidate.ToString(CultureInfo.InvariantCulture); fields[7] = walkRun.ToString(CultureInfo.InvariantCulture);
        fields[8] = "14"; fields[9] = "10"; fields[113] = mode.ToString(CultureInfo.InvariantCulture);
        return source with { Patrol = new("1", 1, 0, fields, null) };
    }

    private sealed class ManualClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(TimeSpan amount) => timestamp += amount.Ticks;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
