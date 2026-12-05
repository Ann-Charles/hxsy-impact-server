using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;
using Impact.Service.Contracts;
using Impact.World.Operations;

// Concentrated regression of the public role/source/persistence entrances.
// The blocked adapter controls storage timing; it does not replace the asset
// coordinator, capacity accounting, scene retirement planner or common journal.
internal static class SceneEventCapacityRegressionTests
{
    private const long Now = 1_800_000_000_000;
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    private static readonly ScenePlayerLease Lease = new(11, Id("actor-lease"));

    internal static Task PureStateAndAck()
    {
        foreach (var scenario in new[] { "same", "foreign", "mixed" })
        {
            var queued = Queue(8192, index => scenario == "same" ? 2u : scenario == "foreign" ? 4u : index % 2 == 0 ? 2u : 4u, scenario);
            var pending = Produced(4096, index => scenario == "same" ? 2u : scenario == "foreign" ? 4u : index % 2 == 0 ? 2u : 9u, scenario);
            var original = (new CharacterQuestAssetState { PendingSceneEvents = queued }).Freeze();
            var root = Id("retire-" + scenario);
            var after = GameSceneEventBusiness.RetireSceneGraphs(original, 2, root, Lease, pending, Now).Freeze();
            var expected = scenario == "same" ? 0 : scenario == "foreign" ? 12288 : 6144;
            Check(after.PendingSceneEvents.Count == expected && after.SceneEventProgress.Count == 0,
                $"{scenario}: retirement expanded undispatched sources or lost foreign roots.");
            var receipt = after.SceneEventRetirements.Single();
            Check(receipt.RetirementId == root && receipt.Owner == Lease && receipt.SourceCount == pending.Count(value => value.MapId == 2)
                && receipt.QueuedSourceCount == queued.Count(value => value.MapId == 2), $"{scenario}: wrong fixed retirement summary.");
            Check(after.PendingSceneEvents.All(value => value.MapId != 2)
                && after.PendingSceneEvents.All(value => value.DueUtcMs >= Now), $"{scenario}: canceled map sources survived or foreign deadlines changed.");
            var replay = GameSceneEventBusiness.RetireSceneGraphs(after, 2, root, Lease, pending, Now);
            Check(ReferenceEquals(replay, after), $"{scenario}: original retirement replay created another mutation.");
            var changed = pending.ToArray(); changed[0] = changed[0] with { SourceId = Id("changed-" + scenario) };
            Throws<InvalidDataException>(() => GameSceneEventBusiness.RetireSceneGraphs(after, 2, root, Lease, changed, Now));
            Throws<InvalidDataException>(() => GameSceneEventBusiness.RetireSceneGraphs(after, 2, root,
                Lease with { Token = Id("wrong-lease") }, pending, Now));
            var encoded = ArchiveDomainJson.Encode(after);
            var decoded = ArchiveDomainJson.Decode<CharacterQuestAssetState>(encoded).Freeze();
            Check(Hash(decoded) == Hash(after), $"{scenario}: compact queue/receipt changed through Archive encoding.");
            var laterRoot = Id("later-" + scenario);
            var newer = GameSceneEventBusiness.RetireSceneGraphs(after, 2, laterRoot, Lease, [], Now + 1).Freeze();
            var acknowledged = newer.AcknowledgeSaved(after).Freeze();
            Check(acknowledged.SceneEventRetirements is [{ RetirementId: var remaining }] && remaining == laterRoot
                && acknowledged.PendingSceneEvents.SequenceEqual(after.PendingSceneEvents), $"{scenario}: an old save ACK erased a later receipt or pending source.");
        }
        LegacyNormalizationAndFreeze();
        Console.WriteLine("VERIFIED scene capacity pure: 8192+4096 same/foreign/mixed; immutable Freeze, complete-source replay hash, Archive roundtrip and stale ACK isolation.");
        return Task.CompletedTask;
    }

