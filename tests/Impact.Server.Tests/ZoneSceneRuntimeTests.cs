using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class ZoneSceneRuntimeTests
{
    private const ushort BarrierMessage = 65535;

    public static async Task Run()
    {
        await VerifyPendingDeathPublication();
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(Map(), clock,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, PatrolSpeed: 1));
        var firstLease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var first = await Transport.Open(scene, firstLease);
        Require(await first.Refresh(), "The initial player lease was rejected.");
        var initialPackets = await first.Drain();
        Require(initialPackets.Count == 2 && Id(initialPackets[0]) == SceneEntityPackets.SpawnMessage,
            "Moving birth must publish its current position before the native goal command.");
        var initial = Spawn(initialPackets[0]);
        var initialMotion = Move(initialPackets[1]);
        Require(initial.Position == new ScenePoint(10, 10) && initial.CurrentHp == 1 && initial.MaxHp == 1,
            "The initial wire spawn did not carry the shared actor snapshot.");
        Require(initialMotion.ActorId == initial.ActorId && initialMotion.Position == new ScenePoint(14, 10),
            "The initial selector did not publish slot 1 as the native goal.");
        Require(SpawnSpeed(initialPackets[0]) == 1,
            "Birth movement speed disagreed with the actor's candidate walk speed.");

        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await first.Refresh(), "An active view stopped publishing.");
        Require((await first.Drain()).Count == 0,
            "An unchanged goal was replaced by a small-step native movement command.");
        var progressed = scene.World.Snapshot().Actors.Single(actor => actor.ActorId == initial.ActorId);
        Require(progressed.Position == new ScenePoint(12, 10),
            "The shared patrol did not integrate actual elapsed seconds.");

        // A late connection must see that same live ID and patrol phase, not a new per-login scene.
        var secondLease = scene.World.RegisterPlayer(2, 2, new(14, 10), 10, 10);
        await using var second = await Transport.Open(scene, secondLease);
        Require(await second.Refresh(), "The late player lease was rejected.");
        var latePackets = await second.Drain();
        Require(latePackets.Count == 2 && Id(latePackets[0]) == SceneEntityPackets.SpawnMessage,
            "A late observer did not receive birth before the live native goal.");
        var late = Spawn(latePackets[0]);
        Require(late.ActorId == initial.ActorId && late.Position == progressed.Position
            && Move(latePackets[1]).Position == initialMotion.Position,
            "A second connection restarted patrol or assigned a different live actor ID.");
        Require(scene.World.Snapshot().Actors.Count(actor => actor.Kind == SceneActorKind.Biology) == 1,
            "Publishing to two connections duplicated authoritative actors.");

        first.Runtime.Observe(new(100, 100));
        Require(await first.Refresh(), "The first lease unexpectedly expired.");
        Removed((await first.Drain()).Single(), initial.ActorId);
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == initial.ActorId)
                is { IsAlive: true, PatrolMotion.IsMoving: true },
            "An alive AOI exit stopped authoritative movement or killed the shared actor.");
        Require(await second.Refresh() && (await second.Drain()).Count == 0,
            "Leaving one view despawned the actor or repeated its spawn in another connection.");

        first.Runtime.Observe(new(10, 10));
        Require(await first.Refresh() && (await first.Drain()).Count == 0,
            "Re-entry bypassed the connection's native fade delay.");
        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await first.Refresh(), "The first lease unexpectedly expired on return.");
        var returned = Spawn((await first.Drain()).Single());
        Require(returned.ActorId == initial.ActorId && returned.Position == new ScenePoint(14, 10),
            "Re-entry recreated authoritative state or reset patrol position.");
        Require(await second.Refresh(), "The second view unexpectedly expired.");
        Stopped((await second.Drain()).Single(), initial.ActorId, returned.Position);
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == initial.ActorId).Position == returned.Position
            && await second.Refresh() && (await second.Drain()).Count == 0,
            "Arrival repeated its stop or two views disagreed about authoritative position.");

        var death = scene.World.TryDamage(secondLease, initial.ActorId, 1, 10);
        Require(death.Accepted && death.Change is { AfterHp: 0 }, "The authoritative test damage did not kill its target.");
        Require(await first.Refresh() && await second.Refresh(), "An active lease was lost after target death.");
        DeathPackets(await first.Drain(), initial.ActorId);
        DeathPackets(await second.Drain(), initial.ActorId);
        Require(!scene.World.TryDamage(secondLease, initial.ActorId, 1, 10).Accepted,
            "A dead target accepted another damage transition.");
        Require(await first.Refresh() && await second.Refresh()
            && (await first.Drain()).Count == 0 && (await second.Drain()).Count == 0,
            "An unchanged dead actor repeated HP damage or removal in a connection view.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await first.Refresh() && await second.Refresh(), "Death-window observers expired.");
        Removed((await first.Drain()).Single(), initial.ActorId);
        Removed((await second.Drain()).Single(), initial.ActorId);
        var thirdLease = scene.World.RegisterPlayer(3, 3, new(14, 10), 10, 10);
        await using var third = await Transport.Open(scene, thirdLease);
        Require(await third.Refresh() && (await third.Drain()).Count == 0,
            "A newly attached connection spawned an already dead shared actor.");

        var replacement = scene.World.RegisterPlayer(1, 1, new(200, 200), 10, 10);
        first.Runtime.Observe(new(10, 10));
        Require(!await first.Refresh() && (await first.Drain()).Count == 0,
            "A stale player lease continued publishing a replacement session's view.");
        Require(!await first.Runtime.IsVisibleAsync(initial.ActorId, CancellationToken.None),
            "A stale player lease retained an interactable connection visibility membership.");
        Require(scene.World.TrySnapshot(replacement, out var current) && current.Player.Position == new ScenePoint(200, 200),
            "A stale observer update moved the replacement player.");
        Require(!scene.World.UnregisterPlayer(firstLease), "A stale disconnect removed the replacement player.");
        scene.World.UnregisterPlayer(replacement);
        scene.World.UnregisterPlayer(secondLease);
        scene.World.UnregisterPlayer(thirdLease);
        await VerifyNativeGoalAndSpeedSwitch();
        await VerifyLateJoinShortArrival();
        await VerifyMovingDeath();
        await VerifyLateDeathCleanup();
        await VerifyBossCorpseVisibility();
        await VerifySharedReturnRecovery();
        await VerifyStaticObjectAndConditionalBirth();
        await VerifyHotOperatingView();
        await VerifyCanonicalTemplateAttributes();
        await VerifySpecialTemplateLevelWire();
        await VerifyOwnHealthSynchronization();
        await VerifyGeneratorViews();
        VerifyCompilation();
    }

    private static async Task VerifyHotOperatingView()
    {
        using var directory = new SqliteTestDirectory("hot-view-tests");
        var path = Path.Combine(directory.Path, "business.db"); new CharacterStore(path).Initialize();
        await using var configuration = new ServerRuntimeConfiguration(path, false);
        var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "10210"; fields[1] = "N001001"; fields[10] = "3";
        var npc = new SceneBiologyDefinition(10210, "static fixture", null, "1", fields, 100, 1);
        var map = new SceneMapData(2, "hot view", "S002", [SceneTestData.Placement(1, npc, 10, 0), SceneTestData.Placement(2, npc, 50, 0)], [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map, new ManualClock(), runtimePolicy: () => configuration.Current.Runtime.ApplyTo(new()));
        var lease = scene.World.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        await using var transport = await Transport.Open(scene, lease);
        await transport.Refresh(); var initial = await transport.Drain();
        Require(initial.Count == 2 && initial.All(p => Id(p) == SceneEntityPackets.SpawnMessage), "Hot view fixture did not publish both initial actors.");
        var actors = scene.World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToArray();
        configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with { MaximumVisibleActors = 1, TickMilliseconds = 50 }, "live AOI cap"));
        await transport.Refresh(); var capped = await transport.Drain();
        Require(capped.Count == 1, "Hot AOI cap emitted unrelated updates.");
        Removed(capped.Single(), actors.Single(a => a.PlacementId == 2).ActorId);
        configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with { SpawnRadius = 5, DespawnRadius = 6 }, "live AOI radius"));
        await transport.Refresh(); var shrunk = await transport.Drain();
        Require(shrunk.Count == 1, "Hot AOI radius emitted unrelated updates.");
        Removed(shrunk.Single(), actors.Single(a => a.PlacementId == 1).ActorId);
        Require(scene.World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).SequenceEqual(actors),
            "Hot view changes recreated authoritative actors or changed HP/state.");
        directory.Complete();
    }

    private static async Task VerifyGeneratorViews()
    {
        var clock = new ManualClock();
        var map = Map();
        var source = map.Biology.Single();
        var fields = source.RawFields.ToArray(); fields[3] = "3"; fields[4] = "3";
        var patrolFields = source.Patrol!.RawFields.ToArray();
        patrolFields[15] = "10"; patrolFields[16] = "14";
        patrolFields[22] = "10"; patrolFields[23] = "10";
        foreach (var slot in new[] { 0, 1, 2, 3 }) patrolFields[4 + slot * 7] = "2";
        patrolFields[114] = "";
        var patrol = source.Patrol with { RawFields = patrolFields };
        source = source with
        {
            RawFields = fields,
            SpawnDefinition = SceneSpawnDefinition.FromSource(fields, 8),
            Patrol = patrol,
            Definition = source.Definition with { TemplateCategory = 0, TemplateMaxHp = 1 }
        };
        var scene = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [source], Patrols = [patrol] }, clock);
        Require(scene.PlacementCount == 1 && scene.World.CandidateGeneratorPlacementCount == 1,
            "The wire fixture did not qualify one definition with multiple generator actors.");
        var firstLease = scene.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var secondLease = scene.World.RegisterPlayer(2, 2, new(10, 10), 100, 100);
        await using var first = await Transport.Open(scene, firstLease);
        await using var second = await Transport.Open(scene, secondLease);
        Require(await first.Refresh() && await second.Refresh(), "Generator views rejected their player leases.");
        var firstInitial = await first.Drain();
        var secondInitial = await second.Drain();
        var births = firstInitial.Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).ToArray();
        Require(births.Length == 3 && births.Select(actor => actor.ActorId).Distinct().Count() == 3
            && secondInitial.Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).SequenceEqual(births),
            "Two encrypted connection views did not publish the same three distinct shared births.");
        var killed = scene.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology
            && actor.Position == new ScenePoint(10, 14));
        Require(scene.World.TryDamage(firstLease, killed.ActorId, 1, 100).Accepted,
            "Generator wire fixture could not kill its moving incarnation.");
        Require(await first.Refresh(), "First generator view expired after death.");
        DeathPackets(await first.Drain(), killed.ActorId, killed.Position);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        scene.World.Snapshot();
        clock.Advance(TimeSpan.FromSeconds(3));
        scene.World.Snapshot();
        var fresh = scene.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology
            && births.All(old => old.ActorId != actor.ActorId));
        Require(fresh.Position == new ScenePoint(14, 14) && fresh.CurrentHp == 1,
            "Replacement wire fixture lost the selected point or fresh HP.");
        Require(await first.Refresh() && await second.Refresh(), "A replacement birth rejected an existing view.");
        var firstReplacement = await first.Drain();
        var secondReplacement = await second.Drain();
        Require(firstReplacement.Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).Single().ActorId == fresh.ActorId
            && secondReplacement.Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).Single().ActorId == fresh.ActorId,
            "Shared appearance lookup collapsed replacement actors by placement or reused the retired wire ID.");
        var delayedTerminal = secondReplacement.Where(packet => packet.Length >= 6
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == killed.ActorId).ToArray();
        DeathPackets(delayedTerminal, killed.ActorId, killed.Position);
        var firstTerminal = firstReplacement.Where(packet => packet.Length >= 6
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == killed.ActorId).ToArray();
        Removed(firstTerminal.Single(), killed.ActorId);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await second.Refresh(), "Delayed generator view expired after death animation.");
        var delayedRemoval = (await second.Drain()).Where(packet => packet.Length >= 6
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == killed.ActorId).ToArray();
        Removed(delayedRemoval.Single(), killed.ActorId);
        scene.World.UnregisterPlayer(firstLease);
        scene.World.UnregisterPlayer(secondLease);
    }

    private static async Task VerifyOwnHealthSynchronization()
    {
        var scene = ZoneSceneRuntime.CreateSharedScene(null, new ManualClock());
        var lease = scene.World.RegisterPlayer(1, 1, new(0, 0), uint.MaxValue, uint.MaxValue);
        await using var transport = await Transport.Open(scene, lease);
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "Initial player HP was applied again after its initial packet.");
        Require(scene.World.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _),
            "The owned HP fixture could not commit lethal state.");
        Require(await transport.Refresh(), "An active dead player lease could not publish HP.");
        var damage = await transport.Drain();
        Require(damage.Count == 5, "Unsigned player HP damage or its own death notification was lost.");
        HpDelta(damage[0], lease.ActorId, int.MinValue);
        HpDelta(damage[1], lease.ActorId, -int.MaxValue);
        Require(Id(damage[2]) == SceneEntityPackets.MoveMessage
            && Id(damage[3]) == ActorStatePackets.ControlFlagsMessage && Id(damage[4]) == PlayerDeathPackets.Message,
            "Own death did not follow HP with Stop/flags/player notification.");
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "An unchanged player HP snapshot repeated lethal damage.");
        Require(scene.World.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(0, uint.MaxValue, actor.MaxHp), out _),
            "The internal explicit HP-reset fixture failed.");
        Require(await transport.Refresh(), "The controlled HP-reset state did not publish.");
        var recovered = await transport.Drain();
        Require(recovered.Count == 4, "Unsigned recovery was not split without overflow or retained dead flags.");
        HpDelta(recovered[0], lease.ActorId, int.MaxValue);
        HpDelta(recovered[1], lease.ActorId, int.MaxValue);
        HpDelta(recovered[2], lease.ActorId, 1);
        Require(Id(recovered[3]) == ActorStatePackets.ControlFlagsMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(recovered[3].AsSpan(6)) == 0,
            "Explicit internal HP reset did not clear this view's death flag.");
        var replacement = scene.World.RegisterPlayer(1, 1, new(0, 0), 50, 100);
        Require(!await transport.Refresh() && (await transport.Drain()).Count == 0,
            "The previous connection published HP for a replacement login.");
        await using var newer = await Transport.Open(scene, replacement);
        Require(await newer.Refresh() && (await newer.Drain()).Count == 0,
            "A replacement connection inherited the old unsigned HP baseline.");
    }

    private static async Task VerifyCanonicalTemplateAttributes()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path))
        {
            Console.WriteLine("SKIP canonical S002 template HP/level: local sample is not installed.");
            return;
        }
        var catalog = new ClientSceneCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var map = catalog.GetMap(2) ?? throw new InvalidOperationException("Canonical S002 is missing.");
        Require(map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidTemplateMaxHp) == 26,
            "Canonical S002 fallback placement count changed without updating its evidence.");
        Require(map.Biology.All(row => row.Definition.TemplateLevel is > 0)
            && map.Issues.All(issue => issue.Kind is not (SceneLoadIssueKind.InvalidTemplateLevel
                or SceneLoadIssueKind.UnsupportedSpecialTemplateLevel)),
            "Canonical S002 ordinary template levels are missing or unexpectedly special.");
        var completeClock = new ManualClock();
        var completeScene = ZoneSceneRuntime.CreateSharedScene(map, completeClock);
        var completeActors = completeScene.World.Snapshot().Actors;
        // Current common event lifecycles admit two additional sources; ordinary
        // single-source respawn qualification also extends the generator population.
        Require(completeScene.PlacementCount == 411 && completeScene.SkippedPlacementCount == 48
            && completeScene.DeferredPlacementCount == 68 && completeScene.PatrolPlacementCount == 66
            && completeScene.World.TemplateHpFallbackPlacementCount == 26
            && completeScene.World.TemplateLevelFallbackPlacementCount == 0
            && completeActors.All(actor => actor.CurrentHp > 0 && actor.MaxHp > 0 && actor.Level > 0)
            && completeActors.Where(actor => actor.BiologyId == 40323).All(actor => actor.Level == 3)
            && completeActors.Count(actor => actor.BiologyId == 48365) == 3
            && completeActors.Where(actor => actor.BiologyId == 48365).All(actor => actor is { Level: 20, MaxHp: 74465 }),
            $"Canonical complete scene lost a usable placement, HP fallback or verified ordinary template level: placements={completeScene.PlacementCount}, skipped={completeScene.SkippedPlacementCount}, deferred={completeScene.DeferredPlacementCount}, patrol={completeScene.PatrolPlacementCount}, hpFallback={completeScene.World.TemplateHpFallbackPlacementCount}, levelFallback={completeScene.World.TemplateLevelFallbackPlacementCount}, actors={completeActors.Count}, ai={completeScene.World.CandidateAiPlacementCount}, generators={completeScene.World.CandidateGeneratorPlacementCount}.");
        completeClock.Advance(TimeSpan.FromMinutes(5));
        var advancedActors = completeScene.World.Snapshot().Actors.GroupBy(actor => actor.PlacementId)
            .ToDictionary(group => group.Key, group => group.First());
        var staticActors = completeActors.Where(actor => actor.PatrolMotion is null && actor.AiState is null).ToArray();
        var advancedById = completeScene.World.Snapshot().Actors.ToDictionary(actor => actor.ActorId);
        Require(staticActors.Length > 0 && staticActors.All(actor => !advancedById.TryGetValue(actor.ActorId, out var same)
                || same.Position == actor.Position)
            && staticActors.All(actor => actor.AiState is null)
            && completeScene.World.CandidateAiPlacementCount == 53
            && completeScene.World.CandidateGeneratorPlacementCount == 280
            && completeActors.Count == 568,
            "Canonical objects/NPCs moved or dormant task/event placements appeared as the scene clock advanced.");
        var lifecyclePlacements = CandidateSceneGeneratorLifecycle.Qualify(map);
        Require(map.Biology.Where(source => !ScenePlacementPolicy.Evaluate(source).SpawnEligible
                && (source.ClientId is not { } id || !lifecyclePlacements.ContainsKey(id)))
            .All(source => source.ClientId is not { } key || !advancedActors.ContainsKey(key)),
            "A withheld task/event source still created an authoritative actor behind its visibility filter.");
        var rabbit = map.Biology.First(row => row.BiologyClientId == 40323);
        var boss = map.Biology.First(row => row.BiologyClientId == 41071);
        var fallback = map.Biology.First(row => row.BiologyClientId == 40338);
        Require(rabbit.Definition.TemplateMaxHp == 140 && boss.Definition.TemplateMaxHp == 4149
            && fallback.Definition.TemplateMaxHp is null && fallback.Definition.RawFields[20] == ""
            && rabbit.Definition.TemplateLevel == 3 && boss.Definition.TemplateLevel == 3
            && fallback.Definition.TemplateLevel == 1,
            "Canonical client-key lookup lost verified template HP, ordinary level or blank-source HP fallback.");
        // Isolate this HP/Return TCP fixture to one actor and its original birth XY.
        // Full canonical capacities and replenishment are checked by SharedSceneGeneratorTests.
        var rabbitFields = rabbit.RawFields.ToArray(); rabbitFields[3] = "1";
        var rabbitPatrolFields = rabbit.Patrol!.RawFields.ToArray();
        rabbitPatrolFields[8] = rabbit.X.ToString(System.Globalization.CultureInfo.InvariantCulture);
        rabbitPatrolFields[9] = rabbit.Y.ToString(System.Globalization.CultureInfo.InvariantCulture);
        rabbit = rabbit with
        {
            RawFields = rabbitFields,
            SpawnDefinition = SceneSpawnDefinition.FromSource(rabbitFields, 8),
            Patrol = rabbit.Patrol with { RawFields = rabbitPatrolFields }
        };
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [rabbit, boss, fallback] }, clock,
            new LocalScenePolicy(SpawnRadius: 1000, DespawnRadius: 1200));
        var lease = scene.World.RegisterPlayer(1, 1, new(rabbit.X, rabbit.Y), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(scene.PlacementCount == 3 && transport.Runtime.TemplateHpFallbackPlacementCount == 1
            && transport.Runtime.TemplateLevelFallbackPlacementCount == 0,
            "Canonical scene compilation skipped a verified template or lost its fallback count.");
        Require(await transport.Refresh(), "Canonical initial observer was rejected.");
        var initial = (await transport.Drain()).Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).ToArray();
        var authoritative = scene.World.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        Require(initial.Length == 3 && initial.All(wire => wire.NativeField152 == 1
            && authoritative.Any(actor => actor.ActorId == wire.ActorId && actor.BiologyId == wire.BiologyId
                && actor.CurrentHp == wire.CurrentHp && actor.MaxHp == wire.MaxHp))
            && authoritative.Single(actor => actor.BiologyId == 40323).Level == 3
            && authoritative.Single(actor => actor.BiologyId == 41071).Level == 3,
            "Canonical shared HP or native +152 policy changed, or ordinary level leaked into the wire field.");
        var rabbitWire = initial.Single(actor => actor.BiologyId == 40323);
        Require(rabbitWire.CurrentHp == 140 && rabbitWire.MaxHp == 140
            && initial.Single(actor => actor.BiologyId == 41071).MaxHp == 4149
            && initial.Single(actor => actor.BiologyId == 40338).MaxHp == 1,
            "Canonical wire HP still uses a placeholder or misapplied a fallback.");

        var rabbitWasMoving = scene.World.Snapshot().Actors.Single(a => a.ActorId == rabbitWire.ActorId).PatrolMotion?.IsMoving == true;
        Require(scene.World.TryDamage(lease, rabbitWire.ActorId, 10, 1000).Change is { AfterHp: 130, MaxHp: 140 },
            "Canonical rabbit damage did not preserve its template maximum.");
        Require(await transport.Refresh(), "Canonical observer expired after damage.");
        var damagedPackets = await transport.Drain();
        var hp = new PacketReader(damagedPackets[0]);
        Require(hp.U16() == ActorStatePackets.PropertyDeltaMessage && hp.U32() == rabbitWire.ActorId
            && hp.U16() == ActorStatePackets.CurrentHpProperty && unchecked((int)hp.U32()) == -10,
            "Canonical actual HP difference was not published before visibility exit.");
        hp.End();
        Require(damagedPackets.Count == (rabbitWasMoving ? 3 : 2) && Id(damagedPackets[1]) == 57191,
            "Passive engagement must publish committed HP before its run speed and any required native movement stop: "
                + string.Join(',', damagedPackets.Select(Id)));
        if (rabbitWasMoving) Stopped(damagedPackets[2], rabbitWire.ActorId, new(rabbit.X, rabbit.Y));
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == rabbitWire.ActorId).AiState
                is { Phase: SceneOrdinaryAiPhase.CombatAwaitExecution },
            "A nearby passive target fabricated an attack result or retained the old patrol goal.");
        transport.Runtime.Observe(new(rabbit.X + 20, rabbit.Y));
        Require(await transport.Refresh(), "Canonical passive Hunt observer expired.");
        var chase = (await transport.Drain()).Single();
        var chaseGoal = Move(chase);
        Require(chaseGoal.ActorId == rabbitWire.ActorId
            && BinaryPrimitives.ReadUInt16LittleEndian(chase.AsSpan(10)) == 7
            && chaseGoal.Position.X > rabbit.X && chaseGoal.Position.X < rabbit.X + 20,
            "Passive Hunt did not publish the current run goal at the size-adjusted attack edge.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "A steady Hunt replaced its full native goal every shared tick.");
        var chasing = scene.World.Snapshot().Actors.Single(actor => actor.ActorId == rabbitWire.ActorId);
        Require(chasing.Position.X > rabbit.X && chasing.AiState is { Phase: SceneOrdinaryAiPhase.Hunt }
            && chasing.CurrentHp == 130,
            "Passive Hunt failed to advance authoritative position or changed HP without attack execution.");
        transport.Runtime.Observe(new(10000, 10000));
        Require(await transport.Refresh(), "Canonical observer expired on visibility exit.");
        var removed = await transport.Drain();
        Require(removed.Count == 3 && removed.All(packet => Id(packet) == SceneEntityPackets.RemoveMessage),
            "Canonical visibility exit did not remove the three connection views.");
        transport.Runtime.Observe(new(rabbit.X, rabbit.Y));
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "Canonical HP test bypassed the native fade re-entry delay.");
        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await transport.Refresh(), "Canonical observer expired on re-entry.");
        var returned = (await transport.Drain()).Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage)
            .Select(Spawn).Single(actor => actor.BiologyId == 40323);
        Require(returned.ActorId == rabbitWire.ActorId && returned.CurrentHp == 140 && returned.MaxHp == 140
            && returned.NativeField152 == 1
            && scene.World.Snapshot().Actors.Single(actor => actor.ActorId == rabbitWire.ActorId)
                is { Level: 3, CurrentHp: 140, AiState.ReturnCompletions: 1 },
            "Completed Return failed to recover canonical shared HP or AOI re-entry changed its level/native field.");
        scene.World.UnregisterPlayer(lease);
        var reconnectLease = scene.World.RegisterPlayer(1, 1, new(rabbit.X, rabbit.Y), 10, 10);
        await using var reconnect = await Transport.Open(scene, reconnectLease);
        Require(await reconnect.Refresh(), "Canonical reconnect observer was rejected.");
        var reconnectRabbit = (await reconnect.Drain()).Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage)
            .Select(Spawn).Single(actor => actor.BiologyId == 40323);
        Require(reconnectRabbit.ActorId == rabbitWire.ActorId && reconnectRabbit.NativeField152 == 1
            && reconnectRabbit.CurrentHp == 140 && reconnectRabbit.MaxHp == 140
            && scene.World.Snapshot().Actors.Single(actor => actor.ActorId == rabbitWire.ActorId).Level == 3,
            "Reconnect reset authoritative ordinary level or HP, or changed the independent native wire field.");
        scene.World.UnregisterPlayer(reconnectLease);
        Console.WriteLine($"PASS canonical S002 template HP/level: {completeScene.PlacementCount} active, {completeScene.DeferredPlacementCount} deferred, {completeScene.PatrolPlacementCount} patrol; rabbit=3, 48365=20; wire+152=1; damage130/140, completed Return140/140; AOI/reconnect preserve recovered HP and level3.");
    }

    private static async Task VerifySharedReturnRecovery()
    {
        var clock = new ManualClock();
        var map = Map();
        var original = map.Biology.Single().Definition;
        var aiFields = Enumerable.Repeat("", 44).ToArray(); aiFields[0] = "1";
        var runtime = new CandidateAiRuntimeDefinition(1, 0, 0, false, 0, 0, false, 100, false, 0, 0,
            "1", 0, "C_Ai.ini", "V2", new string('a', 64), aiFields);
        var movement = new CandidateAiMovementDefinition(1, 1, 2, "1", 0, "C_Ai.ini", "V2", new string('a', 64), aiFields, runtime);
        var bounds = new CandidateModelBoundsDefinition(25020, ModelBoundsKind.Biology, "m025020", "model.nif",
            [0, 0, 0, 0, 0, 1, 0], 1, 0, "BoundInfo.ini", "ini", new string('b', 64), new string('c', 16), []);
        var definition = original with
        {
            TemplateMaxHp = 100,
            TemplateLevel = 1,
            TemplateAiClientId = 1,
            CandidateAiMovement = movement,
            TemplateAttackRange = 2,
            TemplateCategory = 1,
            TemplateFlags = 0,
            CandidateModelBounds = bounds
        };
        var scene = ZoneSceneRuntime.CreateSharedScene(map with
        {
            Biology = [SceneTestData.Placement(1, definition, 10, 10)],
            Patrols = []
        }, clock, new LocalScenePolicy(SpawnRadius: 50, DespawnRadius: 60));
        var attacker = scene.World.RegisterPlayer(1, 1, new(30, 10), 100, 100);
        var leftLease = scene.World.RegisterPlayer(2, 2, new(10, 10), 100, 100);
        var rightLease = scene.World.RegisterPlayer(3, 3, new(11, 10), 100, 100);
        await using var left = await Transport.Open(scene, leftLease);
        await using var right = await Transport.Open(scene, rightLease);
        Require(await left.Refresh() && await right.Refresh(), "Return recovery observers were rejected.");
        var leftSpawn = Spawn((await left.Drain()).Single());
        var rightSpawn = Spawn((await right.Drain()).Single());
        Require(leftSpawn.ActorId == rightSpawn.ActorId && leftSpawn.CurrentHp == 100 && rightSpawn.CurrentHp == 100,
            "Independent TCP observers did not spawn the same authoritative HP baseline.");
        var id = leftSpawn.ActorId;
        Require(scene.World.TryDamage(attacker, id, 10, 100).Change is { AfterHp: 90 },
            "The Return recovery damage fixture failed.");
        Require(await left.Refresh() && await right.Refresh(), "Return recovery views expired after damage.");
        foreach (var packets in new[] { await left.Drain(), await right.Drain() })
        {
            Require(packets.Count == 3 && Id(packets[1]) == 57191 && Id(packets[2]) == SceneEntityPackets.MoveMessage,
                "Actual damage did not precede passive run speed and the native chase goal.");
            HpDelta(packets[0], id, -10);
        }
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == id).Position == new ScenePoint(12, 10)
            && scene.World.UnregisterPlayer(attacker), "The TCP recovery fixture did not start Return after pursuing.");
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == id) is
        { CurrentHp: 90, AiState: { Phase: SceneOrdinaryAiPhase.Return, ReturnCompletions: 0 } },
            "Return start recovered HP before arrival.");
        Require(await left.Refresh() && await right.Refresh(), "Return recovery views expired on Return start.");
        foreach (var packets in new[] { await left.Drain(), await right.Drain() })
            Require(packets.Count == 1 && Move(packets[0]).Position == new ScenePoint(10, 10),
                "Return start sent premature HP or failed the shared native return goal.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await left.Refresh() && await right.Refresh()
            && (await left.Drain()).Count == 0 && (await right.Drain()).Count == 0
            && scene.World.Snapshot().Actors.Single(actor => actor.ActorId == id) is { CurrentHp: 90, Position.X: 11 },
            "Incomplete Return recovered HP or repeatedly replaced a native goal.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await left.Refresh() && await right.Refresh(), "Return recovery views expired at arrival.");
        foreach (var packets in new[] { await left.Drain(), await right.Drain() })
        {
            Require(packets.Count == 3 && Id(packets[1]) == 57191,
                "Completed Return did not publish actual healing before the walk speed and stop correction.");
            HpDelta(packets[0], id, 10);
            Stopped(packets[2], id, new(10, 10));
        }
        var completed = scene.World.Snapshot();
        Require(completed.Actors.Single(actor => actor.ActorId == id) is
        { CurrentHp: 100, MaxHp: 100, AiState: { ReturnCompletions: 1, TargetIdentity: null } }
            && await left.Refresh() && await right.Refresh()
            && (await left.Drain()).Count == 0 && (await right.Drain()).Count == 0
            && scene.World.Snapshot().Version == completed.Version,
            "Repeated TCP observation recovered HP twice, retained threat or changed an unchanged version.");

        left.Runtime.Observe(new(200, 200));
        Require(await left.Refresh(), "The recovered actor AOI observer expired.");
        Removed((await left.Drain()).Single(), id);
        Require(await right.Refresh() && (await right.Drain()).Count == 0,
            "One recovered actor AOI exit repeated healing or removed the other observer's view.");
        left.Runtime.Observe(new(10, 10));
        Require(await left.Refresh() && (await left.Drain()).Count == 0, "Recovered actor bypassed fade re-entry delay.");
        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await left.Refresh(), "The recovered actor re-entry lease expired.");
        var reentered = Spawn((await left.Drain()).Single());
        Require(reentered.ActorId == id && reentered.CurrentHp == 100 && reentered.MaxHp == 100,
            "AOI re-entry reset authoritative recovered HP or created a new actor.");
        Require(scene.World.UnregisterPlayer(leftLease), "The recovered actor reconnect fixture could not disconnect.");
        var newLease = scene.World.RegisterPlayer(leftLease.ActorId, 2, new(10, 10), 100, 100);
        await using var reconnect = await Transport.Open(scene, newLease);
        Require(await reconnect.Refresh(), "The recovered actor reconnect lease was rejected.");
        var reconnected = Spawn((await reconnect.Drain()).Single());
        Require(reconnected.ActorId == id && reconnected.CurrentHp == 100 && reconnected.MaxHp == 100
            && !await left.Refresh() && (await left.Drain()).Count == 0
            && await right.Refresh() && (await right.Drain()).Count == 0,
            "Reconnect lost shared recovered HP, let a stale view publish, or repeated another view's healing.");
        scene.World.UnregisterPlayer(newLease);
        scene.World.UnregisterPlayer(rightLease);
    }

    private static async Task VerifyStaticObjectAndConditionalBirth()
    {
        var map = Map();
        var monster = map.Biology.Single();
        var objectFields = monster.Definition.RawFields.ToArray();
        objectFields[10] = "2";
        var staticObject = SceneTestData.Placement(2, monster.Definition with { RawFields = objectFields },
            10, 10, monster.Patrol);
        var npcFields = monster.Definition.RawFields.ToArray();
        npcFields[10] = "3";
        var ordinaryNpc = SceneTestData.Placement(3, monster.Definition with { RawFields = npcFields },
            10, 10, monster.Patrol);
        var inactiveFields = ordinaryNpc.RawFields.ToArray();
        inactiveFields[13] = "0";
        var conditionalNpc = ordinaryNpc with
        {
            ClientId = 4,
            ClientKey = "4",
            RawFields = inactiveFields,
            SpawnDefinition = SceneSpawnDefinition.FromSource(inactiveFields, 8)
        };
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(map with
        {
            Biology = [monster, staticObject, ordinaryNpc, conditionalNpc]
        }, clock, new(SpawnRadius: 30, DespawnRadius: 40, PatrolSpeed: 1));
        Require(scene.PlacementCount == 3 && scene.DeferredPlacementCount == 1 && scene.PatrolPlacementCount == 1,
            "Mixed scene enabled conditional birth or started static-object/NPC patrol.");
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(await transport.Refresh(), "Mixed scene rejected its observer.");
        var birthPackets = await transport.Drain();
        var initial = birthPackets.Where(packet => Id(packet) == SceneEntityPackets.SpawnMessage).Select(Spawn).ToArray();
        Require(initial.Length == 3, "A dormant task NPC was sent in the initial scene roster.");
        var snapshots = scene.World.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        var objectActor = snapshots.Single(actor => actor.PlacementId == 2);
        var npcActor = snapshots.Single(actor => actor.PlacementId == 3);
        Require(birthPackets.Count(packet => Id(packet) == SceneEntityPackets.MoveMessage) == 1
            && Move(birthPackets.Single(packet => Id(packet) == SceneEntityPackets.MoveMessage)).ActorId
                == snapshots.Single(actor => actor.PlacementId == 1).ActorId,
            "Static objects/NPCs received the initial autonomous goal command.");
        Require(await transport.Runtime.IsVisibleAsync(objectActor.ActorId, CancellationToken.None)
            && await transport.Runtime.IsVisibleAsync(npcActor.ActorId, CancellationToken.None),
            "Static entities were unavailable for interaction after their spawn was sent.");
        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await transport.Refresh(), "Mixed scene stopped publishing.");
        var movements = await transport.Drain();
        Require(movements.Count == 0,
            "An unchanged moving goal or a static object/NPC received a step movement packet.");
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == objectActor.ActorId).Position == new ScenePoint(10, 10)
            && scene.World.Snapshot().Actors.Single(actor => actor.ActorId == npcActor.ActorId).Position == new ScenePoint(10, 10),
            "Wire filtering hid an incorrect authoritative position change.");
        scene.World.UnregisterPlayer(lease);
    }

    private static async Task VerifySpecialTemplateLevelWire()
    {
        var placements = new List<SceneBiologyPlacement>();
        foreach (var biologyId in new uint[] { 63499, 63500 })
        {
            var fields = Enumerable.Repeat("", 71).ToArray();
            fields[0] = biologyId.ToString(); fields[1] = "M025020"; fields[8] = "20";
            fields[10] = "5"; fields[20] = "1000000";
            // Intentionally bypass catalog filtering: shared initialization must still reject this override.
            var definition = new SceneBiologyDefinition(biologyId, "Synthetic special", null, "1", fields,
                TemplateMaxHp: 1000000, TemplateLevel: 20);
            var key = (uint)placements.Count + 1;
            placements.Add(SceneTestData.Placement(key, definition, 10, 10));
        }
        var map = new SceneMapData(2, "Synthetic special", "S002", placements, [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map, new ManualClock());
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(scene.World.TemplateLevelFallbackPlacementCount == 2 && scene.World.TemplateHpFallbackPlacementCount == 0
            && scene.World.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology)
                .All(actor => actor.Level == 1 && actor.CurrentHp == 1000000 && actor.MaxHp == 1000000),
            "Direct special-template overrides bypassed shared level isolation or changed valid HP.");
        Require(await transport.Refresh(), "Special-template observer was rejected.");
        var spawned = (await transport.Drain()).Select(Spawn).ToArray();
        Require(spawned.Length == 2 && spawned.All(actor => actor.NativeField152 == 1
            && actor.CurrentHp == 1000000 && actor.MaxHp == 1000000),
            "Special-template serialization leaked unsupported level data or changed the existing wire policy/HP.");
        scene.World.UnregisterPlayer(lease);
    }

    private static async Task VerifyNativeGoalAndSpeedSwitch()
    {
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(Map(switchSpeed: true), clock,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, PatrolSpeed: 1));
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(await transport.Refresh(), "The small-step observer lease was rejected.");
        var birth = await transport.Drain();
        Require(birth.Count == 2, "The initial moving actor did not publish exactly birth and goal.");
        var spawned = Spawn(birth[0]);
        Require(SpawnSpeed(birth[0]) == 1 && Move(birth[1]).Position == new ScenePoint(14, 10),
            "Birth speed and first goal did not agree with walk mode.");
        // Native movement interpolates to the selected goal. Server integration ticks must
        // update authority/AOI without replacing that command with short step targets.
        for (var step = 1; step <= 60; step++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(20));
            Require(await transport.Refresh(), "The small-step observer unexpectedly expired.");
            var packets = await transport.Drain();
            Require(packets.Count == 0, "Small server integration steps restarted native goal movement.");
        }
        clock.Advance(TimeSpan.FromSeconds(2.8));
        Require(await transport.Refresh(), "The arrival observer lease was rejected.");
        Stopped((await transport.Drain()).Single(), spawned.ActorId, new(14, 10));
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == spawned.ActorId)
                .PatrolMotion is { IsMoving: false, Speed: 1 }
            && await transport.Refresh() && (await transport.Drain()).Count == 0,
            "Arrival zeroed the configured speed or repeated its stop before the next goal.");
        clock.Advance(TimeSpan.FromSeconds(2));
        Require(await transport.Refresh(), "The speed-switch observer lease was rejected.");
        var switched = await transport.Drain();
        Require(switched.Count == 2 && Id(switched[0]) == 57191 && Id(switched[1]) == SceneEntityPackets.MoveMessage,
            "Walk-to-run must publish absolute speed before the next native goal.");
        var speed = new PacketReader(switched[0]);
        Require(speed.U16() == 57191 && speed.U32() == spawned.ActorId && speed.U16() == 2
            && BitConverter.UInt32BitsToSingle(speed.U32()) == 400 && speed.Byte() == 0,
            "The absolute movement update lost actor, current property key or centi-unit speed.");
        speed.End();
        Require(Move(switched[1]).ActorId == spawned.ActorId && Move(switched[1]).Position == new ScenePoint(14, 14)
            && BinaryPrimitives.ReadUInt16LittleEndian(switched[1].AsSpan(6)) == 224
            && BinaryPrimitives.ReadUInt16LittleEndian(switched[1].AsSpan(8)) == 160,
            "The next segment did not preserve the live actor and actual completed source position.");
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "An unchanged snapshot repeated accumulated movement.");
        scene.World.UnregisterPlayer(lease);
    }

    private static async Task VerifyLateJoinShortArrival()
    {
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(Map(), clock,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, PatrolSpeed: 1));
        clock.Advance(TimeSpan.FromSeconds(3.5));
        var lease = scene.World.RegisterPlayer(1, 1, new(14, 10), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(await transport.Refresh(), "The short-remainder late observer was rejected.");
        var birth = await transport.Drain();
        Require(birth.Count == 1, "A remaining distance below one unit sent a native goal that Start rejects.");
        var spawned = Spawn(birth[0]);
        Require(spawned.Position == new ScenePoint(13.5f, 10) && SpawnSpeed(birth[0]) == 1,
            "Late birth did not preserve the shared position and configured speed.");

        clock.Advance(TimeSpan.FromSeconds(.5));
        Require(await transport.Refresh(), "The short-remainder arrival observer expired.");
        Stopped((await transport.Drain()).Single(), spawned.ActorId, new(14, 10));
        Require(scene.World.Snapshot().Actors.Single(actor => actor.ActorId == spawned.ActorId)
                .PatrolMotion is { IsMoving: false, Speed: 1 }
            && await transport.Refresh() && (await transport.Drain()).Count == 0,
            "Late arrival failed to correct XY exactly once or zeroed speed despite having sent no goal.");
        scene.World.UnregisterPlayer(lease);
    }

    private static async Task VerifyMovingDeath()
    {
        var clock = new ManualClock();
        var scene = ZoneSceneRuntime.CreateSharedScene(Map(), clock,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, PatrolSpeed: 1));
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var transport = await Transport.Open(scene, lease);
        Require(await transport.Refresh(), "The moving-death observer was rejected.");
        var birth = await transport.Drain();
        Require(birth.Count == 2 && Id(birth[0]) == SceneEntityPackets.SpawnMessage,
            "The moving-death fixture did not publish birth before goal.");
        var actor = Spawn(birth[0]);
        Require(Move(birth[1]).ActorId == actor.ActorId && Move(birth[1]).Position == new ScenePoint(14, 10),
            "The moving-death fixture did not retain the full native goal.");
        clock.Advance(TimeSpan.FromSeconds(1.5));
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0,
            "Integration replaced the moving-death fixture's native goal.");
        var moving = scene.World.Snapshot().Actors.Single(source => source.ActorId == actor.ActorId);
        Require(moving.Position == new ScenePoint(11.5f, 10) && moving.PatrolMotion is { IsMoving: true, Speed: 1 },
            "The moving-death fixture did not reach an authoritative mid-segment position.");
        var death = scene.World.TryDamage(lease, actor.ActorId, 1, 10);
        Require(death.Accepted && death.Change is { AfterHp: 0 }, "Mid-segment damage did not commit death.");
        Require(await transport.Refresh(), "The moving-death observer expired after the commit.");
        DeathPackets(await transport.Drain(), actor.ActorId, moving.Position);
        Require(await transport.Refresh() && (await transport.Drain()).Count == 0
            && !await transport.Runtime.IsVisibleAsync(actor.ActorId, CancellationToken.None),
            "Moving death repeated HP/stop/removal or retained interactable visibility.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await transport.Refresh(), "Moving death observer expired before removal.");
        Removed((await transport.Drain()).Single(), actor.ActorId);
        scene.World.UnregisterPlayer(lease);
    }

    private static async Task VerifyLateDeathCleanup()
    {
        var clock = new ManualClock();
        var map = Map();
        var source = map.Biology.Single();
        source = source with { Definition = source.Definition with { TemplateCategory = 0 } };
        var scene = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [source] }, clock,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, PatrolSpeed: 1));
        Require(scene.World.CandidateDeathCleanupPlacementCount == 1,
            "Production compilation omitted mapped ordinary monster cleanup.");
        var firstLease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var secondLease = scene.World.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        await using var first = await Transport.Open(scene, firstLease);
        await using var second = await Transport.Open(scene, secondLease);
        Require(await first.Refresh() && await second.Refresh(), "Death-cleanup observers were rejected.");
        var birth = await first.Drain();
        var actor = Spawn(birth[0]);
        await second.Drain();
        clock.Advance(TimeSpan.FromSeconds(1.5));
        var moving = scene.World.Snapshot().Actors.Single(row => row.ActorId == actor.ActorId);
        Require(moving.Position == new ScenePoint(11.5f, 10), "Death-cleanup fixture lost mid-goal position.");
        Require(scene.World.TryDamage(firstLease, actor.ActorId, 1, 10).Accepted, "Cleanup fixture did not die.");
        // First connection sees death immediately, before registry cleanup.
        Require(await first.Refresh(), "Immediate death observer expired.");
        DeathPackets(await first.Drain(), actor.ActorId, moving.Position);
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Require(await first.Refresh() && (await first.Drain()).Count == 0
            && !await first.Runtime.IsVisibleAsync(actor.ActorId, CancellationToken.None),
            "A qualified corpse was removed early or remained interactable.");
        clock.Advance(TimeSpan.FromSeconds(5));
        var retired = scene.World.Snapshot();
        Require(retired.Actors.All(row => row.ActorId != actor.ActorId)
            && retired.RetiredBiology?.Single().Position == moving.Position,
            "Due cleanup failed to retire the actor or lost the final position.");
        // Second connection missed the entire cleanup window. It still needs
        // final HP0 -> final mid-goal stop -> death state, exactly once.
        Require(await second.Refresh(), "Delayed death observer expired.");
        DeathPackets(await second.Drain(), actor.ActorId, moving.Position);
        Require(await first.Refresh() && await second.Refresh(), "Retired observers expired.");
        Removed((await first.Drain()).Single(), actor.ActorId);
        Require((await second.Drain()).Count == 0,
            "A delayed observer removed its target in the same dispatch as death state.");
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await second.Refresh(), "Delayed death observer expired before native removal.");
        Removed((await second.Drain()).Single(), actor.ActorId);
        Require(await first.Refresh() && await second.Refresh()
            && (await first.Drain()).Count == 0 && (await second.Drain()).Count == 0,
            "Retired terminal state repeated HP/stop/death/removal.");
        var latest = scene.World.RegisterPlayer(3, 3, new(10, 10), 10, 10);
        await using var late = await Transport.Open(scene, latest);
        Require(await late.Refresh() && (await late.Drain()).Count == 0,
            "A new connection spawned a retired biology actor or sent its unseen HP delta.");
    }

    private static async Task VerifyBossCorpseVisibility()
    {
        var clock = new ManualClock();
        var map = Map();
        var source = map.Biology.Single();
        source = source with { Definition = source.Definition with { TemplateCategory = 4 } };
        var scene = ZoneSceneRuntime.CreateSharedScene(map with { Biology = [source] }, clock);
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        await using var known = await Transport.Open(scene, lease);
        Require(await known.Refresh(), "The Boss corpse observer was rejected.");
        var actor = Spawn((await known.Drain())[0]);
        Require(scene.World.TryDamage(lease, actor.ActorId, 1, 10).Accepted && await known.Refresh(),
            "Boss corpse fixture failed to commit death.");
        DeathPackets(await known.Drain(), actor.ActorId, actor.Position);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await known.Refresh() && (await known.Drain()).Count == 0
            && scene.World.ReadBiologyDeaths().Single().Phase == SceneBiologyDeathPhase.CorpseRetention,
            "An already visible Boss lost its existing native corpse retention.");
        var lateLease = scene.World.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        await using var late = await Transport.Open(scene, lateLease);
        Require(await late.Refresh() && (await late.Drain()).Count == 0,
            "A late observer spawned a dead Boss or replayed another view's death.");
        clock.Advance(TimeSpan.FromMilliseconds(29999));
        Require(await known.Refresh() && (await known.Drain()).Count == 0,
            "Boss native retention expired before actual cleanup dispatch+30 seconds.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(await known.Refresh(), "Boss observer expired before final removal.");
        Removed((await known.Drain()).Single(), actor.ActorId);
        Require(await known.Refresh() && (await known.Drain()).Count == 0,
            "Boss terminal state repeated death or removal.");
    }

    private static void VerifyCompilation()
    {
        var source = Map();
        var valid = source.Biology.Single();
        var unsupported = valid with { ClientId = 2, ClientKey = "2", BiologyClientId = ushort.MaxValue + 1u };
        var ambiguous = valid with { ClientId = 3, ClientKey = "3" };
        var noModel = valid with
        {
            ClientId = 4,
            ClientKey = "4",
            Definition = valid.Definition with { RawFields = ["40325", "unknown"] }
        };
        var filtered = ZoneSceneRuntime.CreateSharedScene(source with
        {
            Biology = [valid, unsupported, ambiguous, ambiguous, noModel]
        });
        Require(filtered.PlacementCount == 1 && filtered.SkippedPlacementCount == 4
            && filtered.OffensiveTargetPlacementCount == 1,
            "Shared compilation lost ambiguity, wire-width, model or interaction filtering.");
        Require(ZoneSceneRuntime.CreateSharedScene(null).PlacementCount == 0,
            "A missing map did not provide an empty shared instance.");
        var routeFields = valid.Patrol!.RawFields.ToArray();
        routeFields[1] = "5000";
        var unsupportedWireRoute = valid with { Patrol = valid.Patrol with { RawFields = routeFields } };
        var clock = new ManualClock();
        var constrained = ZoneSceneRuntime.CreateSharedScene(source with { Biology = [unsupportedWireRoute] }, clock);
        clock.Advance(TimeSpan.FromMinutes(5));
        Require(ScenePlacementPolicy.Evaluate(unsupportedWireRoute).PatrolEligible
            && constrained.PatrolPlacementCount == 0 && !constrained.AppearanceByPlacement[1].PatrolEnabled
            && constrained.World.Snapshot().Actors.Single().Position == new ScenePoint(10, 10),
            "A candidate route outside native movement coordinates was enabled or misreported as active patrol.");
    }

    // Pending concentrated testing: both observers publish the admitted death
    // immediately and keep their view gates available, with no disk barrier.
    private static async Task VerifyPendingDeathPublication()
    {
        var scene = ZoneSceneRuntime.CreateSharedScene(Map(), new ManualClock(), new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15));
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var otherLease = scene.World.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        await using var first = await Transport.Open(scene, lease);
        await using var other = await Transport.Open(scene, otherLease);
        await first.Refresh(); var birth = Spawn((await first.Drain()).First(p => Id(p) == SceneEntityPackets.SpawnMessage));
        await other.Refresh(); _ = await other.Drain();
        var admissions = 0;
        first.Runtime.BeforeDeathPublication = _ => Interlocked.Increment(ref admissions);
        other.Runtime.BeforeDeathPublication = _ => Interlocked.Increment(ref admissions);
        Require(scene.World.TryDamage(lease, birth.ActorId, 1, 10).Accepted, "Death setup failed.");
        Require(scene.World.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<bool>(true, 9, 10), out _, memoryOnly: true), "Unrelated HP admission failed.");
        Require(await first.Refresh().WaitAsync(TimeSpan.FromSeconds(2)) && await other.Refresh().WaitAsync(TimeSpan.FromSeconds(2)), "Memory death blocked observer refresh.");
        foreach (var packets in new[] { await first.Drain(), await other.Drain() })
        {
            var list = packets.ToList();
            var hp = list.FindIndex(p => Id(p) == ActorStatePackets.PropertyDeltaMessage && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == birth.ActorId);
            var died = list.FindIndex(p => Id(p) == ActorStatePackets.ControlFlagsMessage && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == birth.ActorId);
            Require(hp >= 0 && died > hp, "Memory admission withheld or reordered HP/death publication.");
        }
        Require(admissions == 2, "Memory death admission did not precede both views.");
        first.Runtime.Observe(new(11, 10));
        Require(await first.Runtime.IsVisibleBiologyAsync(birth.ActorId, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)), "Memory death blocked view input.");
        await first.Refresh(); Require((await first.Drain()).All(p => Id(p) != ActorStatePackets.ControlFlagsMessage), "Death replayed.");
    }

    private static SceneMapData Map(bool switchSpeed = false)
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = "40325"; fields[1] = "M025020"; fields[10] = "5";
        var definition = new SceneBiologyDefinition(40325, "Synthetic", null, "1", fields,
            CandidateAiMovement: new(1, 1, switchSpeed ? 4 : 1, "1", 1, "C_Ai.ini", "V1", "synthetic", []));
        var route = Enumerable.Repeat("0", 115).ToArray();
        route[0] = "1"; route[1] = "14"; route[2] = "14";
        route[7] = switchSpeed ? "1" : "0";
        route[8] = "14"; route[9] = "10"; route[113] = "3";
        var patrol = new ScenePatrolDefinition("1", 1, 0, route, null);
        return new(2, "Synthetic", "S002",
            [SceneTestData.Placement(1, definition, 10, 10, patrol)],
            [patrol], []);
    }

    private sealed record WireSpawn(uint ActorId, ushort BiologyId, ScenePoint Position, uint CurrentHp, uint MaxHp,
        ushort NativeField152);

    private static float SpawnSpeed(byte[] packet) =>
        BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25)));

    private static WireSpawn Spawn(byte[] packet)
    {
        Require(Id(packet) == SceneEntityPackets.SpawnMessage, "Expected a biology spawn packet.");
        return new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)),
            new(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(9))),
                BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(13)))),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(75)),
            BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(79)),
            // The local encoder always sends an empty native name; fixed object+152 follows at byte36.
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(36)));
    }

    private static (uint ActorId, ScenePoint Position) Move(byte[] packet)
    {
        Require(Id(packet) == SceneEntityPackets.MoveMessage, "Expected a biology movement packet.");
        return (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            new(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) / 16f,
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) / 16f));
    }

    private static void Removed(byte[] packet, uint actorId)
    {
        Require(packet.Length == 6 && Id(packet) == SceneEntityPackets.RemoveMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actorId,
            "Removal did not preserve the shared live ID or used an unconfirmed death animation.");
    }

    private static void Stopped(byte[] packet, uint actorId, ScenePoint position)
    {
        Require(packet.Length == 34 && Id(packet) == SceneEntityPackets.MoveMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actorId
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == 101
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) == 0
            && packet.AsSpan(14).SequenceEqual(new byte[20]),
            "Expected exactly one native mode101 stop with clear target bits and opaque fields.");
        Require(new ScenePoint(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) / 16f,
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8)) / 16f)
                == new ScenePoint(MathF.Round(position.X * 16) / 16f, MathF.Round(position.Y * 16) / 16f),
            "Native stop did not correct the actor to its final shared XY.");
    }

    private static void DeathPackets(IReadOnlyList<byte[]> packets, uint actorId, ScenePoint? stoppedPosition = null)
    {
        Require(packets.Count == (stoppedPosition is null ? 2 : 3)
            && Id(packets[0]) == ActorStatePackets.PropertyDeltaMessage,
            "Death did not publish exactly HP then optional stop then native death state.");
        var hp = new PacketReader(packets[0]);
        Require(hp.U16() == ActorStatePackets.PropertyDeltaMessage && hp.U32() == actorId
            && hp.U16() == ActorStatePackets.CurrentHpProperty && unchecked((int)hp.U32()) == -1,
            "Two views did not receive the same final-minus-sent HP delta.");
        hp.End();
        if (stoppedPosition is { } position) Stopped(packets[1], actorId, position);
        var flags = new PacketReader(packets[^1]);
        Require(flags.U16() == ActorStatePackets.ControlFlagsMessage && flags.U32() == actorId
            && flags.U32() == BiologyDeathPackets.DeadActorFlag && flags.Byte() == 0,
            "A biology death did not enter its current native mask1 state.");
        flags.End();
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);

    private static void HpDelta(byte[] packet, uint actorId, int expected)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == ActorStatePackets.PropertyDeltaMessage && reader.U32() == actorId
            && reader.U16() == ActorStatePackets.CurrentHpProperty && unchecked((int)reader.U32()) == expected,
            "An observer did not receive exactly the authoritative final-minus-sent HP delta.");
        reader.End();
    }

    private sealed class ManualClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + TimeSpan.FromTicks(GetTimestamp());
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref ticks, elapsed.Ticks);
    }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSceneRuntime runtime, CancellationTokenSource timeout) : IAsyncDisposable
    {
        public ZoneSceneRuntime Runtime => runtime;

        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept;
                var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token);
                await handshake;
                return new(client, accepted, connection, peer, new(scene, lease), timeout);
            }
            finally { listener.Stop(); }
        }

        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);

        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(BarrierMessage).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(timeout.Token);
                if (Id(packet) == BarrierMessage) return packets;
                packets.Add(packet);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync();
            await runtime.DisposeAsync();
            await connection.DisposeAsync();
            accepted.Dispose();
            client.Dispose();
            timeout.Dispose();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
