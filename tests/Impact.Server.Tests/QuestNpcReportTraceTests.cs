using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestNpcReportTraceTests
{
    internal static Task Run()
    {
        const string absent = "work/tmp/quest-npc-trace-20261016/absent.db";
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(absent, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var business = new GameQuestBusiness(new(catalog, store, _ => store), new(resources), inventory);
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var profile = new CharacterExperienceStore(new(resources), equipment)
            .PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 6).Durable;
        var character = new Character(191, 161, 0, "回报追踪复现", 4, new byte[32]);
        var initial = new CharacterAssetSnapshot(bag, profile, 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
            { [3240] = new(3240, QuestStatus.Completed, 5) } } };

        foreach (var mission in new uint[] { 3227, 3241 })
        {
            var definition = catalog.Get(mission)!;
            Require(store.Check(mission).Count == 0 && definition.FinishNpcId != 0, "Current report task fixture is unsupported.");
            var accepted = store.PlanOperationMemory(Context(initial), character.AccountId, character.Id, mission, QuestOperation.Accept);
            var slot = definition.Scripts[QuestPhase.Objective].Instructions.Single(instruction => instruction.Name == "NPCTalk").Slot;
            Require(accepted.Result.Commit.Planning.Success && accepted.Quests!.Progress[mission].Status == QuestStatus.Ready
                && accepted.Quests.Objectives[new(mission, slot)] == 1 && accepted.Result.CreditedExperience == 0,
                "Report-to task still waits for a conversation or rewarded on acceptance.");
            var state = Adopt(initial, accepted.Inventory, accepted.Profile, accepted.Quests!);
            Require(NativeQuestSessionTests.ReadSnapshot(GameQuestBusiness.PrepareInitialization(store, state)[0]).States[mission] == 4,
                "Native report-target visibility gate still receives state3 at entry.");
            var duplicate = store.PlanOperationMemory(Context(state), character.AccountId, character.Id, mission, QuestOperation.Accept);
            Require(!duplicate.Result.Commit.Planning.Success && !duplicate.Changed
                && state.Quests.Objectives[new(mission, slot)] == 1, "Duplicate acceptance reinitialized or rewarded a task.");
        }

        // Current screenshot: task3241 Active, no count, plus untouched completed/kill progress.
        var talk = catalog.Get(3241)!;
        var talkSlot = talk.Scripts[QuestPhase.Objective].Instructions.Single().Slot;
        var killSlot = catalog.Get(3242)!.Scripts[QuestPhase.Objective].Instructions.First().Slot;
        var old = initial with { Quests = initial.Quests with
        {
            Progress = new Dictionary<uint, QuestProgress>(initial.Quests.Progress)
            { [3241] = new(3241, QuestStatus.Active, 1), [3242] = new(3242, QuestStatus.Active, 4) },
            Objectives = new Dictionary<QuestObjectiveKey, long> { [new(3242, killSlot)] = 1 }
        } };
        Require(NativeQuestSessionTests.ReadSnapshot(GameQuestBusiness.PrepareInitialization(store, old)[0]).States[3241] == 3,
            "The old source no longer reproduces the native hidden report-target gate.");
        var refreshed = store.PlanRefreshMemory(Context(old), character.AccountId, character.Id);
        var repaired = Adopt(old, refreshed.Inventory, refreshed.Profile, refreshed.Quests!);
        Require(refreshed.Result.Changed.Single().MissionId == 3241 && repaired.Quests.Progress[3241] == new QuestProgress(3241, QuestStatus.Ready, 2)
            && repaired.Quests.Objectives[new(3241, talkSlot)] == 1 && repaired.Quests.Progress[3242] == old.Quests.Progress[3242]
            && repaired.Quests.Objectives[new(3242, killSlot)] == 1 && repaired.Quests.Progress[3240] == old.Quests.Progress[3240]
            && repaired.Inventory == old.Inventory && repaired.Profile == old.Profile && old.Quests.Progress[3241].Status == QuestStatus.Active,
            "Derived acceptance repair changed unrelated goals, rewards, source state or completed history.");
        Require(!store.PlanRefreshMemory(Context(repaired), character.AccountId, character.Id).Changed,
            "Unchanged report task repeatedly schedules saves/revisions.");
        var zero = old with { Quests = old.Quests with { Objectives = new Dictionary<QuestObjectiveKey, long>(old.Quests.Objectives)
            { [new(3241, talkSlot)] = 0 } } };
        Require(store.PlanRefreshMemory(Context(zero), character.AccountId, character.Id).Quests!.Objectives[new(3241, talkSlot)] == 1,
            "An explicit legacy zero blocked accepted report-target repair.");
        var live = GameQuestBusiness.PrepareRefresh(old, refreshed.Result.Snapshot);
        Require(live.Any(frame => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 0 && U32(frame, 3) == 3241 && U16(frame, 11) == 4)
            && live.All(frame => Id(frame) != QuestPackets.SnapshotMessage), "Live repair did not enable native report target or replaced tracking slots.");
        var transported = ArchiveDomainJson.Decode<CharacterQuestAssetState>(ArchiveDomainJson.Encode(repaired.Quests));
        var ready = LocalServer.CompleteMapReadyFrames([], store, repaired with { Quests = transported }, items.GetItem, 1);
        var snapshot = ready.Single(frame => Id(frame) == QuestPackets.SnapshotMessage);
        Require(NativeQuestSessionTests.ReadSnapshot(snapshot).States[3241] == 4
            && transported.Objectives[new(3241, talkSlot)] == 1, "Archive transport/reentry lost initialized report progress.");

        // Ready enables navigation; it never permits remote or wrong-NPC rewards.
        var remoteWindow = new GameQuestBusinessSession(new(3241, 2, 0, 0));
        var facts = Facts(10221);
        Expect<InvalidDataException>(() => Operation(repaired, remoteWindow, facts, 2, 3241));
        var wrong = Interact(repaired, Facts(10209));
        Require(wrong.Result.NextSession.Window?.MissionId != 3241 && wrong.Quests!.Progress[3241].Status == QuestStatus.Ready,
            "A different NPC offered the report reward.");
        var opened = Interact(repaired, facts);
        Require(opened.Result.NextSession.Window is { MissionId: 3241, State: 2, BiologyId: 10221 },
            "The actual report NPC did not open the reward window.");
        var delivered = Operation(Adopt(repaired, opened.Inventory, opened.Profile, opened.Quests!), opened.Result.NextSession, facts, 2, 3241);
        Require(delivered.Quests!.Progress[3241].Status == QuestStatus.Completed && delivered.Result.NextSession.Window?.MissionId == 3242,
            "Report completion lost its public reward/successor chain.");
        var completed = Adopt(repaired, delivered.Inventory, delivered.Profile, delivered.Quests!);
        // This fixture already has3242 active, so completion may offer its ongoing window.
        Require(delivered.Result.NextSession.Window?.State == 3 && !completed.Quests.Objectives.ContainsKey(new(3241, talkSlot)),
            "Completed report count was retained or another active task was reaccepted.");
        Expect<InvalidDataException>(() => Operation(completed, opened.Result.NextSession, facts, 2, 3241));
        Require(!store.PlanRefreshMemory(Context(completed), character.AccountId, character.Id).Changed
            && !completed.Quests.Objectives.ContainsKey(new(3241, talkSlot)), "A completed report task was initialized again.");
        MixedGoals();
        Require(!File.Exists(absent), "Report task planning opened business storage.");
        Console.WriteLine("VERIFIED current3227/3241 acceptance initializes report target; legacy missing/zero repair and idempotence; state4 live/reentry native visibility contract; unrelated goals/rewards preserved; exact NPC reward, replay and successor guards; mixed kill+talk still requires kill. No live services or PG modified.");
        return Task.CompletedTask;

        void MixedGoals()
        {
            var scripts = talk.Scripts.ToDictionary();
            scripts[QuestPhase.AcceptCondition] = QuestDefinition.ParseScript("#:", QuestPhase.AcceptCondition);
            scripts[QuestPhase.RewardAction] = QuestDefinition.ParseScript("#:", QuestPhase.RewardAction);
            scripts[QuestPhase.Objective] = QuestDefinition.ParseScript("#:NPCTalk:MonsterKilled 40323 1 0", QuestPhase.Objective);
            var mixed = talk with { Id = 49950, Scripts = scripts };
            var effects = QuestTransactionalEffects.ForInventoryRewards(inventory);
            var mixedStore = new NativeQuestStore(absent, id => id == mixed.Id ? mixed : null, effects);
            var source = initial with { Quests = CharacterQuestAssetState.Empty };
            var accepted = mixedStore.PlanOperationMemory(Context(source), character.AccountId, character.Id, mixed.Id, QuestOperation.Accept);
            Require(accepted.Result.Commit.Planning.Success && accepted.Quests!.Progress[mixed.Id].Status == QuestStatus.Active,
                "A report target bypassed another objective.");
            var state = Adopt(source, accepted.Inventory, accepted.Profile, accepted.Quests!);
            var credit = mixedStore.PlanEventMemory(Context(state), character.AccountId, character.Id,
                new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40323));
            Require(credit.Quests!.Progress[mixed.Id].Status == QuestStatus.Ready, "The remaining mixed objective cannot complete.");
        }
        GameQuestSceneFacts Facts(uint npc)
        {
            var actor = new SharedSceneActor(npc + 100000, SceneActorKind.Biology, 1, npc, new(1, 1), 1, 10, 10, false);
            return new(Guid.NewGuid(), 191, profile.CurrentHp, profile.MaxHp, profile.Level, 0, SceneKnownEnchantState.KnownEmpty,
                actor, new(new(191, Guid.NewGuid()), new("2"), actor.ActorId, npc, Guid.NewGuid()));
        }
        CharacterAssetMutation<GameQuestBusinessResult> Interact(CharacterAssetSnapshot state, GameQuestSceneFacts facts)
            => business.Plan(Context(state), character, new(), 27827,
                new(new PacketWriter(27827).U32(facts.TalkingTarget!.ActorId).Build()[2..]), facts);
        CharacterAssetMutation<GameQuestBusinessResult> Operation(CharacterAssetSnapshot state, GameQuestBusinessSession session,
            GameQuestSceneFacts facts, ushort operation, uint mission)
            => business.Plan(Context(state), character, session, QuestPackets.OperationMessage,
                new(new PacketWriter(59378).U16(operation).U32(mission).U32(uint.MaxValue).Build()[2..]), facts);
    }
    private static CharacterAssetSnapshot Adopt(CharacterAssetSnapshot before, InventorySnapshot inventory, CharacterInitialProfile profile, CharacterQuestAssetState quests)
        => before with { Inventory = inventory, Profile = profile, Quests = quests };
    private static CharacterAssetMutationContext Context(CharacterAssetSnapshot state)
        => new(state, () => 100, () => throw new InvalidOperationException("Unexpected cold storage."), _ => false, _ => false);
    private static ushort Id(byte[] frame) => U16(frame, 0);
    private static ushort U16(byte[] frame, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(offset));
    private static uint U32(byte[] frame, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(offset));
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }
}
