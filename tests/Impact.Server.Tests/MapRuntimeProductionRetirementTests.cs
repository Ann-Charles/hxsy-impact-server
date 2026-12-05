using System.Collections.Concurrent;
using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class MapRuntimeProductionRetirementTests
{
    // Real in-process Map composition, canonical read-only catalogs and actual
    // Map participant execution; only the external connection/asset ports are
    // bounded in-memory endpoints. This does not start a service or use PG.
    internal static async Task FullSourceRetirement()
    {
        await SceneResourceIsolationTests.NonFreezingMapSource();
        await SceneResourceIsolationTests.ImpactResourcePhaseInputs();
        var queryClock = new Clock();
        var queryWorld = ZoneSceneRuntime.CreateSharedScene(null, queryClock).World;
        var queryLease = queryWorld.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        queryWorld.UseScheduledSnapshots();
        var beforeQuery = queryWorld.Snapshot().Elapsed;
        queryClock.Advance(TimeSpan.FromSeconds(1));
        Require(queryWorld.Snapshot().Elapsed == beforeQuery,
            "A Map snapshot read advanced all actors instead of reading its scheduled image.");
        Require(queryWorld.TryReadPlayerState(queryLease, out var queriedPlayer, out var queriedAt)
            && queriedPlayer.ActorId == queryLease.ActorId && queriedAt == beforeQuery
            && queryWorld.ReadSceneElapsed() == beforeQuery
            && !queryWorld.TryReadPlayerState(queryLease with { Token = Guid.NewGuid() }, out _, out _),
            "The narrow Map role query advanced the scene or admitted a stale lease.");
        Require(queryWorld.AdvanceGather(queryLease, out _, out _) is null,
            "An idle role fabricated a gathering result.");
        Require(queryWorld.TryReadCombatControls(new(queryLease.ActorId, queryLease.Token), out _)
            && queryWorld.TryReadCombatEnchantState(new(queryLease.ActorId, queryLease.Token), out _),
            "Scheduled Map control/enchant reads lost their actual leased owner.");
        _ = queryWorld.ReadPlayerAttributes(queryLease);
        _ = queryWorld.ReadCombatAttributes(new(queryLease.ActorId, queryLease.Token));
        _ = queryWorld.CaptureCommittedPlayerEnchants(queryLease);
        var movedQuery = queryWorld.ObservePlayerMovement(queryLease, new(11, 10));
        var queryReservation = queryWorld.TryReserveMapAction(Guid.NewGuid(), queryLease, [])
            ?? throw new InvalidDataException("Scheduled Map role reservation was unavailable.");
        Require(movedQuery is { Accepted: true } && queryReservation.BeforeSource.Position == new ScenePoint(11, 10)
            && queryWorld.ReadSceneElapsed() == beforeQuery,
            "A role read, idle maintenance, move or reservation ran an unrelated full-map turn.");
        queryReservation.AbortBeforeCommit();
        queryWorld.DispatchPlayerFury();
        Require(queryWorld.Snapshot().Elapsed == beforeQuery, "A combat phase advanced the scheduled world outside its frame boundary.");
        queryWorld.AdvanceScheduledFrame();
        Require(queryWorld.Snapshot().Elapsed > beforeQuery, "Actual scheduled Map frame stopped advancing its world clock.");
        foreach (var state in new[] { SceneKnownEnchantState.KnownEmpty, SceneKnownEnchantState.KnownEmpty with
            { RuntimeSpellGroupEffects = new HashSet<uint> { 17, 31 }, RuntimeShieldEffects = new HashSet<uint> { 43 } } })
        {
            var wire = ArchiveJson.ToElement(state);
            var restored = ArchiveJson.DeserializeValue<SceneKnownEnchantState>(wire);
            Require(wire.GetProperty("runtimeSpellGroupEffects").ValueKind == System.Text.Json.JsonValueKind.Array
                && restored.RuntimeSpellGroupEffects.SetEquals(state.RuntimeSpellGroupEffects)
                && restored.RuntimeShieldEffects.SetEquals(state.RuntimeShieldEffects),
                "Public Game/Map value codec lost an empty/nonempty read-only set or changed its existing array shape.");
        }
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(database, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var data = new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var maps = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var clock = new Clock();
        var worlds = new LocalSceneRegistry(1, maps.GetMap,
            map => entries.Resolve(map.MapClientId, map.SceneKey).Position, clock: clock);
        var catalogs = new MapGameplayCatalogs(resources, data);
        var scene = worlds.Get(1);
        var point = scene.LandingPoint ?? throw new InvalidDataException("Canonical town landing is unavailable.");
        var equipment = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var itemCatalog = new ClientItemCatalog(data, resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, itemCatalog.GetItem, new(resources));
        var profile = attributes.Rebuild(CharacterInitialProfile.Create(4), equipment).Profile;
        VerifyBaselineIncrementAndEquipment(resources, itemCatalog, profile, equipment);
        var game = Identity(ServiceKind.Game); var mapAuthority = Identity(ServiceKind.Map);
        var gateway = Identity(ServiceKind.Gateway);
        var runtime = new MapRuntime(mapAuthority, game, worlds, resources.GameSha256,
            resources.PackageIndexSha256, new NoAssetCosts());
        runtime.ConfigureGameplay(catalogs);
        var participant = new MapCommonParticipantAdapter(mapAuthority, runtime);
        var common = new CommonFixture(game, mapAuthority, participant, runtime);
        var output = new MemoryOutput();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        SceneMapActionReservation? deferred = null;
        var installed = false;
        try
        {
            MapActorSeed Seed(uint id, uint hp)
            {
                var projection = MapAssetProjection.CreateView(profile, equipment, 0,
                    new Dictionary<ushort, ushort>(), id == 1 ? 4096 : 1);
                return new(new(new(1, id), game, 1, "map-runtime-" + id),
                    new(gateway, id, Guid.NewGuid(), ClientEndpoint.Zone), 1, 0, id, 0,
                    projection.Profile, new(0, 0, 0, 0), projection.EquipmentView, projection.AttributeSources, projection.EquipmentEvents,
                    projection.RegisteredSkills!, point, hp, resources.GameSha256, resources.PackageIndexSha256)
                    { SceneEventProductionAllowance = projection.SceneEventProductionAllowance };
            }
            var a = await Admit(Seed(1, 73)); var b = await Admit(Seed(2, 75));
            async Task<MapActorAdmission> Admit(MapActorSeed seed)
            {
                var root = Guid.NewGuid(); var admission = runtime.PrepareActor(root, seed);
                var final = new MapAssetView(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
                {
                    SceneEventProductionAllowance = seed.SceneEventProductionAllowance,
                    RegisteredSkills = seed.RegisteredSkills,
                    SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } }
                };
                await common.Complete(admission, root, 1, MapCommonKind.Admission, final, null);
                return admission;
            }
            Require(runtime.ActiveActorCount == 2 && runtime.PendingActorCount == 0,
                "Actual both-confirmed participant admission did not publish both actors.");
            var world = scene.Definition.World;
            var leaseA = new ScenePlayerLease(a.Actor.ActorId, a.Actor.LeaseToken);
            var leaseB = new ScenePlayerLease(b.Actor.ActorId, b.Actor.LeaseToken);
            await VerifyAsyncPublicationGate(scene.Definition, leaseA, leaseB, profile);
            var businessSeed = Seed(3, 77) with
            {
                InitializationFrames = ZoneInitializationPackets.RequestSequence.ToDictionary(message => message,
                    message => new[] { new PacketWriter(ZoneInitializationPackets.ResponseMessage(message)).Build() }),
                ReadyFrames = [new PacketWriter(55735).Build()]
            };
            var businessActor = await Admit(businessSeed);
            await VerifyBusinessSourceRouting(runtime, common, businessSeed, businessActor, world, output, stop.Token);
            var stoppedBusinessView = await VerifyObserverStopRetainsCompletion(runtime, businessActor, world, profile, stop.Token);
            var businessRetirement = await runtime.RetireActorAsync(businessActor.Actor, 14, output.Frames.Count, stop.Token);
            await VerifyRetiredViewIsDisposed(stoppedBusinessView, profile);
            await common.Complete(businessActor, Guid.NewGuid(), 6, MapCommonKind.Retirement, null, businessRetirement);
            runtime.ConfirmRetirement(businessActor.Actor);
            // Native UI initialization is outside this fixture; use the exact
            // public world-ready gate after real common admission publication.
            world.MarkMapPlayerReady(leaseA); world.MarkMapPlayerReady(leaseB);
            world.EnableMapSceneEventProduction();
            var graph = new SceneEventProgram(world.Key.MapId, 43, [new([], [new SceneScreenMessage(1, "synthetic capacity")])]);
            foreach (var lease in new[] { leaseA, leaseB })
                Require(world.PreparePlayerSceneEvents(lease, new Dictionary<uint, bool> { [43] = true }, [graph], 1),
                    "Synthetic event qualification on the actual Map world failed.");
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world, leaseA, catalogs.TargetSkills, out var effects, out _),
                "Actual Map gameplay effect runtime is unavailable.");
            var ownerA = new CombatEffectEntity(leaseA.ActorId, leaseA.Token);
            var ownerB = new CombatEffectEntity(leaseB.ActorId, leaseB.Token);
            var once = Program(900001, 0) with { Once = [new CandidateEffectSceneEventCommand(1, 1, 43)] };
            var sixteen = once with { Once = Enumerable.Range(1, 16)
                .Select(slot => (CandidateEffectOnceCommand)new CandidateEffectSceneEventCommand(slot, 1, 43)).ToArray() };
            var fifteen = once with { Once = sixteen.Once.Take(15).ToArray() };
            var persistent = Program(900002, 0) with
                { Start = [new(1, 1, CandidateEffectElementField.ReceivedSpellRate, 7, true)] };
            var periodic = Program(900003, 10) with { PeriodicCommands = [new CandidateEffectSceneEventCommand(1, 1, 43)] };
            CandidateEffectBatchProposal Prepare(CombatEffectEntity owner, CandidateCombatEffectProgram program, int duration,
                bool persist = false) => effects!.PrepareBatch([new(program.Definition.EffectId, owner, owner, 1, 1, duration)
                    { ProgramOverride = program with { Definition = program.Definition with { RuntimeProgram = program } },
                        PersistSelfEffect = persist }], world.Snapshot().Elapsed);
            bool Apply(CombatEffectEntity owner, CandidateCombatEffectProgram program, int duration, bool persist = false)
            {
                var proposal = Prepare(owner, program, duration, persist);
                Require(proposal.Result.Accepted, "Synthetic pinned Map program preparation failed: " + proposal.Result.Reason);
                return world.TryCommitCombatEffectState(proposal, duration < 0 ? null
                    : CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, _ => 1, "Synthetic MapRuntime retirement"));
            }
            Require(Apply(ownerA, persistent, 1000, true) && Apply(ownerB, periodic, 1000),
                "Actual Map runtime timed persistent/periodic fixture failed.");
            for (var index = 0; index < 255; index++) Require(Apply(ownerA, sixteen, -1), "MapRuntime 4080 admission failed.");
            Require(Apply(ownerA, fifteen, -1) && world.MapSceneEventProductionOutstanding(leaseA) == 4095,
                "Actual Map source queue did not reach the fixed pending prefix.");
            deferred = world.TryReserveMapAction(Guid.NewGuid(), leaseA, [])
                ?? throw new InvalidDataException("Actual Map actor could not retain its last common source.");
            var fixedEffect = deferred.Inspect(() => Prepare(ownerA, once, -1));
            world.RetainMapCombatEffectProduction(deferred, fixedEffect);
            world.RetainMapSceneEventProductionAllowance(deferred, 4096);
            Require(deferred.Install(() => world.TryCommitCombatEffectState(fixedEffect)),
                "Actual Map fixed effect installation failed after admission.");
            installed = true;
            Require(world.MapSceneEventProductionOutstanding(leaseA) == 4096
                && world.PeekMapProducedSceneEvents(leaseA).Count == 32,
                "Actual Map pending/deferred credits did not share the real 4096 limit.");

            var retirement = runtime.BeginActorRetirementAsync(a.Actor, stop.Token);
            Require(!retirement.IsCompleted, "MapRuntime retirement skipped its installed causal source root.");
            var moved = await runtime.MoveAsync(b.Actor, new(point.X + 1, point.Y + 1,
                point.X + 2, point.Y + 2, [], 0, 0, 0), output, stop.Token).WaitAsync(TimeSpan.FromSeconds(2));
            Require(moved is { Accepted: true } && output.Frames.Count != 0,
                "A's retained full-source retirement blocked B's actual Map command/output.");
            clock.Advance(TimeSpan.FromSeconds(1));
            // Peek does not advance the scene: this observes the real MapRuntime
            // scheduled Dispatch worker progressing B while A is still waiting.
            while (world.PeekMapProducedSceneEvents(leaseB).Count == 0)
                await Task.Delay(10, stop.Token);
            Require(!retirement.IsCompleted && runtime.SceneFaults.Count == 0,
                "A's pending retirement stopped independent Map ticks or faulted the scene.");
            deferred.ConfirmCompletion();
            var prefix = await retirement.WaitAsync(TimeSpan.FromSeconds(2));
            var captured = await runtime.RetireActorAsync(a.Actor, 17, 23, stop.Token).WaitAsync(TimeSpan.FromSeconds(2));
            Require(captured.Detached && captured.NaturalEventPrefix == prefix && captured.CurrentHp == 73
                && captured.PendingSceneEvents.Count == 4096
                && captured.PendingSceneEvents.All(source => source.Owner == leaseA)
                && captured.PendingSceneEvents.Select(source => source.SourceId).Distinct().Count() == 4096
                && captured.PendingSceneEvents.Select(source => source.SourceSequence)
                    .SequenceEqual(captured.PendingSceneEvents.Select(source => source.SourceSequence).Order())
                && captured.PersistentSceneBuffs.Single().EffectId == persistent.Definition.EffectId
                && captured.Enchants.Stacks[persistent.Definition.EffectId] == 1
                && !world.Snapshot().Actors.Any(actor => actor.ActorId == a.Actor.ActorId)
                && runtime.ActiveActorCount == 1,
                "MapRuntime final capture lost HP/effects/source suffix or failed its atomic detach.");
            Require(await runtime.RetireActorAsync(a.Actor, 17, 23, stop.Token) == captured,
                "MapRuntime retirement replay changed the fixed final snapshot.");
            var transported = ArchiveJson.DeserializeValue<MapActorRetirement>(ArchiveJson.ToElement(captured));
            Require(!ReferenceEquals(transported.PendingSceneEvents, captured.PendingSceneEvents),
                "Retirement transport fixture did not create independent source list values.");
            runtime.ValidateRetiredActor(transported);
            RejectCapture(transported with { CurrentHp = transported.CurrentHp + 1 });
            RejectCapture(transported with { Owner = b.Owner });
            RejectCapture(transported with { PendingSceneEvents = transported.PendingSceneEvents.Select((source, index)
                => index == 0 ? source with { SourceId = Guid.NewGuid() } : source).ToArray() });
            void RejectCapture(MapActorRetirement changed)
            {
                try { runtime.ValidateRetiredActor(changed); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Map accepted a changed fixed retirement owner, HP or source body.");
            }
            common.RejectRetirement(a, transported with { CurrentHp = transported.CurrentHp + 1 }, 2);
            runtime.ValidateRetiredActor(transported);
            await common.Complete(a, Guid.NewGuid(), 3, MapCommonKind.Retirement, null, transported);
            runtime.ConfirmRetirement(a.Actor);
            Require(runtime.ActiveActorCount == 1 && runtime.CurrentAdmissions.Count == 1,
                "True participant retirement completion removed the unrelated B actor.");
            var finalB = await runtime.RetireActorAsync(b.Actor, 19, output.Frames.Count, stop.Token);
            await common.Complete(b, Guid.NewGuid(), 2, MapCommonKind.Retirement, null, finalB);
            runtime.ConfirmRetirement(b.Actor);
            Require(finalB.PendingSceneEvents.Count == 1 && runtime.CurrentAdmissions.Count == 0
                && runtime.SceneFaults.Count == 0, "Actual Map final B capture or shutdown drain lost its independent source.");
            Console.WriteLine("VERIFIED real MapRuntime: canonical common admission, 4095 pending + 1 deferred, B movement and scheduled Tick during A retirement, exact 4096/HP/persistent Buff capture, participant completion and detach.");
        }
        finally
        {
            if (installed) deferred?.ConfirmCompletion(); else deferred?.AbortBeforeCommit();
            foreach (var active in runtime.CurrentAdmissions)
            {
                try
                {
                    await runtime.RetireActorAsync(active.Actor, 0, 0, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
                    runtime.ConfirmRetirement(active.Actor);
                }
                catch (Exception error) { Console.WriteLine("MapRuntime fixture cleanup: " + error.Message); }
            }
            try { await runtime.DisposeAsync(); }
            catch (Exception error) { Console.WriteLine("MapRuntime fixture dispose: " + error.Message); }
            await output.DisposeAsync();
        }
    }

    private sealed class CommonFixture(ServiceInstanceIdentity game, ServiceInstanceIdentity map,
        MapCommonParticipantAdapter adapter, MapRuntime runtime)
    {
        private readonly CommonOperationCoordinator coordinator = new(game);
        private readonly CommonParticipantJournal local = new(game);
        internal void VerifyBusinessSource(MapGameBusinessRequest source, MapAssetView view, long sequence, bool rejectBeforePreparation)
            => VerifyBusinessSourcePreparation(adapter, runtime, coordinator, local, game, map,
                source, view, sequence, rejectBeforePreparation);
        internal Task<MapGameBusinessResult> VerifyLocalBusinessSource(MapGameBusinessRequest source, MapAssetView view,
            long sequence, bool abort, MemoryOutput output)
            => VerifyLocalSourceCompletion(adapter, runtime, coordinator, local, game, source, view, sequence, abort, output);
        internal void RejectRetirement(MapActorAdmission actor, MapActorRetirement changed, long sequence)
        {
            var character = CommonParticipantIdentity.ForCharacter(actor.Owner);
            var scene = CommonParticipantIdentity.ForActor(actor.Actor);
            var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(changed));
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var plan = new CommonOperationPlan(new(Guid.NewGuid(), Guid.NewGuid(), actor.Owner, actor.Actor,
                new("map-runtime-capacity", 1, 1, hash, bytes.LongLength), CommonConsistency.OrdinaryMemory, null), [character, scene])
                { CapacityClass = CommonOperationCapacityClass.Completion };
            var request = new MapCommonPrepareRequest(plan, sequence, MapCommonKind.Retirement, Retirement: changed);
            coordinator.Admit(plan, sequence, bytes.LongLength);
            var unpreparedCommit = new CommonDecisionReceipt(plan, Guid.NewGuid(), CommonDecisionKind.Commit,
                [new(plan.Identity, character, Guid.NewGuid(), sequence - 1, hash),
                    new(plan.Identity, scene, Guid.NewGuid(), sequence - 1, hash)], null);
            var positiveWithoutSource = new MapCommonDecisionRequest(unpreparedCommit, scene) { OwnerSubmitSequence = sequence };
            RejectDecision(() => adapter.Decide(game, positiveWithoutSource),
                "An absent Map preparation was fabricated by Commit without its original source.");
            Require(adapter.TryPrepare(game, request) is { Prepared: null, RejectedBeforePreparation: true },
                "Changed retirement proposal acquired a live prepared capability.");
            RejectDecision(() => adapter.Decide(game, positiveWithoutSource),
                "A rejected, unprepared Map proposal was fabricated by Commit without its original source.");
            var abort = coordinator.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Abort);
            coordinator.RecordAborted(game, local.RejectBeforePreparation(game, abort, character, sequence, bytes.LongLength));
            RejectDecision(() => adapter.Decide(game, new(abort, scene) { OwnerSubmitSequence = sequence }),
                "Unprepared Abort recovered without its actual original fixed preparation.");
            RejectDecision(() => adapter.Decide(game, new(abort, scene) { OwnerSubmitSequence = sequence,
                OriginalPreparation = request with { Retirement = changed with { CurrentHp = changed.CurrentHp + 1 } } }),
                "Unprepared Abort recovered after its original source body changed.");
            RejectDecision(() => adapter.Decide(game, new(abort, scene) { OwnerSubmitSequence = sequence + 1,
                OriginalPreparation = request }), "Unprepared Abort recovered after its original source sequence changed.");
            var remote = adapter.Decide(game, new(abort, scene) { OwnerSubmitSequence = sequence, OriginalPreparation = request });
            Require(remote.Aborted is not null && remote.Applied is null,
                "Rejected retirement proposal could not finish its exact negative Abort.");
            Require(adapter.Decide(game, new(abort, scene) { OwnerSubmitSequence = sequence, OriginalPreparation = request }) == remote,
                "Original unprepared Abort replay changed its exact negative receipt.");
            coordinator.RecordAborted(map, remote.Aborted!);
        }
        private static void RejectDecision(Action execute, string message)
        {
            try { execute(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException(message);
        }
        internal async Task Complete(MapActorAdmission actor, Guid root, long sequence, MapCommonKind kind,
            MapAssetView? view, MapActorRetirement? retirement, Action? afterPrepare = null, Action? afterApply = null)
        {
            var character = CommonParticipantIdentity.ForCharacter(actor.Owner);
            var scene = CommonParticipantIdentity.ForActor(actor.Actor);
            var body = ArchiveJson.Canonicalize(ArchiveJson.ToElement<object>(retirement is null ? actor : retirement));
            var hash = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
            var plan = new CommonOperationPlan(new(root, Guid.NewGuid(), actor.Owner, actor.Actor,
                new("map-runtime-capacity", 1, 1, hash, body.LongLength), CommonConsistency.OrdinaryMemory, null), [character, scene])
                { CapacityClass = kind == MapCommonKind.Retirement ? CommonOperationCapacityClass.Completion : CommonOperationCapacityClass.Data };
            coordinator.Admit(plan, sequence, body.LongLength);
            var gamePrepared = local.Prepare(plan, character, sequence, Guid.NewGuid(), sequence - 1, hash, body.LongLength);
            var mapPrepared = adapter.Prepare(game, new(plan, sequence, kind,
                Admission: kind == MapCommonKind.Admission ? actor : null, ProposedAssets: view, Retirement: retirement));
            coordinator.RecordPrepared(game, gamePrepared); coordinator.RecordPrepared(map, mapPrepared);
            afterPrepare?.Invoke();
            var decision = coordinator.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Commit);
            local.ObserveDecision(game, decision, character);
            coordinator.RecordApplied(game, local.RecordApplied(plan.Identity, character, sequence));
            var positiveWithoutSource = new MapCommonDecisionRequest(decision, scene) { OwnerSubmitSequence = sequence };
            Require(positiveWithoutSource.OriginalPreparation is null,
                "Positive Commit unexpectedly duplicated its already prepared source body.");
            var remote = adapter.Decide(game, positiveWithoutSource);
            Require(remote.Applied is not null && remote.Aborted is null
                && adapter.Decide(game, positiveWithoutSource) == remote,
                "Actual Prepared Commit without a duplicated preparation lost its fixed Applied receipt or replay fence.");
            coordinator.RecordApplied(map, remote.Applied!);
            afterApply?.Invoke();
            var finalize = coordinator.DecideFinalize(plan.Identity, Guid.NewGuid());
            local.ObserveFinalize(game, finalize, character);
            coordinator.RecordFinalized(game, local.RecordFinalized(plan.Identity, character));
            var proof = coordinator.RecordFinalized(map, adapter.Finalize(game, new(finalize, scene)))!;
            coordinator.RecordCompletionConfirmed(game, local.ConfirmCompletion(game, proof, character));
            await VerifyReleaseRequiresLocalConfirmation(adapter, game, proof, scene);
            var completed = coordinator.RecordCompletionConfirmed(map, adapter.Confirm(game, new(proof, scene)));
            await VerifyCompactRelease(adapter, runtime, game, completed, scene);
        }
    }

    private static async Task VerifyAsyncPublicationGate(ZoneSceneDefinition scene, ScenePlayerLease a,
        ScenePlayerLease b, CharacterInitialProfile profile)
    {
        await using var viewA = new ZoneSceneRuntime(scene, a);
        await using var viewB = new ZoneSceneRuntime(scene, b);
        var gate = (SemaphoreSlim)typeof(ZoneSceneRuntime).GetField("updateGate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(viewA)!;
        var returned = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var enqueued = 0; await gate.WaitAsync();
        try
        {
            _ = Task.Run(() =>
            {
                try { returned.TrySetResult(viewA.EnqueueCommittedResultAsync(profile, [], _ => Interlocked.Increment(ref enqueued))); }
                catch (Exception error) { returned.TrySetException(error); }
            });
            var original = await returned.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Require(!original.IsCompleted && enqueued == 0, "A publication failed to retain its actual view dependency asynchronously.");
            await viewB.EnqueueCommittedResultAsync(profile, [], _ => { }).WaitAsync(TimeSpan.FromSeconds(2));
            gate.Release();
            await original.WaitAsync(TimeSpan.FromSeconds(2));
            Require(enqueued == 1, "An awaited publication was lost or installed more than once.");
        }
        finally { if (gate.CurrentCount == 0) gate.Release(); }
    }
    private sealed class NoAssetCosts : IMapGameAssets
    {
        public Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("This Map retirement fixture must not request asset/PG mutations.");
    }
    private sealed class MemoryOutput : IGameConnection, IMapPublicationContext
    {
        internal ConcurrentQueue<byte[]> Frames { get; } = new();
        internal ConcurrentQueue<(long Prefix, Guid Root)> CommonPublications { get; } = new();
        private readonly AsyncLocal<long> inputPrefix = new();
        public long CurrentInputPrefix => inputPrefix.Value;
        internal IDisposable BindInput(long prefix)
        {
            var previous = inputPrefix.Value; inputPrefix.Value = prefix;
            return new MemoryScope(() => inputPrefix.Value = previous);
        }
        public IDisposable BindPublication(long prefix, CommonCompletionProof completion) => BindInput(prefix);
        public IDisposable BindInputPrefix(long inputPrefix) => BindInput(inputPrefix);
        public IDisposable BindCommonCompletion(CommonCompletionProof completion) => new MemoryScope(() => { });
        public void EnqueueCommonResult(long prefix, CommonCompletionProof completion, IReadOnlyList<byte[]> frames)
        {
            CommonPublications.Enqueue((prefix, completion.Finalize.Commit.Plan.Identity.OperationId));
            foreach (var frame in frames) Frames.Enqueue(frame.ToArray());
        }
        private sealed class MemoryScope(Action close) : IDisposable { public void Dispose() => close(); }
        public bool IsClosed { get; private set; }
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
            { cancellationToken.ThrowIfCancellationRequested(); Frames.Enqueue(payload.ToArray()); return Task.CompletedTask; }
        public async Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
            { foreach (var frame in frames) await SendAsync(frame, cancellationToken); }
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public async Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
            { if (!eligible()) return false; await SendAsync(payload, cancellationToken); return true; }
        public void Abort(Exception? reason = null) => IsClosed = true;
        public ValueTask DisposeAsync() { IsClosed = true; return ValueTask.CompletedTask; }
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero) + TimeSpan.FromTicks(GetTimestamp());
        internal void Advance(TimeSpan value) => Interlocked.Add(ref ticks, value.Ticks);
    }
    private static CandidateCombatEffectProgram Program(uint id, uint period)
        => new(new(id, id.ToString(), 1, 1, 0, period, 0, 0, 1, [], [], 0, 0,
            new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], [], []);
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Require(bool accepted, string message) { if (!accepted) throw new InvalidOperationException(message); }
}
