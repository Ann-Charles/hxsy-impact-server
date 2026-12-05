using Impact.Server.Domain;

internal static class SceneBiologyEffectRetirementTests
{
    public static Task Run()
    {
        VerifyOrdinaryDeath();
        VerifyGeneratorClear();
        VerifyActivityClose();
        return Task.CompletedTask;
    }

    private static void VerifyOrdinaryDeath()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [Placement(1), Placement(2)], clock);
        world.UseScheduledSnapshots();
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var binding = Bind(world, player);
        var dead = binding.Biology[0]; var living = binding.Biology[1];
        var stale = binding.Runtime.PrepareOwnerRegistrations([]);
        Require(world.TryDamage(player, dead.ActorId, 100, 10).Accepted, "Retirement fixture did not die.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        world.AdvanceScheduledFrame();
        VerifyRetiredInSameFrame(world, binding.Runtime, stale, [dead], [binding.Player, living]);
        Require(world.Snapshot().RetiredBiology!.Any(actor => actor.ActorId == dead.ActorId)
            && world.ReadBiologyDeaths().Single().Phase == SceneBiologyDeathPhase.Removed,
            "Immediate effect-owner retirement discarded the immutable death evidence.");
    }

    private static void VerifyGeneratorClear()
    {
        var clock = new Clock();
        var generator = new SceneGeneratorProfile(1, 60, true, [new(0, new(0, 0))]);
        var clearOther = new SceneEventProgram("S002", 1, [new([], [new SceneGeneratorControl(2, false, true)])]);
        var first = Placement(1) with { GeneratorProfile = generator, GeneratorLifecycle = new(1, 0, clearOther) };
        var second = Placement(2) with { GeneratorProfile = generator };
        var world = new SharedSceneInstance(new("S002"), [first, second], clock);
        world.UseScheduledSnapshots();
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var binding = Bind(world, player);
        var dead = binding.Biology[0];
        var stale = binding.Runtime.PrepareOwnerRegistrations([]);
        Require(world.TryDamage(player, dead.ActorId, 100, 10).Accepted, "Generator retirement fixture did not die.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        world.AdvanceScheduledFrame();
        VerifyRetiredInSameFrame(world, binding.Runtime, stale, binding.Biology, [binding.Player]);
        Require(world.Snapshot().Actors.All(actor => actor.Kind == SceneActorKind.Player)
            && world.ReadBiologyDeaths().Count == 1,
            "Generator clear kept a live actor or manufactured a reward death for the cleared actor.");
    }

    private static void VerifyActivityClose()
    {
        var clock = new Clock();
        var schedules = new Dictionary<string, SceneActivitySchedule> { ["fixture"] = new(true) };
        var policy = new SceneActivityPolicy([new("fixture", 2, 40323)], () => schedules, "Explicit retirement fixture");
        var world = new SharedSceneInstance(new("S002"), [Placement(1)], clock);
        world.ConfigureActivities(policy, [new("fixture", Placement(2))]);
        world.UseScheduledSnapshots();
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var binding = Bind(world, player);
        var stale = binding.Runtime.PrepareOwnerRegistrations([]);
        schedules.Clear();
        clock.Advance(TimeSpan.FromMilliseconds(100));
        world.AdvanceScheduledFrame();
        VerifyRetiredInSameFrame(world, binding.Runtime, stale, [binding.Biology[1]], [binding.Player, binding.Biology[0]]);
        Require(world.ReadBiologyDeaths().Count == 0,
            "Closing an activity manufactured a combat death while retiring its effect owner.");
    }

    private static (CandidateCombatEffectRuntime Runtime, CombatEffectEntity Player, CombatEffectEntity[] Biology)
        Bind(SharedSceneInstance world, ScenePlayerLease player)
    {
        var own = new CombatEffectEntity(player.ActorId, player.Token);
        var biology = world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology)
            .OrderBy(actor => actor.PlacementId).Select(actor =>
            {
                Require(world.TryGetBiologyCombatTarget(player, actor.ActorId, out var target), "Fixture biology lease is unavailable.");
                return new CombatEffectEntity(actor.ActorId, target!.Incarnation);
            }).ToArray();
        Require(biology.Length == 2, "Retirement fixture did not create two independent biology owners.");
        var runtime = new CandidateCombatEffectRuntime(_ => new(null, "No command lookup is needed for empty registration"),
            (_, _, _) => null, _ => 0);
        Require(world.TryEnsureCombatEffectOwners(runtime, biology.Append(own)), "The real scene effect registration failed.");
        return (runtime, own, biology);
    }

    private static void VerifyRetiredInSameFrame(SharedSceneInstance world, CandidateCombatEffectRuntime runtime,
        CandidateEffectBatchProposal stale, IReadOnlyList<CombatEffectEntity> removed, IReadOnlyList<CombatEffectEntity> retained)
    {
        // Check the actual runtime before another frame can incidentally sweep
        // departed owners. Whole-proposal validation remains strict.
        Require(removed.All(owner => !runtime.RegisteredOwners.Contains(owner))
            && retained.All(runtime.RegisteredOwners.Contains) && !stale.CanCommit,
            "A retired incarnation survived in the effect registry or an old complete proposal remained valid.");
        var next = runtime.PrepareOwnerRegistrations([]);
        Require(next.ProposedKnownStates.Keys.All(owner => !removed.Contains(owner))
            && world.TryCommitCombatEffectState(next),
            "A departed effect owner blocked the next valid proposal for unrelated living owners in the same frame.");
    }

    private static LocalScenePlacement Placement(uint id) => new(id, 40323, new(0, 0),
        IsOffensiveTarget: true, InitialMaxHp: 100, InitialLevel: 1, DeathCleanupProfile: new(false));

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