    private static void LegacyNormalizationAndFreeze()
    {
        var source = Id("legacy-source");
        var origin = new MapSceneEventOrigin(Id("legacy-run"), MapSceneEventOriginKind.Runtime, 4, 25, 0, 0) { OriginIdentity = source };
        var mutable = Queue(8192, _ => 4, "freeze");
        var frozen = (new CharacterQuestAssetState { PendingSceneEvents = mutable }).Freeze();
        var first = frozen.PendingSceneEvents[0]; mutable[0] = mutable[0] with { EventId = 999 };
        Check(frozen.PendingSceneEvents[0] == first, "Freeze retained a caller-owned compact source array.");
        var legacy = (new CharacterQuestAssetState
        {
            SceneEventProgress = [new(origin, new(0, 1, [new(25, Now + 7000, 1)], null, false))]
        }).Freeze();
        Check(legacy.SceneEventProgress.Count == 0 && legacy.PendingSceneEvents is [{ SourceId: var preserved, SourceSequence: 0, DueUtcMs: var due }]
            && preserved == source && due == Now + 7000, "Old undispatched progress was not compacted without inventing a sequence or deadline.");
        Throws<InvalidDataException>(() => (new CharacterQuestAssetState { PendingSceneEvents = [first, first] }).Freeze());
    }

