using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class SharedSceneGeneratorTests
{
    public static Task Run()
    {
        VerifyPopulationAndDeathHandoff();
        VerifyBirthClockAndPlanIsolation();
        VerifySuspendAndBossRetention();
        VerifyBoundedHistory();
        VerifyEventProducers();
        VerifyCanonicalOrdinaryPopulation();
        return Task.CompletedTask;
    }

    private static void VerifyEventProducers()
    {
        foreach (var placementId in new uint[] { 7, 19 })
        {
            var events = new Dictionary<uint, SceneEventProgram>
            {
                [44] = new("Synthetic", 44, [new([], [new SceneEventStateChange(98, true)])]),
                [41] = new("Synthetic", 41, [new([], [new SceneTriggerEvent(42, 2)])]),
                [42] = new("Synthetic", 42, [new([], [new SceneEventStateChange(99, true)])]),
                [43] = new("Synthetic", 43, [new([new ScenePlayerEventCondition("Event_If_Level", 1, 1, 0)], [new SceneEventStateChange(99, false)]),
                    new([], [new ScenePlayerBuff(45320, 0, 100), new SceneEventStateChange(98, true)]),
                    new([], [new SceneEventStateChange(99, false)])])
            };
            var initial = new Dictionary<uint, bool> { [41] = true, [42] = true, [43] = true, [44] = true, [98] = false, [99] = false };
            var lifecycle = new SceneGeneratorLifecycle(43, 0, null)
            { Hooks = new Dictionary<int, SceneGeneratorEventGraph> { [11] = new(8, 41, events, initial), [10] = new(8, 43, events, initial) } };
            var placement = Placement(1, 60) with { PlacementId = placementId, GeneratorLifecycle = lifecycle };
            var clock = new Clock(); var world = new SharedSceneInstance(new("Synthetic"), [placement], clock);
            var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
            clock.Set(1); world.Snapshot();
            Require(!world.EvaluatePlayerSceneCondition(lease, new SceneEventStateCondition(99, true)), "Birth trigger ran before its deadline.");
            clock.Set(2); world.Snapshot();
            Require(world.EvaluatePlayerSceneCondition(lease, new SceneEventStateCondition(99, true)), "Birth callback did not execute its delayed world branch.");
            var actor = Biology(world).Single();
            Require(world.TryDamage(lease, actor.ActorId, 100, 1000).Accepted, "Producer fixture did not die.");
            clock.Set(3); world.Snapshot();
            var attempts = 0;
            try { world.PersistProducedPlayerEvents(lease, _ => { attempts++; throw new IOException("durable checkpoint unavailable"); }); }
            catch (IOException) { }
            Require(attempts == 1, "Death producer omitted the exact killer lease.");
            Require(world.PersistProducedPlayerEvents(lease, roots => Require(roots.SequenceEqual(new ItemSceneEventReference[] { new(8, 43) }),
                "Producer retry lost or duplicated the death root.")), "Failed producer persistence was discarded.");
            Require(!world.PersistProducedPlayerEvents(lease, _ => throw new Exception("Duplicate producer delivery")), "Death produced twice.");
            // An old killer incarnation must not send a delayed death callback
            // to a newly registered connection that reuses the same actor ID.
            clock.Set(63); var next = Biology(world).Single();
            world.TryDamage(lease, next.ActorId, 100, 1000); world.UnregisterPlayer(lease);
            var replacement = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
            clock.Set(64); world.Snapshot();
            Require(!world.PersistProducedPlayerEvents(replacement, _ => throw new Exception("Stale killer routed to replacement")),
                "Death callback rebound to a newer player lease.");
            Require(!world.EvaluatePlayerSceneCondition(replacement, new SceneEventStateCondition(98, true))
                && !world.EvaluatePlayerSceneCondition(replacement, new SceneEventStateCondition(99, true)),
                "Node fallback fabricated a player buff success or lost its following world branch.");
            var combatClock = new Clock();
            var combatLifecycle = lifecycle with { Hooks = new Dictionary<int, SceneGeneratorEventGraph>
                { [27] = new(8, 44, events, initial), [12] = new(8, 41, events, initial) } };
            var combatWorld = new SharedSceneInstance(new("Synthetic"), [placement with
                { GeneratorLifecycle = combatLifecycle, AiProfile = new(1, 2, 2, 1, 10,
                    SceneOrdinaryAiGuardDefault.Unknown, SceneOrdinaryAiReturnPolicy.GroupNoneBirth, new(false, false, false, false, false)) }], combatClock);
            var fighter = combatWorld.RegisterPlayer(1, 1, new(10, 10), 100, 100);
            var enemy = Biology(combatWorld).Single();
            Require(combatWorld.TryDamage(fighter, enemy.ActorId, 1, 1000).Accepted, "Combat producer fixture refused damage.");
            Require(combatWorld.EvaluatePlayerSceneCondition(fighter, new SceneEventStateCondition(98, true)),
                "First combat did not execute its node event.");
            Require(!combatWorld.PersistProducedPlayerEvents(fighter, _ => throw new Exception("Node event acquired player context")),
                "First combat incorrectly selected a player recipient.");
            combatWorld.TryApplyPlayerSceneState(fighter, new SceneEventStateChange(98, false));
            combatWorld.Snapshot();
            Require(!combatWorld.PersistProducedPlayerEvents(fighter, _ => throw new Exception("Combat repeated every tick")), "First combat repeated.");
            combatWorld.MovePlayer(fighter, new(1000, 1000));
            for (var second = 1; second <= 12; second++) { combatClock.Set(second); combatWorld.Snapshot(); }
            Require(combatWorld.EvaluatePlayerSceneCondition(fighter, new SceneEventStateCondition(99, true)),
                "Return completion did not produce the node event and delayed child.");
            combatWorld.MovePlayer(fighter, new(10, 10)); combatWorld.TryDamage(fighter, enemy.ActorId, 1, 1000);
            Require(!combatWorld.EvaluatePlayerSceneCondition(fighter, new SceneEventStateCondition(98, true)),
                "First combat incorrectly reset for the same monster incarnation.");
        }
    }

    private static void VerifyCanonicalOrdinaryPopulation()
    {
        var database = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(database)) throw new InvalidOperationException("Canonical population validation requires the current reference database.");
        var map = new ClientSceneCatalog(database,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388").GetMap(2)!;
        // Source IDs here are assertions about the installed sample, never runtime eligibility.
        var expected = new Dictionary<uint, int>
        { [40323] = 14, [40324] = 16, [40325] = 16, [40326] = 5, [40327] = 5, [40328] = 15, [40329] = 13, [40330] = 10 };
        var sources = map.Biology.Where(s => expected.ContainsKey(s.BiologyClientId)).ToArray();
        var clock = new Clock();
        var world = ZoneSceneRuntime.CreateSharedScene(map with { Biology = sources }, clock).World;
        var initial = Biology(world);
        Require(initial.Length == 94 && expected.All(p => initial.Count(a => a.BiologyId == p.Key) == p.Value)
            && world.ReadGeneratorStates().Count == 32,
            "Canonical ordinary population did not reach resource capacities or a placement lacked death replenishment.");
        var rabbitSource = sources.First(s => s.BiologyClientId == 40323);
        var rabbitActors = initial.Where(a => a.PlacementId == rabbitSource.ClientId).ToArray();
        var lease = world.RegisterPlayer(1, 1, rabbitActors[0].Position, 100, 100);
        var view = new LocalSceneState(lease.ActorId, new(SpawnRadius: 1000, DespawnRadius: 1200));
        view.Advance(world.Snapshot(), rabbitActors[0].Position);
        foreach (var actor in rabbitActors.Take(2))
            Require(world.TryDamage(lease, actor.ActorId, actor.CurrentHp, 1000).Change?.Death is not null,
                "Canonical rabbit kill failed.");
        clock.Set(.499);
        Require(world.ReadGeneratorStates()[rabbitSource.ClientId!.Value].CurrentAmount == 4,
            "Ordinary death freed population before the cleanup deadline.");
        clock.Set(.5);
        var first = Biology(world);
        Require(first.Count(a => a.BiologyId == 40323) == 13 && first.All(a => a.CurrentHp > 0),
            "Zero-second cleanup did not replenish its first missing actor.");
        var changes = view.Advance(world.Snapshot(), rabbitActors[0].Position);
        Require(changes.Removed.Count == 2 && changes.Spawned.Count == 1,
            "Same-placement AOI did not remove both deaths and publish a distinct replacement.");
        clock.Set(1.499);
        Require(Biology(world).Length == 93, "Remaining population bypassed the 1-second repeat floor.");
        clock.Set(1.5);
        var restored = Biology(world);
        Require(restored.Length == 94 && restored.Count(a => a.BiologyId == 40323) == 14
            && restored.Where(a => !initial.Any(old => old.ActorId == a.ActorId)).All(a => a is { CurrentHp: 140, MaxHp: 140, Level: 3 })
            && world.ReadGeneratorStates()[rabbitSource.ClientId.Value] is { CurrentAmount: 4, NextDueAt: null },
            "Rabbit replenishment did not restore full HP/quantity with fresh IDs and cancel its full timer.");
        var delayed = restored.Single(a => a.PlacementId == 140);
        world.MovePlayer(lease, delayed.Position);
        Require(world.TryDamage(lease, delayed.ActorId, delayed.CurrentHp, 1000).Change?.Death is not null,
            "Canonical single non-mode3 death failed.");
        clock.Set(2);
        Require(world.ReadGeneratorStates()[140] is { CurrentAmount: 0, NextDueAt: { } due } && due == TimeSpan.FromSeconds(22),
            "Single ordinary patrol did not retain its resource 20-second delay.");
        clock.Set(21.999);
        Require(!Biology(world).Any(a => a.PlacementId == 140), "Single ordinary patrol replenished early.");
        clock.Set(22);
        Require(Biology(world).Single(a => a.PlacementId == 140) is { CurrentHp: 203, Level: 5 } fresh && fresh.ActorId != delayed.ActorId,
            "Single ordinary patrol did not replenish at its own deadline with a fresh identity.");
        Console.WriteLine("PASS canonical ordinary population: 32 generators, 94 actors; rabbit14, simultaneous deaths 0.5s/1.5s; single patrol cleanup+20s.");
    }

    private static void VerifyPopulationAndDeathHandoff()
    {
        var clock = new Clock();
        var world = World(clock, 3, 3);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var initial = Biology(world);
        Require(initial.Length == 3 && initial.Select(actor => actor.ActorId).Distinct().Count() == 3
            && initial.Select(actor => actor.PlacementId).Distinct().Single() == 7
            && initial.Select(actor => actor.Position).SequenceEqual(new ScenePoint[] { new(20, 10), new(30, 10), new(40, 10) }),
            "Initial bulk birth lost source identity, capacity, independent IDs or mode3 slot order.");
        Require(world.ReadGeneratorStates()[7] is { CurrentAmount: 3, NextDueAt: null },
            "A full generator retained a repeat timer.");
        var view = new LocalSceneState(lease.ActorId);
        Require(view.Advance(world.Snapshot(), new(10, 10)).Spawned.Count == 3,
            "AOI collapsed several actors with the same placement ID.");
        Require(world.TryDamage(lease, initial[0].ActorId, 100, 100).Change?.Death is not null,
            "The first generator incarnation did not die.");
        clock.Set(.499);
        Require(world.ReadGeneratorStates()[7].CurrentAmount == 3 && Biology(world).Length == 3,
            "HP zero released generator capacity before the death notification phase.");
        clock.Set(.5);
        Require(world.ReadGeneratorStates()[7] is { CurrentAmount: 2, NextDueAt: { } due }
            && due == TimeSpan.FromSeconds(3.5) && Biology(world).Length == 2,
            "Phase0 did not hand off exactly one slot and arm death+RebornSeconds.");
        for (var i = 0; i < 4; i++) world.ReadBiologyDeathNotifications();
        Require(world.ReadGeneratorStates()[7].CurrentAmount == 2,
            "Repeated observation consumed the same birth ticket more than once.");
        clock.Set(3.499);
        Require(Biology(world).Length == 2, "Generator replacement ran before its deadline.");
        clock.Set(3.5);
        var replaced = Biology(world);
        var fresh = replaced.Single(actor => initial.All(old => old.ActorId != actor.ActorId));
        Require(replaced.Length == 3 && fresh is { Position: { X: 10, Y: 10 }, CurrentHp: 100, MaxHp: 100 }
            && fresh.ActorId > initial.Max(actor => actor.ActorId)
            && world.ReadGeneratorStates()[7].CurrentAmount == 3,
            "Rebirth reused an actor ID, HP or retired slot instead of selecting the next free slot.");
        var changes = view.Advance(world.Snapshot(), new(10, 10));
        Require(changes.Removed.SequenceEqual([initial[0].ActorId]) && changes.Spawned.Single().ActorId == fresh.ActorId,
            "A shared placement's replacement did not remove the old view and spawn a new actor.");
        var prior = world.ReadGeneratorStates();
        Require(world.UnregisterPlayer(lease), "Observer fixture could not leave.");
        clock.Set(100);
        Require(Biology(world).Length == 3 && prior[7].CurrentAmount == 3,
            "Unobserved time changed full population or mutated a returned state snapshot.");
    }

    private static void VerifyBirthClockAndPlanIsolation()
    {
        var clock = new Clock();
        var route = new ScenePatrolRoute(3, Array.AsReadOnly(new ScenePatrolSlot[]
            { new(0, new(10, 20), 0, 0), new(1, new(20, 10), 0, 0), new(2, new(30, 10), 0, 0) }));
        var placement = Placement(1, 3) with { PatrolEnabled = true, PatrolRoute = route, WalkSpeed = 1, RunSpeed = 1 };
        var world = new SharedSceneInstance(new("Synthetic", 2), [placement], clock);
        var old = Biology(world).Single();
        var lease = world.RegisterPlayer(1, 1, old.Position, 100, 100);
        world.TryDamage(lease, old.ActorId, 100, 1000);
        clock.Set(100);
        world.Snapshot(); // actual late phase0; replacement deadline=103
        clock.Set(103);
        var fresh = Biology(world).Single();
        Require(fresh.ActorId != old.ActorId && fresh.Position == new ScenePoint(30, 10)
            && fresh.PatrolMotion is { Goal: { X: 20, Y: 10 }, IsMoving: true },
            "A late-born patrol replayed the old map clock or inherited the previous incarnation.");
        clock.Set(104);
        Require(Biology(world).Single().Position == new ScenePoint(29, 10),
            "New patrol did not advance from its own birth epoch.");
        Require(world.TryDamage(lease, old.ActorId, 1, 1000).Error == SceneDamageError.UnknownTarget,
            "An old actor ID addressed its replacement.");
        Require(world.TryBeginOrdinaryAttack(old.ActorId, lease, [TimeSpan.Zero], out _) == SceneOrdinaryAttackError.UnknownAttacker,
            "A retired actor could reserve a future attack against the fresh population.");
    }

    private static void VerifySuspendAndBossRetention()
    {
        var clock = new Clock();
        var world = World(clock, 1, 3, boss: true);
        var old = Biology(world).Single();
        var lease = world.RegisterPlayer(1, 1, old.Position, 100, 100);
        Require(world.TrySuspendGenerator(7) && Biology(world).Single() == old,
            "Suspend cleared existing biology instead of cancelling future generation.");
        world.TryDamage(lease, old.ActorId, 100, 1000);
        clock.Set(.5);
        Require(world.ReadGeneratorStates()[7] is { CurrentAmount: 0, Enabled: false, NextDueAt: null }
            && world.ReadBiologyDeaths().Single().Phase == SceneBiologyDeathPhase.CorpseRetention,
            "A suspended Boss notification rearmed births or waited for corpse removal to release its slot.");
        Require(world.TryResumeGenerator(7), "A valid generator could not resume.");
        var fresh = Biology(world).Single(actor => actor.IsAlive);
        Require(Biology(world).Length == 2 && fresh.ActorId != old.ActorId
            && world.ReadGeneratorStates()[7].CurrentAmount == 1,
            "Resume failed to create a new incarnation alongside the retained Boss corpse.");
        Require(world.TrySuspendGenerator(7) && world.TryResumeGenerator(7)
            && world.ReadGeneratorStates()[7] is { Enabled: false, CurrentAmount: 1 },
            "Resume enabled a full suspended generator contrary to the candidate rule.");
        clock.Set(30.5);
        Require(Biology(world).Single() == fresh && world.ReadGeneratorStates()[7].CurrentAmount == 1,
            "Boss phase1 released the already completed birth ticket a second time.");
        Require(!world.TrySuspendGenerator(99) && !world.TryResumeGenerator(99),
            "Generator controls accepted an unknown source.");
    }

    private static void VerifyBoundedHistory()
    {
        var clock = new Clock();
        var world = World(clock, 1, 0);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        SceneBiologyDeathRecord? first = null;
        var previousId = 0u;
        for (var i = 0; i < 2050; i++)
        {
            var actor = Biology(world).Single();
            Require(actor.ActorId > previousId, "A long-lived generator recycled a negative actor ID.");
            previousId = actor.ActorId;
            world.TryDamage(lease, actor.ActorId, 100, 1000);
            clock.Set((i + 1) * .5);
            world.Snapshot();
            first ??= world.ReadBiologyDeaths().First();
        }
        Require(world.ReadBiologyDeaths().Count == 2048 && world.Snapshot().RetiredBiology?.Count == 2048
            && first is { Phase: SceneBiologyDeathPhase.Removed, Death.Sequence: 1 }
            && world.ReadBiologyDeaths().All(record => record.Death.Sequence > 2)
            && Biology(world).Length == 1 && world.ReadGeneratorStates()[7].CurrentAmount == 1,
            "Repeated zero-delay rebirth leaked terminal history or lost its live population.");
    }

    private static SharedSceneInstance World(Clock clock, int max, int delay, bool boss = false) =>
        new(new("Synthetic"), [Placement(max, delay, boss)], clock);

    private static LocalScenePlacement Placement(int max, int delay, bool boss = false) =>
        new(7, 40323, new(99, 99), IsOffensiveTarget: true, InitialMaxHp: 100, InitialLevel: 3,
            DeathCleanupProfile: new(boss), GeneratorProfile: new(max, delay, true,
                Array.AsReadOnly(new SceneGeneratorSlot[]
                { new(0, new(10, 10)), new(3, new(20, 10)), new(8, new(30, 10)), new(15, new(40, 10)) })));

    private static SharedSceneActor[] Biology(SharedSceneInstance world) =>
        world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();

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
