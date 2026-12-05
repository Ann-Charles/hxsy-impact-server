using System.Reflection;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestSceneRunLifetimeTests
{
    internal static async Task Verify()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the quest script-run evidence directory."));
        Directory.CreateDirectory(evidence);
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestSceneEventCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var root = catalog.GetForMap(2, 107).Graph ?? throw new InvalidDataException("Canonical entrance107 unavailable.");
        var branch = root.Events[107].Branches.Single(value => value.Conditions.OfType<ScenePlayerEventCondition>()
            .Any(condition => condition is { Macro: "Event_If_MissionCheck", First: 26, Second: 3258 }));
        var transport = branch.Actions.OfType<ScenePlayerTransport>().Single();
        var progress = new Dictionary<uint, QuestProgress> { [3258] = new(3258, QuestStatus.Active, 1) };
        var source1 = Guid.NewGuid(); var source2 = Guid.NewGuid();
        var first = catalog.ResolveQuestRunInstance(branch, transport, progress, 2969, source1);
        var second = catalog.ResolveQuestRunInstance(branch, transport, progress, 2969, source2);
        Require(first > 0 && first < (1L << 53) && first != second
            && first == catalog.ResolveQuestRunInstance(branch, transport, progress, 2969, source1),
            "Actual transport source replay changed its namespace or new source reused the old run.");
        Require(first != catalog.ResolveQuestRunInstance(branch, transport, progress, 2970, source1), "Run namespace lost owner identity.");
        Require(catalog.ResolveQuestRunInstance(branch, transport, new Dictionary<uint, QuestProgress>(), 2969, source1) == 0
            && catalog.ResolveQuestRunInstance(branch, transport, new Dictionary<uint, QuestProgress>
                { [3258] = new(3258, QuestStatus.Completed, 2) }, 2969, source1) == 0,
            "A missing/completed task invented an active quest-run admission.");
        foreach (var other in root.Events[107].Branches.Where(value => !ReferenceEquals(value, branch)))
            Require(catalog.ResolveQuestRunInstance(other, other.Actions.OfType<ScenePlayerTransport>().Single(),
                new Dictionary<uint, QuestProgress> { [3255] = new(3255, QuestStatus.Active, 1) }, 2969, source1) == 0,
                "Another branch in the same event privatized the shared609 continuation.");
        Require(catalog.ResolveQuestRunInstance(branch, transport with { MapId = 2 }, progress, 2969, source1) == 0,
            "A CheckBuff node reference was ignored when classifying a different map.");
        Reject(() => ClientQuestSceneEventCatalog.QuestRunInstance(2969, Guid.Empty, transport.MapId, transport.AreaId, 3258));
        var clock = new Clock();
        var registry = new LocalSceneRegistry(2, scenes.GetMap, _ => new ScenePoint(138.055f, 93.7764f), clock: clock,
            maximumQuestRunInstances: 2);
        var shared = registry.Get(11074).Definition.World;
        var sharedLease = shared.RegisterPlayer(10, 10, new(150, 100), 100, 100);
        Require(shared.TryApplyPlayerSceneState(sharedLease, new SceneEventStateChange(201, false)), "Shared-state setup failed.");
        var firstWorld = registry.Get(11074, first).Definition.World;
        registry.BindQuestRunSource(11074, first, 2969, source1);
        registry.BindQuestRunSource(11074, first, 2969, source1);
        registry.BindQuestRunSource(11074, first, 2969, null);
        Reject(() => registry.BindQuestRunSource(11074, first, 2969, source2));
        Reject(() => registry.BindQuestRunSource(11074, first, 2970, source1));
        var restored = new LocalSceneRegistry(2, scenes.GetMap, _ => new ScenePoint(138.055f, 93.7764f),
            maximumQuestRunInstances: 1);
        restored.BindQuestRunSource(11074, first, 2969, null);
        restored.BindQuestRunSource(11074, first, 2969, null);
        Reject(() => restored.BindQuestRunSource(11074, first, 2969, source1));
        var firstLease = Open(firstWorld, 20, out var entrance);
        Require(firstWorld.TryApplyPlayerSceneState(firstLease, new SceneEventStateChange(201, false)), "First run state did not complete.");
        Require(firstWorld.DetachPlayer(firstLease), "First actor lease did not retire.");
        Require(ReferenceEquals(firstWorld, registry.Get(11074, first).Definition.World), "Saved-instance relog replaced the current run.");
        var reconnect = firstWorld.RegisterPlayer(21, 21, new(150, 100), 100, 100);
        Require(firstWorld.PreparePlayerSceneEvents(reconnect, entrance.InitialEventStates, entrance.Events.Values, 11074)
            && !firstWorld.EvaluatePlayerSceneCondition(reconnect, new SceneEventStateCondition(201, true)),
            "A same-source new lease reset the completed activation flag.");
        Require(firstWorld.DetachPlayer(reconnect), "Reconnect lease did not retire.");
        var secondWorld = registry.Get(11074, second).Definition.World;
        var secondLease = Open(secondWorld, 30, out _);
        Require(secondLease.Token != firstLease.Token && !ReferenceEquals(firstWorld, secondWorld)
            && secondWorld.EvaluatePlayerSceneCondition(secondLease, new SceneEventStateCondition(201, true)),
            "Fresh actual admission inherited the old owner/incarnation's disabled opening.");
        Require(!shared.EvaluatePlayerSceneCondition(sharedLease, new SceneEventStateCondition(201, true)),
            "Private run admission reset independently shared world progress.");
        var patrol = entrance.Events[203].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorPatrol>().Single();
        var beforePatrol = secondWorld.Snapshot();
        Apply(secondWorld, patrol);
        clock.Advance(30); secondWorld.Snapshot(); secondWorld.Snapshot();
        Require(!secondWorld.Snapshot().Actors.Any(actor => actor.PlacementId == 1), "Patrol arrival skipped the actual child delay.");
        clock.Advance(1.01);
        // AdvanceGenerators precedes event callbacks in an actual world turn.
        // Event205 arms the birth in this callback turn; the next turn owns it.
        var callbackTurn = secondWorld.Snapshot();
        var opened = secondWorld.Snapshot();
        var previous = firstWorld.Snapshot();
        var predicates = new { BossBorn = opened.Actors.Any(actor => actor.PlacementId == 1 && actor.BiologyId == 55720 && actor.IsAlive),
            OldActorCleared = !opened.Actors.Any(actor => actor.PlacementId == 3),
            PreviousActorPreserved = previous.Actors.Any(actor => actor.PlacementId == 3) };
        var openingEvidence = new { predicates, CallbackPredicates = new
            { BossBorn = callbackTurn.Actors.Any(actor => actor.PlacementId == 1 && actor.BiologyId == 55720 && actor.IsAlive),
              OldActorCleared = !callbackTurn.Actors.Any(actor => actor.PlacementId == 3) },
            BeforePatrol = Compact(beforePatrol), CallbackTurn = Compact(callbackTurn), Opened = Compact(opened),
            Previous = Compact(previous), FirstKey = firstWorld.Key, SecondKey = secondWorld.Key,
            FirstGenerators = firstWorld.ReadGeneratorStates(), SecondGenerators = secondWorld.ReadGeneratorStates() };
        await File.WriteAllTextAsync(Path.Combine(evidence, "quest-scene-run-opening-snapshots.json"),
            JsonSerializer.Serialize(openingEvidence, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("OPENING " + JsonSerializer.Serialize(predicates));
        Require(predicates.BossBorn && predicates.OldActorCleared && predicates.PreviousActorPreserved,
            "Patrol→204→205 generation crossed run namespaces or failed after reentry.");
        secondWorld.EnableMapSceneEventProduction(); secondWorld.SetMapSceneEventProductionAllowance(secondLease, 32);
        var boss = opened.Actors.Single(actor => actor.PlacementId == 1);
        var killed = secondWorld.TryDamage(secondLease, boss.ActorId, boss.CurrentHp, 1000);
        Require(killed.Accepted && killed.Change?.AfterHp == 0, "Component HP death failed to reach the canonical producer.");
        var death = secondWorld.PeekMapProducedSceneEvents(secondLease).Single(value => value.EventId == 301);
        Require(death.Owner == secondLease && death.ProducerIncarnation != Guid.Empty
            && firstWorld.PeekMapProducedSceneEvents(firstLease).Count == 0,
            "Canonical death producer lost exact run owner/incarnation or leaked into the old run.");
        var run3 = ClientQuestSceneEventCatalog.QuestRunInstance(2969, Guid.NewGuid(), 11074, 21, 3258);
        RejectCapacity(() => registry.Get(11074, run3));
        Require(ReferenceEquals(secondWorld, registry.Get(11074, second).Definition.World)
            && ReferenceEquals(shared, registry.Get(11074).Definition.World), "Capacity refusal replaced an existing current/shared world.");
        var tasks = CharacterQuestAssetState.Empty;
        var destination = catalog.Transports.Get(11074, 21).Destination!;
        var proposal = SceneTransferStore.PlanFixedMemory(tasks, source1, destination, first, 1000);
        var replay = SceneTransferStore.PlanFixedMemory(proposal.Quests, source1, destination, first, 1000);
        Require(replay == proposal, "Original transport fixed-body replay changed the stored instance/location.");
        Reject(() => SceneTransferStore.PlanFixedMemory(proposal.Quests, source1, destination, second, 1000));
        var workers = await VerifyWorkerStop();
        var result = new { Result = "PASS", Policy = "current-data local candidate; accepted branch only", Map = transport.MapId,
            source1, source2, FirstInstance = first, SecondInstance = second, DeathSource = death.SourceId,
            DeathOwner = death.Owner, DeathProducer = death.ProducerIncarnation, Capacity = 2, workers,
            Claim = "actual SharedScene two-source component; no PG write/login/real-client combat or GUI acceptance" };
        await File.WriteAllTextAsync(Path.Combine(evidence, "quest-scene-run-lifetime.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(result));

        ScenePlayerLease Open(SharedSceneInstance world, uint actor, out QuestSceneEventGraph graph)
        {
            graph = catalog.GetForMap(11074, 201).Graph!;
            var lease = world.RegisterPlayer(actor, actor, new(150, 100), 100, 100);
            Require(world.PreparePlayerSceneEvents(lease, graph.InitialEventStates, graph.Events.Values, 11074), "Canonical run preparation failed.");
            return lease;
        }
    }

    private static async Task<object> VerifyWorkerStop()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var key = new object(); var count = 0; var active = 0; var overlap = 0;
        await using var workers = new SceneTickScheduler<object>(_ => TimeSpan.FromMilliseconds(1), _ =>
        {
            if (Interlocked.Increment(ref active) > 1) Interlocked.Exchange(ref overlap, 1);
            var current = Interlocked.Increment(ref count);
            if (current == 1) { entered.TrySetResult(); release.Wait(TimeSpan.FromSeconds(5)); }
            else resumed.TrySetResult();
            Interlocked.Decrement(ref active);
        }, (_, error) => throw new InvalidOperationException("Unexpected worker failure.", error), CancellationToken.None);
        workers.EnsureStarted(key); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var stopping = workers.StopAsync(key);
        Require(!stopping.IsCompleted && workers.EnsureStarted(key), "Stop did not retain the running callback/restart request.");
        release.Set(); await stopping.WaitAsync(TimeSpan.FromSeconds(5));
        await resumed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await workers.StopAsync(key).WaitAsync(TimeSpan.FromSeconds(5));
        var stoppedCount = Volatile.Read(ref count);
        Require(workers.WorkerCount == 0 && overlap == 0, "Cold run retained a timer or reconnect overlapped its old callback.");
        return new { StoppedWorkerCount = workers.WorkerCount, TickCount = stoppedCount, Overlap = overlap };
    }

    private static void Apply(SharedSceneInstance world, SceneEventAction action)
    {
        var method = typeof(SharedSceneInstance).GetMethod("ApplyGeneratorEventAction", BindingFlags.Instance | BindingFlags.NonPublic)!;
        try { Require((bool)method.Invoke(world, [action])!, "Canonical generator action rejected."); }
        catch (TargetInvocationException error) when (error.InnerException is { } cause) { throw cause; }
    }
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Unqualified fixed source accepted."); }
    private static void RejectCapacity(Action action) { try { action(); } catch (IOException error) when (error.Message.Contains("capacity", StringComparison.Ordinal)) { return; } throw new InvalidOperationException("Unbounded private scene cache accepted."); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static object Compact(SharedSceneSnapshot snapshot) => new { snapshot.Elapsed, snapshot.Version,
        Actors = snapshot.Actors.Select(actor => new { actor.ActorId, actor.PlacementId, actor.BiologyId,
            actor.CurrentHp, actor.Position, actor.PatrolMotion, actor.AiState }), snapshot.PatrolStates, snapshot.GeneratorActions };
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(double seconds) => ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }
}
