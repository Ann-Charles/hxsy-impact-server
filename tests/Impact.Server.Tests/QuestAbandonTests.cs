using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestAbandonTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore("work/tmp/quest-abandon-20261016/absent.db", items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var business = new GameQuestBusiness(new(catalog, store, _ => store), new(resources), inventory);
        var bag = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Bag, 1), new(2, 18, InventoryContainerKind.Equipment)], []);
        var profile = equipment.Rebuild(CharacterInitialProfile.Create(4), bag).Profile;
        foreach (var mission in new uint[] { 3235, 3237, 3238 })
            foreach (var status in new[] { QuestStatus.Active, QuestStatus.Ready })
            {
                var definition = catalog.Get(mission)!;
                var itemIds = definition.CompletionItemCleanup.Instructions.Select(value => uint.Parse(value.Arguments[0])).ToArray();
                var state = new CharacterAssetSnapshot(bag with { Items = itemIds.Select((id, index) =>
                    new InventoryItem(index + 1, 191, 0, (ushort)index, id, 1)).Append(new(100, 191, 1, 0, itemIds[0], 1)).ToArray() },
                    profile with { QuestTrackingSlots = [new(mission, 1), new(4, 3)] }, 1, 0, 0)
                { Quests = CharacterQuestAssetState.Empty with
                    { Progress = new Dictionary<uint, QuestProgress> { [3234] = new(3234, QuestStatus.Completed, 3), [mission] = new(mission, status, 2) },
                      Objectives = new Dictionary<QuestObjectiveKey, long> { [new(mission, 1)] = 1 },
                      SceneBuffs = mission == 3237 ? new Dictionary<uint, QuestPersistentSceneBuff> { [45134] = new(1, 1, 0, false) }
                        : CharacterQuestAssetState.Empty.SceneBuffs } };
                var planned = Plan(business, state, mission);
                Require(planned.Changed && !planned.Quests!.Progress.ContainsKey(mission)
                    && planned.Quests.Progress[3234] == state.Quests.Progress[3234]
                    && planned.Quests.Objectives.Count == 0 && planned.Inventory.Items.Single().ContainerId == 1
                    && planned.Profile.Experience == state.Profile.Experience && planned.Profile.ExtendedProperties == state.Profile.ExtendedProperties
                    && planned.Profile.QuestTrackingSlots!.SequenceEqual(new QuestTrackingSlot[] { new(4, 3) }),
                    $"Abandon {mission}/{status} lost completed history, bag scope, currency/XP or tracking.");
                var reset = Array.FindIndex(planned.Result.Frames, frame => Reset(frame, mission));
                Require(reset >= 0 && Array.FindIndex(planned.Result.Frames, frame => Id(frame) == InventoryPackets.RemoveItemMessage) < reset
                    && planned.Result.Frames.All(frame => Id(frame) != QuestPackets.SnapshotMessage && Id(frame) != QuestPackets.WindowMessage),
                    "Abandon omitted native reset, replaced all tracking or fabricated a finish window.");
                if (mission == 3237) Require(planned.Result.RemoveEffects.Contains(45134u) && planned.Quests!.SceneBuffs.Count == 0,
                    "Abandon lost its existing shared scene Buff removal capability.");
                var after = state with { Inventory = planned.Inventory, Profile = planned.Profile, Quests = planned.Quests! };
                Require(!Plan(business, after, mission).Changed && Reset(Plan(business, after, mission).Result.Frames.Last(), mission),
                    "Duplicate abandon changed assets or failed to reconcile native state.");
                Require(state.Quests.Progress[mission].Status == status && state.Inventory.Items.Count == itemIds.Length + 1,
                    "Planning mutated its immutable source before common completion.");
                if (mission == 3235)
                {
                    var reopened = store.PlanOperationMemory(Context(after), 161, 191, mission, QuestOperation.Accept);
                    Require(reopened.Result.Commit.Planning.Success && reopened.Inventory.Items.Any(value => value.ContainerId == 0 && value.TemplateId == 30297),
                        "Abandon did not permit reacceptance with its normal tool grant.");
                }
                ExpectFailure(() => Plan(business, state with { Quests = state.Quests with
                    { Progress = state.Quests.Progress.ToDictionary(pair => pair.Key, pair => pair.Key == mission
                        ? pair.Value with { Status = QuestStatus.Completed } : pair.Value) } }, mission));
            }
        VerifySceneReaccept();
        VerifySharedAndBranches();
        Require(!File.Exists("work/tmp/quest-abandon-20261016/absent.db"), "Pure abandon opened business storage.");
        await VerifyPersistence();
        Console.WriteLine("VERIFIED current C59378 operation5 without NPC/window: Active/Ready tool, potion and collection cleanup; counters/tracking reset, completed history/XP/currency protected, duplicate and reaccept; source graph termination/fresh root, shared item/branch guards and PG save/reload.");

        void VerifySceneReaccept()
        {
            var initial = new CharacterAssetSnapshot(bag, profile, 1, 0, 0) { Quests = CharacterQuestAssetState.Empty with
                { Progress = new Dictionary<uint, QuestProgress> { [3235] = new(3235, QuestStatus.Completed, 2) } } };
            var accepted = store.PlanOperationMemory(Context(initial), 161, 191, 3236, QuestOperation.Accept);
            Require(accepted.Result.Commit.Planning.Success && accepted.Quests!.SceneEvents.Count == 1, "Canonical event acceptance fixture failed.");
            var old = accepted.Quests!.SceneEvents.Values.Single();
            var origin = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Quest, 2, old.EventId, old.StartNpc, 0)
                { QuestKey = old.Key, OriginIdentity = old.SourceIdentity };
            var state = initial with { Inventory = accepted.Inventory, Profile = accepted.Profile,
                Quests = accepted.Quests with { SceneEventProgress = [new(origin, MapSceneEventProgression.Start(origin, 0))] } };
            var abandoned = store.PlanAbandonMemory(Context(state), 161, 191, 3236);
            Require(abandoned.Quests!.SceneEvents.Values.Single().Completed && abandoned.Quests.SceneEventProgress.Single().Progress is
                { Completed: true, StepSequence: 1, Pending.Count: 0, Cursor: null }, "Abandon left live event outboxes/callbacks.");
            var transported = ArchiveDomainJson.Decode<CharacterQuestAssetState>(ArchiveDomainJson.Encode(abandoned.Quests));
            Require(transported.Freeze().RetiredQuestSceneSources.Single().SourceIdentity == old.SourceIdentity,
                "Archive typed snapshot lost the exact retired task source.");
            var after = state with { Inventory = abandoned.Inventory, Profile = abandoned.Profile, Quests = abandoned.Quests };
            var again = store.PlanOperationMemory(Context(after), 161, 191, 3236, QuestOperation.Accept);
            Require(again.Result.Commit.Planning.Success && !again.Quests!.SceneEvents.Values.Single().Completed
                && again.Quests.SceneEvents.Values.Single().SourceIdentity != old.SourceIdentity,
                "Immediate reaccept collided with the unsaved terminal root or reused its old identity.");
        }

        void VerifySharedAndBranches()
        {
            var definition = catalog.Get(3235)!;
            var scripts = definition.Scripts.ToDictionary();
            scripts[QuestPhase.AcceptAction] = QuestDefinition.ParseScript("#:AcceptCloseMission 3236", QuestPhase.AcceptAction);
            var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, new QuestStarterEffects(resources, inventory).ItemFactory);
            var selected = definition with { Scripts = scripts };
            var isolated = new NativeQuestStore(inventory.DatabasePath, id => id == 3235 ? selected : catalog.Get(id), effects);
            var state = new CharacterAssetSnapshot(bag with { Items = [new(1, 191, 0, 0, 30297, 1)] },
                profile with { QuestDisabledMissions = [3236] }, 1, 0, 0)
                { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress> { [3235] = new(3235, QuestStatus.Active, 1) } } };
            var reopened = isolated.PlanAbandonMemory(Context(state), 161, 191, 3235);
            Require(reopened.Result.ReopenedMissions.SequenceEqual(new uint[] { 3236 }) && reopened.Profile.QuestDisabledMissions.Count == 0,
                "Abandon did not reopen its unaccepted disabled branch.");
            selected = selected with { FlagsRaw = 1 };
            ExpectFailure(() => isolated.PlanAbandonMemory(Context(state), 161, 191, 3235));
            selected = definition;
            var sharedDefinition = definition with { Id = 49950 };
            isolated = new NativeQuestStore(inventory.DatabasePath, id => id == 49950 ? sharedDefinition : catalog.Get(id), effects);
            var shared = state with { Quests = state.Quests with { Progress = state.Quests.Progress.Append(
                new KeyValuePair<uint, QuestProgress>(49950, new(49950, QuestStatus.Active, 1))).ToDictionary() } };
            Require(isolated.PlanAbandonMemory(Context(shared), 161, 191, 3235).Inventory.Items.Count == 1,
                "Abandon consumed a template referenced by another active task.");
        }

        async Task VerifyPersistence()
        {
            await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("quest-abandon");
            using var scope = fixture.Enter();
            var account = fixture.CreateAccount("abandon"); var character = fixture.CreateCharacter(account, 0, "任务放弃");
            new CharacterProgressStore(fixture.Target).GetOrCreate(character);
            var persistedInventory = new InventoryStore(fixture.Target, items.GetItem);
            persistedInventory.EnsureInitial(account, character.Id, "abandon-repro", [new(0, 8), new(1, 18, InventoryContainerKind.Equipment)],
                [new(0, 0, 30298, 2), new(0, 1, 30299, 1)]);
            var persistedStore = NativeQuestStore.CreateCurrent(fixture.Target, resources, persistedInventory, equipment);
            var assets = fixture.Target.EnableAssets(); var session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
            assets.Mutate(account, character.Id, source => new CharacterAssetMutation<bool>(source.State.Inventory,
                source.State.Profile with { QuestTrackingSlots = [new(3238, 1)] }, true) { Quests = source.State.Quests with
                { Progress = new Dictionary<uint, QuestProgress> { [3237] = new(3237, QuestStatus.Completed, 2), [3238] = new(3238, QuestStatus.Ready, 2) },
                  Objectives = new Dictionary<QuestObjectiveKey, long> { [new(3238, 1)] = 1 } } });
            await assets.FlushAsync(character.Id);
            assets.Mutate(account, character.Id, source => persistedStore.PlanAbandonMemory(source, account, character.Id, 3238));
            await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
            session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
            var loaded = await assets.ReadAsync(account, character.Id);
            Require(!loaded.Quests.Progress.ContainsKey(3238) && loaded.Quests.Objectives.Count == 0
                && loaded.Quests.Progress[3237].Status == QuestStatus.Completed && loaded.Inventory.Items.Count == 0
                && loaded.Profile.QuestTrackingSlots is { Count: 0 }, "PG reload resurrected abandoned state, items or tracking.");
            var accepted = assets.Mutate(account, character.Id, source => persistedStore.PlanOperationMemory(source, account,
                character.Id, 3238, QuestOperation.Accept));
            Require(accepted.Commit.Planning.Success, "Persisted abandon could not accept its ordinary task again.");
            // The same account exercises a real saved event source, then
            // abandon/reaccept twice before a single async save. No per-action
            // Flush is allowed to hide the old/new outbox identity collision.
            assets.Mutate(account, character.Id, source => new CharacterAssetMutation<bool>(source.State.Inventory,
                source.State.Profile, true) { Quests = source.State.Quests with { Progress = source.State.Quests.Progress
                    .Append(new KeyValuePair<uint, QuestProgress>(3235, new(3235, QuestStatus.Completed, 2))).ToDictionary() } });
            assets.Mutate(account, character.Id, source => persistedStore.PlanOperationMemory(source, account, character.Id, 3236, QuestOperation.Accept));
            assets.Mutate(account, character.Id, source =>
            {
                var root = source.State.Quests.SceneEvents.Values.Single();
                var origin = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Quest, 2, root.EventId, root.StartNpc, 0)
                    { QuestKey = root.Key, OriginIdentity = root.SourceIdentity };
                return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
                { Quests = source.State.Quests with { SceneEventProgress = [new(origin, MapSceneEventProgression.Start(origin, 0))] } };
            });
            await assets.FlushAsync(character.Id);
            var oldSource = (await assets.ReadAsync(account, character.Id)).Quests.SceneEvents.Values.Single().SourceIdentity;
            for (var cycle = 0; cycle < 2; cycle++)
            {
                assets.Mutate(account, character.Id, source => persistedStore.PlanAbandonMemory(source, account, character.Id, 3236));
                assets.Mutate(account, character.Id, source => persistedStore.PlanOperationMemory(source, account, character.Id, 3236, QuestOperation.Accept));
            }
            var freshSource = (await assets.ReadAsync(account, character.Id)).Quests.SceneEvents.Values.Single().SourceIdentity;
            Require(freshSource != oldSource, "Event reaccept reused its saved source.");
            await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
            session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
            var graphReloaded = await assets.ReadAsync(account, character.Id);
            Require(graphReloaded.Quests.SceneEvents.Values.Single().SourceIdentity == freshSource
                && graphReloaded.Quests.RetiredQuestSceneSources.Count == 0 && graphReloaded.Quests.SceneEventProgress.Count == 0,
                "Coalesced save resurrected old event source/callbacks or retained acknowledged tombstones.");
            assets.Mutate(account, character.Id, source => persistedStore.PlanAbandonMemory(source, account, character.Id, 3236));
            await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
            session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
            var retiredReloaded = await assets.ReadAsync(account, character.Id);
            Require(!retiredReloaded.Quests.Progress.ContainsKey(3236) && retiredReloaded.Quests.SceneEvents.Count == 0,
                "Saved abandonment restarted its event source on reentry.");
            await assets.DetachAsync(character.Id, session);
        }

        CharacterAssetMutation<GameQuestBusinessResult> Plan(GameQuestBusiness adapter, CharacterAssetSnapshot state, uint mission)
        {
            var packet = new PacketWriter(QuestPackets.OperationMessage).U16(5).U32(mission).U32(uint.MaxValue).Build();
            return adapter.Plan(Context(state), new(191, 161, 0, "Abandon", 4, new byte[32]), new(), QuestPackets.OperationMessage,
                new(packet[2..]), new(Guid.NewGuid(), 191, state.Profile.CurrentHp, state.Profile.MaxHp, state.Profile.Level,
                    0, SceneKnownEnchantState.KnownEmpty, null, null));
        }
    }
    private static CharacterAssetMutationContext Context(CharacterAssetSnapshot state)
        => new(state, () => 1000, () => throw new InvalidOperationException(), _ => false, _ => false);
    private static ushort Id(byte[] frame) => BinaryPrimitives.ReadUInt16LittleEndian(frame);
    private static bool Reset(byte[] frame, uint mission) => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 0
        && BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(3)) == mission
        && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(11)) == 0;
    private static void ExpectFailure(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Protected task accepted abandonment."); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
