using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestCompletionItemCleanupTests
{
    internal static async Task Run()
    {
        const string absent = "work/tmp/quest-tool-reclaim-20261016/no-business.db";
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(absent, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(absent, resources, inventory, equipment);
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, new QuestStarterEffects(resources, inventory).ItemFactory);
        var rules = QuestNativeRules.Create(effects.Validate);
        var cleanupDefinitions = catalog.GetAll().Where(definition => definition.CompletionItemCleanup.Instructions.Count != 0).ToArray();
        var valid = 0;
        foreach (var definition in cleanupDefinitions)
        {
            var isolated = Fixture(definition.Id, definition.CompletionItemCleanup.Raw, "#:");
            var diagnostics = rules.Check(isolated);
            if (diagnostics.Count == 0) valid++;
            else Console.WriteLine($"Cleanup diagnostic mission={definition.Id}: {string.Join(';', diagnostics.Select(error => error.Reason))}");
        }
        Console.WriteLine($"Completion cleanup definitions={cleanupDefinitions.Length}; qualified pair/item lists={valid}; remaining diagnostics retained.");
        Require(catalog.Get(3235)!.CompletionItemCleanup.Instructions.Single().Arguments.SequenceEqual(new[] { "30297", "9999" }),
            "Canonical hammer cleanup list was discarded or converted to a required 9999-item objective.");
        foreach (var raw in new[] { "#:30297", "#:30297 0", "#:30297 -1", "#:30297 9999 extra", "invalid" })
            Require(rules.Check(Fixture(49950, raw, "#:")).Count != 0, "Malformed cleanup list was silently skipped.");

        var bag = new InventorySnapshot([new(0, 3), new(1, 32, InventoryContainerKind.Equipment), new(2, 4, InventoryContainerKind.Bag, 1)],
            [new(101, 1, 0, 0, 30297, 1), new(102, 1, 0, 1, 30297, 1), new(103, 1, 2, 0, 30297, 1)]);
        var profile = new CharacterExperienceStore(new(resources), equipment)
            .PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 2).Durable;
        var goal = catalog.Get(3235)!.Scripts[QuestPhase.Objective].Instructions.Single().Slot;
        var state = new CharacterAssetSnapshot(bag, profile, 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with
            { Progress = new Dictionary<uint, QuestProgress> { [3235] = new(3235, QuestStatus.Ready, 2) },
                Objectives = new Dictionary<QuestObjectiveKey, long> { [new(3235, goal)] = 1 } } };
        CharacterAssetMutationContext Context(CharacterAssetSnapshot current) => new(current, () => 900, () => 1, _ => false, _ => false);
        foreach (var before in new[] { state, state with { Inventory = bag with { Items = [] } } })
        {
            var turnIn = store.PlanOperationMemory(Context(before), 1, 1, 3235, QuestOperation.TurnIn);
            Require(turnIn.Result.Commit.Planning.Success && turnIn.Quests!.Progress[3235].Status == QuestStatus.Completed
                && turnIn.Inventory.Items.All(item => item.ContainerId != 0)
                && turnIn.Result.CreditedExperience == 302, "Actual hammer turn-in failed optional cleanup or its original reward.");
            if (before.Inventory.Items.Count != 0)
                Require(turnIn.Inventory.Items.Single().InstanceId == 103, "Cleanup escaped the current main-bag family.");
            var committed = before with { Inventory = turnIn.Inventory, Profile = turnIn.Profile, Quests = turnIn.Quests! };
            var duplicate = store.PlanOperationMemory(Context(committed), 1, 1, 3235, QuestOperation.TurnIn);
            Require(!duplicate.Changed && !duplicate.Result.Commit.Planning.Success
                && duplicate.Profile.Experience == committed.Profile.Experience, "Repeated delivery recycled or rewarded twice.");
        }
        Require(state.Inventory.Items.Count == 3 && state.Quests.Progress[3235].Status == QuestStatus.Ready,
            "An uncommitted cleanup proposal mutated its source.");

        // One occupied slot, same-template reward: clean old items before granting
        // so capacity preflight and cleanup cannot discard this new reward.
        var same = Fixture(49950, "#:30297 9999", "#:RewardItem 30297 1");
        var shared = new NativeQuestStore(absent, id => id == same.Id ? same : catalog.Get(id), effects);
        var full = state with { Inventory = new([new(0, 1)], [new(104, 1, 0, 0, 30297, 1)]),
            Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
                { [49950] = new(49950, QuestStatus.Ready, 2) }, Objectives = new Dictionary<QuestObjectiveKey, long> { [new(49950, 1)] = 1 } } };
        var replaced = shared.PlanOperationMemory(Context(full), 1, 1, 49950, QuestOperation.TurnIn);
        Require(replaced.Result.Commit.Planning.Success && replaced.Inventory.Items.Single() is { InstanceId: 900, TemplateId: 30297 },
            "Cleanup did not free capacity or removed the same-template newly granted reward.");
        var completed = state with { Quests = state.Quests with { Progress = new Dictionary<uint, QuestProgress>
            { [3235] = new(3235, QuestStatus.Completed, 3) } } };
        var repaired = store.PlanCompletedItemCleanupMemory(Context(completed), 1, 1, 3235);
        Require(repaired.Changed && repaired.Inventory.Items.Single().InstanceId == 103
            && repaired.Profile == completed.Profile && repaired.Quests is null,
            "Selected historical cleanup changed rewards/history or ignored bag scope.");
        var repeat = store.PlanCompletedItemCleanupMemory(Context(completed with { Inventory = repaired.Inventory }), 1, 1, 3235);
        Require(!repeat.Changed, "Historical cleanup was not an idempotent no-op after removal.");
        ExpectFailure(() => store.PlanCompletedItemCleanupMemory(Context(state), 1, 1, 3235));
        var protectedState = completed with { Quests = completed.Quests with { Progress = completed.Quests.Progress
            .Append(new KeyValuePair<uint, QuestProgress>(49950, new(49950, QuestStatus.Active, 1))).ToDictionary() } };
        var referencing = Fixture(49950, "#:", "#:") with { Scripts = Fixture(49950, "#:", "#:").Scripts.ToDictionary(pair => pair.Key,
            pair => pair.Key == QuestPhase.AcceptAction ? QuestDefinition.ParseScript("#:AcceptInventoryItem 30297 9 1", pair.Key) : pair.Value) };
        var protectedStore = new NativeQuestStore(absent, id => id == 49950 ? referencing : catalog.Get(id), effects);
        ExpectFailure(() => protectedStore.PlanCompletedItemCleanupMemory(Context(protectedState), 1, 1, 3235));
        Require(!File.Exists(absent), "Memory cleanup opened business storage.");

        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("quest-completion-item-cleanup");
        using var scope = fixture.Enter();
        var account = fixture.CreateAccount("cleanup"); var character = fixture.CreateCharacter(account, 0, "任务回收");
        new CharacterProgressStore(fixture.Target).GetOrCreate(character);
        var persistedInventory = new InventoryStore(fixture.Target, items.GetItem);
        persistedInventory.EnsureInitial(account, character.Id, "cleanup-repro", [new(0, 8)], [new(0, 0, 30297, 1), new(0, 1, 30298, 1)]);
        var persistedStore = NativeQuestStore.CreateCurrent(fixture.Target, resources, persistedInventory, equipment);
        var assets = fixture.Target.EnableAssets(); var session = Guid.NewGuid();
        await assets.AttachAsync(account, character.Id, session);
        assets.Mutate(account, character.Id, context => new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true)
        { Quests = context.State.Quests with { Progress = new Dictionary<uint, QuestProgress> { [3235] = new(3235, QuestStatus.Completed, 3) } } });
        assets.Mutate(account, character.Id, context => persistedStore.PlanCompletedItemCleanupMemory(context, account, character.Id, 3235));
        await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
        session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        var reloaded = await assets.ReadAsync(account, character.Id);
        Require(reloaded.Inventory.Items.Single().TemplateId == 30298 && reloaded.Quests.Progress[3235] is { Status: QuestStatus.Completed, Revision: 3 },
            "PG save/reload lost selected cleanup or rewrote completed progress.");
        await assets.DetachAsync(character.Id, session);
    }
    private static QuestDefinition Fixture(uint mission, string cleanup, string reward)
    {
        var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = mission.ToString(); fields[2] = "Cleanup fixture";
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:"; fields[15] = "#:MonsterKilled 40338 1 0";
        fields[19] = reward; fields[22] = cleanup; return QuestDefinition.Parse(fields);
    }
    private static void ExpectFailure(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Unsafe selected cleanup was accepted."); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