    internal static async Task MemoryCapacityAndIsolation()
    {
        var persistence = new ControlledPersistence();
        persistence.Seed(1, new CharacterQuestAssetState { PendingSceneEvents = Queue(8192, _ => 4, "memory") });
        // Four total workers provide two foreground and two background lanes;
        // a single background worker cannot execute B while the timing adapter
        // deliberately blocks A inside its synchronous storage call.
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(PersistenceWorkers: 4, SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 600000, SaveRetryMilliseconds: 20));
        await assets.PrepareAsync(1, 1); await assets.PrepareAsync(1, 5);
        Check(assets.ShardFor(1) == assets.ShardFor(5), "Isolation fixture did not select roles in the same logical shard.");
        var game = Instance(ServiceKind.Game, "memory-game"); var map = Instance(ServiceKind.Map, "memory-map");
        var owner = assets.CaptureCommonOwner(game, 1, 1) ?? throw new InvalidOperationException("Missing acquired common owner.");
        var actor = new SceneActorIdentity(new("S002", 0, 1, map), Lease.ActorId, Lease.Token, Id("memory-incarnation"));
        var pending = Produced(4096, _ => 4, "memory"); var root = Id("memory-retirement");
        var before = Read(assets, 1); var plannerCalls = 0;
        var identity = new CommonOperationIdentity(root, Id("memory-command"), owner, actor, Payload("capacity-retirement", pending), CommonConsistency.OrdinaryMemory, null);
        var candidate = assets.PlanCommonMutation(game, identity, context =>
        {
            plannerCalls++;
            var quests = GameSceneEventBusiness.RetireSceneGraphs(context.State.Quests, 2, root, Lease, pending, Now);
            return new CharacterAssetMutation<CharacterQuestAssetState>(context.State.Inventory, context.State.Profile, quests) { Quests = quests };
        }, Fingerprint);
        var reserved = Math.Max(candidate.RequiredBytes, identity.FixedProposal.SerializedBytes * 2 + 4096);
        assets.RequireCommonProposalCapacity(game, candidate, CommonOperationCapacityClass.Completion, reserved);
        Check(Read(assets, 1).LocalSequence == before.LocalSequence && Read(assets, 1).Quests.PendingSceneEvents.Count == 8192,
            "Planning installed the retirement before common completion.");
        persistence.BlockRole = 1; persistence.ThrowAfterCommitRole = 1;
        var plan = new CommonOperationPlan(identity, [CommonParticipantIdentity.ForCharacter(owner), CommonParticipantIdentity.ForActor(actor)])
        { CapacityClass = CommonOperationCapacityClass.Completion };
        Task? firstFlush = null;
        try
        {
            CompleteCommon(assets, game, map, plan, candidate, reserved, () =>
            {
                Check(Read(assets, 1).Quests.PendingSceneEvents.Count == 8192, "Half-applied role state escaped its common before-image.");
                firstFlush = assets.FlushAsync(1);
                Check(!firstFlush.IsCompleted, "Storage crossed the unresolved common participant fence.");
            });
            await persistence.SaveEntered.Task.WaitAsync(Bound);
            var replay = assets.PlanCommonMutation<CharacterQuestAssetState>(game, identity, _ => throw new InvalidOperationException("Original planner reran."), Fingerprint);
            Check(plannerCalls == 1 && Hash(replay.Result) == Hash(candidate.Result), "Known common replay recalculated the original retirement.");
            var secondRoot = Id("memory-later-root");
            assets.Mutate(1, 1, context =>
            {
                var quests = GameSceneEventBusiness.RetireSceneGraphs(context.State.Quests, 2, secondRoot, Lease, [], Now + 1);
                return new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Quests = quests };
            });
            assets.Mutate(1, 5, context => new CharacterAssetMutation<bool>(context.State.Inventory,
                context.State.Profile with { Level = checked((ushort)(context.State.Profile.Level + 1)) }, true));
            await assets.FlushAsync(5).WaitAsync(Bound);
            Check(!firstFlush!.IsCompleted && Read(assets, 5).PersistedSequence == 1,
                "A blocked full-role save delayed unrelated B in the same shard.");
            var status = assets.BufferStatus(1)!;
            Check(status.EstimatedPendingBytes <= 4 * 1024 * 1024 && status.PendingRetainedRecords <= 16384,
                "Full source retirement exceeded the unchanged shared pending budgets.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Scene capacity memory original failure before cleanup: " + error);
            throw;
        }
        finally { persistence.AllowSave.Set(); }
        await firstFlush!.WaitAsync(Bound);
        var afterAck = Read(assets, 1);
        Check(afterAck.Quests.PendingSceneEvents.Count == 12288 && afterAck.Quests.SceneEventRetirements.Any(value => value.RetirementId == Id("memory-later-root")),
            "Late first-batch ACK replaced the newer role state.");
        await assets.FlushAsync(1).WaitAsync(Bound);
        Check(Read(assets, 1).Quests.SceneEventRetirements.Count == 0
            && persistence.Calls.Where(value => value.CharacterId == 1 && value.LastSequence == 1).Select(value => value.Id).Distinct().Count() == 1
            && persistence.AppliedBatches == 3, "Unknown commit retry changed its batch root or duplicated retirement receipts.");
        Check(assets.CaptureCommonCommittedSave(owner) is null, "A plain Save version was incorrectly promoted to native Archive Committed evidence.");
        Console.WriteLine("VERIFIED scene capacity memory: completion-lane full retirement, common before-images, fixed unknown-save retry, stale ACK and same-shard B isolation.");
    }

    internal static Task CanonicalWindowAndProgress()
    {
        var resources = Resources();
        BusinessDatabaseTarget target = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "catalog-only-unused.db");
        var inventory = new InventoryStore(target, _ => null);
        var missions = new ClientQuestCatalog(resources);
        var events = new ClientQuestSceneEventCatalog(resources);
        var store = new NativeQuestStore(target, missions, QuestTransactionalEffects.ForInventoryRewards(inventory), sceneEvents: events);
        var services = new QuestSessionServices(missions, store, _ => store, events);
        var server = new LocalServer(new(Directory.GetCurrentDirectory(), ExternalListenersEnabled: false), new CharacterStore(target), inventoryStore: inventory, questServices: services);
        var business = new GameSceneEventBusiness(server);
        var queued = Queue(512, _ => 2, "window", eventId: 25);
        var state = (new CharacterQuestAssetState { PendingSceneEvents = queued }).Freeze();
        var selected = business.PrepareRegistrations(state, 2, Now);
        Check(selected.Registrations.Count == 128 && selected.Quests.SceneEventProgress.Count == 0
            && selected.Quests.PendingSceneEvents.Count == 512, "The actual 128 window expanded all queued Runtime roots.");
        var first = selected.Registrations[0];
        Check(MapSceneEventProgression.Dispatch(first.Progress, Now - 1) is null, "Fixed source was dispatched before its retained deadline.");
        var cursor = MapSceneEventProgression.Dispatch(first.Progress, Now)!;
        var graph = events.GetForMap(2, first.Origin.RootEventId).Graph ?? throw new InvalidOperationException("Canonical graph missing.");
        var step = new MapSceneEventStep(first.Origin, first.Progress, cursor, true, []);
        var advanced = MapSceneEventProgression.Advance(step, graph.Events[cursor.EventId], Now, true);
        state = (state with
        {
            PendingSceneEvents = state.PendingSceneEvents.Where(value => value.SourceId != first.Origin.OriginIdentity).ToArray(),
            SceneEventProgress = [new(first.Origin, advanced)]
        }).Freeze();
        var resumed = business.PrepareRegistrations(state, 2, Now + 1000);
        Check(resumed.Registrations.Count == 128 && resumed.Registrations.Any(value => value.Origin == first.Origin && Hash(value.Progress) == Hash(advanced))
            && resumed.Quests.SceneEventProgress.Count == 1 && resumed.Quests.PendingSceneEvents.Count == 511,
            "Reentry recomputed an active cursor or expanded the rest of its queue.");
        var saved = ArchiveDomainJson.Decode<CharacterQuestAssetState>(ArchiveDomainJson.Encode(state)).Freeze();
        Check(Hash(saved) == Hash(state), "A retained active cursor or compact deadlines changed through snapshot recovery.");
        Console.WriteLine("VERIFIED scene capacity canonical: 128 Runtime registrations, due boundary, real canonical progression, active-first window and Archive restore.");
        return Task.CompletedTask;
    }

    internal static async Task PostgresRoundTrip()
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("scene-capacity");
        using var scope = fixture.Enter();
        var target = fixture.Target;
        Check(PostgresCharacterAssetSchema.IsInstalled(target), "Current development asset schema requires its explicit upgrade before this regression.");
        var characters = new CharacterStore(target); characters.Initialize();
        var account = fixture.CreateAccount("scene-capacity"); var role = fixture.CreateCharacter(account, 0, "scene-capacity");
        _ = new CharacterProgressStore(target).GetOrCreate(role);
        var inventory = new InventoryStore(target, _ => null); inventory.EnsureInitial(account, role.Id, "scene-capacity", [new(0, 1)], []);
        var persistence = new PostgresCharacterAssetPersistence(target);
        var token = Id("pg-owner-" + role.Id).ToString("N");
        var loaded = persistence.Load(account, role.Id, token, 0);
        try
        {
            var initial = (new CharacterQuestAssetState { PendingSceneEvents = Queue(8192, _ => 4, "pg-" + role.Id) }).Freeze();
            var first = Batch("scene-first-" + role.Id, account, role.Id, token, loaded, 1, loaded.Quests, initial);
            var firstVersion = persistence.Save(first);
            Check(persistence.Save(first) == firstVersion, "PG fixed batch replay applied another version.");
            var fromPg = ReadQuests(target, account, role.Id);
            Check(fromPg.PendingSceneEvents.SequenceEqual(initial.PendingSceneEvents), "PG changed compact source order or fixed deadline.");
            var pending = Produced(4096, _ => 4, "pg-" + role.Id);
            var root = Id("pg-retirement-" + role.Id);
            var after = GameSceneEventBusiness.RetireSceneGraphs(fromPg, 2, root, Lease, pending, Now).Freeze();
            using (var db = BusinessDatabase.Open(target))
            using (var transaction = db.BeginTransaction())
            {
                BusinessDatabase.RequireOwner(db, transaction, account, role.Id);
                PostgresCharacterAssetPersistence.Authorize(db, transaction, role.Id, token);
                CharacterQuestAssetStore.Save(db, transaction, role.Id, fromPg, after);
                // A real rollback, including source rows and retirement receipt.
            }
            Check(ReadQuests(target, account, role.Id).PendingSceneEvents.Count == 8192
                && Count(target, role.Id, "character_scene_event_retirements") == 0, "PG rollback left part of the full handoff.");
            var nextLoad = loaded with { Version = firstVersion, Quests = fromPg };
            var second = Batch("scene-retire-" + role.Id, account, role.Id, token, nextLoad, 2, fromPg, after);
            var version = persistence.Save(second);
            Check(persistence.Save(second) == version && Count(target, role.Id, "character_scene_event_sources") == 12288
                && Count(target, role.Id, "character_scene_event_retirements") == 1, "PG repeated, dropped or partially saved the full retirement.");
            var restored = ReadQuests(target, account, role.Id).Freeze();
            Check(restored.PendingSceneEvents.SequenceEqual(after.PendingSceneEvents)
                && restored.SceneEventRetirements.Single() == after.SceneEventRetirements.Single(), "PG roundtrip changed fixed source or summary values.");
            var frozen = ArchiveAssetBatchAdapter.Freeze(Id("pg-producer"), second, 1);
            foreach (var status in new[] { ArchiveReceiptStatus.Received, ArchiveReceiptStatus.Queued, ArchiveReceiptStatus.CommitUnknown })
                Check(!ArchiveAssetBatchAdapter.TryConfirm(frozen, new(frozen.Identity, frozen.CanonicalPayloadHash, status), out _), "A noncommitted receipt advanced a saved prefix.");
            Check(ArchiveAssetBatchAdapter.TryConfirm(frozen, new(frozen.Identity, frozen.CanonicalPayloadHash, ArchiveReceiptStatus.Committed, version, 2), out var completion)
                && completion!.PersistedSequence == 2, "The actual saved PG version could not confirm its exact frozen batch prefix.");
            Throws<ArchiveProtocolException>(() => ArchiveAssetBatchAdapter.TryConfirm(frozen,
                new(frozen.Identity, new string('0', 64), ArchiveReceiptStatus.Committed, version, 2), out _));
        }
        finally { persistence.Release(role.Id, token); }
        Console.WriteLine("VERIFIED scene capacity PG: selected development schema, 8192+4096 sources, original-batch replay, atomic rollback, complete roundtrip and exact saved-prefix codec checks.");
    }

    private static void CompleteCommon<T>(CharacterAssetCoordinator assets, ServiceInstanceIdentity game, ServiceInstanceIdentity map,
        CommonOperationPlan plan, CharacterCommonAssetProposal<T> candidate, long reserved, Action afterLocalApply)
    {
        var coordinator = new CommonOperationCoordinator(game); var mapJournal = new CommonParticipantJournal(map);
        var actor = CommonParticipantIdentity.ForActor(plan.Identity.Actor);
        coordinator.Admit(plan, 1, reserved);
        var local = assets.PrepareFixedCommonMutation(game, plan, 1, candidate, reserved);
        var remote = mapJournal.Prepare(plan, actor, 1, Id("map-reservation-" + plan.Identity.OperationId), 0, Hash(candidate.Result), reserved);
        coordinator.RecordPrepared(game, local.Prepared); coordinator.RecordPrepared(map, remote);
        var decision = coordinator.Decide(plan.Identity, Id("decision-" + plan.Identity.OperationId), CommonDecisionKind.Commit);
        coordinator.RecordApplied(game, assets.ApplyCommonMutation(game, decision)); afterLocalApply();
        mapJournal.ObserveDecision(game, decision, actor); coordinator.RecordApplied(map, mapJournal.RecordApplied(plan.Identity, actor, 1));
        var finalize = coordinator.DecideFinalize(plan.Identity, Id("finalize-" + plan.Identity.OperationId));
        coordinator.RecordFinalized(game, assets.FinalizeCommonMutation(game, finalize));
        mapJournal.ObserveFinalize(game, finalize, actor);
        var proof = coordinator.RecordFinalized(map, mapJournal.RecordFinalized(plan.Identity, actor)) ?? throw new InvalidOperationException("Missing both-finalized proof.");
        coordinator.RecordCompletionConfirmed(game, assets.ConfirmCommonMutation(game, proof));
        var completed = coordinator.RecordCompletionConfirmed(map, mapJournal.ConfirmCompletion(game, proof, actor));
        assets.ReleaseCommonMutation(game, completed);
    }

    private static CharacterAssetBatch Batch(string id, long account, long role, string token, CharacterAssetLoad loaded,
        long sequence, CharacterQuestAssetState before, CharacterQuestAssetState after)
        => new(id, account, role, token, loaded.OwnerEpoch, loaded.Version, sequence, loaded.Inventory, loaded.Inventory,
            loaded.Profile.ExtendedProperties.GetValueOrDefault((ushort)1), loaded.Profile.ExtendedProperties.GetValueOrDefault((ushort)1))
        { BeforeProfile = loaded.Profile, AfterProfile = loaded.Profile, BeforeQuests = before, AfterQuests = after,
            BeforeRecovery = loaded.Recovery, AfterRecovery = loaded.Recovery };
    private static CharacterQuestAssetState ReadQuests(BusinessDatabaseTarget target, long account, long role)
    { using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(readOnly: true); return CharacterQuestAssetStore.Load(db, tx, account, role); }
    private static long Count(BusinessDatabaseTarget target, long role, string table)
    { using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand(); command.CommandText = $"SELECT count(*) FROM {table} WHERE character_id=@role;"; command.Parameters.AddWithValue("@role", role); return Convert.ToInt64(command.ExecuteScalar()); }
    private static CharacterAssetSnapshot Read(CharacterAssetCoordinator assets, long role)
        => assets.TryRead(1, role, out var state) ? state! : throw new InvalidOperationException("Missing role memory.");
    private static CharacterSceneEventPending[] Queue(int count, Func<int, uint> map, string family, uint eventId = 25)
        => Enumerable.Range(0, count).Select(index => new CharacterSceneEventPending(Id($"{family}/queued/{index}"), map(index), eventId, index + 1, Now + index)).ToArray();
    private static MapSceneEventProducedSource[] Produced(int count, Func<int, uint> map, string family)
        => Enumerable.Range(0, count).Select(index => new MapSceneEventProducedSource(Id($"{family}/produced/{index}"), index + 1,
            map(index), 25, Lease, Id("producer-" + family)) { NotBeforeUtcMs = Now + index }).ToArray();
    private static ClientResourceCatalog Resources() => new(Path.Combine(Directory.GetCurrentDirectory(), "work", "runtime", "sqlite", "impact_client_18_0_1_58.db"),
        "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2", "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
    private static ServiceInstanceIdentity Instance(ServiceKind kind, string name) => new(kind, Id(name + "-deployment"), Id(name + "-instance"));
    private static ServicePayloadIdentity Payload<T>(string schema, T value)
    { var bytes = ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(value)); return new(schema, 1, 1, HashBytes(bytes), bytes.LongLength); }
    private static (string Hash, long Bytes) Fingerprint<T>(CharacterAssetMutation<T> value)
    { var bytes = ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(value)); return (HashBytes(bytes), bytes.LongLength); }
    private static string Hash<T>(T value) => HashBytes(ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(value)));
    private static string HashBytes(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    private static Guid Id(string value) => new(SHA256.HashData(Encoding.UTF8.GetBytes(value)).AsSpan(0, 16));
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Throws<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name + "."); }

    private sealed class ControlledPersistence : ICharacterAssetPersistence
    {
        private readonly ConcurrentDictionary<long, CharacterAssetLoad> roles = new();
        private readonly ConcurrentDictionary<string, long> receipts = new();
        private long itemId; private int paused, lostReply;
        internal long BlockRole, ThrowAfterCommitRole;
        internal int AppliedBatches;
        internal TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim AllowSave { get; } = new(false);
        internal ConcurrentBag<CharacterAssetBatch> Calls { get; } = [];
        internal void Seed(long role, CharacterQuestAssetState quests) => roles[role] = Initial() with { Quests = quests.Freeze() };
        private static CharacterAssetLoad Initial() => new(new([new(0, 1)], []), CharacterInitialProfile.Create(4), 0, 1, []);
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
            => roles.GetOrAdd(character, _ => Initial()) with { InstanceIds = ReserveInstances(reserve) };
        public long Save(CharacterAssetBatch batch)
        {
            Calls.Add(batch); if (receipts.TryGetValue(batch.Id, out var version)) return version;
            if (batch.CharacterId == BlockRole && Interlocked.CompareExchange(ref paused, 1, 0) == 0)
            { SaveEntered.TrySetResult(); Check(AllowSave.Wait(Bound), "Blocked persistence was not released."); }
            var state = roles[batch.CharacterId];
            Check(state.Version == batch.ExpectedVersion, "Fixed batch expected a stale persistence version.");
            version = state.Version + 1;
            roles[batch.CharacterId] = state with { Inventory = batch.After, Profile = batch.AfterProfile!,
                Quests = batch.AfterQuests.WithoutPendingAudits(), Version = version, LastSavedSequence = batch.LastSequence };
            receipts[batch.Id] = version; Interlocked.Increment(ref AppliedBatches);
            if (batch.CharacterId == ThrowAfterCommitRole && Interlocked.CompareExchange(ref lostReply, 1, 0) == 0)
                throw new TimeoutException("Controlled lost response after the real adapter state committed.");
            return version;
        }
        public IReadOnlyList<long> ReserveInstances(int count) => Enumerable.Range(0, count).Select(_ => Interlocked.Increment(ref itemId)).ToArray();
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases) => leases.Select(value => value.Character).ToArray();
        public void Release(long character, string token) { }
    }
}
