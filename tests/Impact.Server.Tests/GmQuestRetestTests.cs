using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class GmQuestRetestTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var descendants = GmQuestRetestStore.Descendants(catalog.GetAll(), 3235);
        Require(descendants.Contains(3236) && descendants.Contains(3237) && descendants.Contains(3238) && !descendants.Contains(3234),
            "Canonical dependency closure lost successors or selected its preserved prerequisite.");
        var other = GmQuestRetestStore.Descendants([Definition(49950, "#:If_FMS 49949 done"),
            Definition(49951, "#:If_FMS 49950;49948 done"), Definition(49952, "#:If_FMS 49951 open"),
            Definition(49953, "#:If_FMS 49947 done")], 49950);
        Require(other.SetEquals(new uint[] { 49950, 49951, 49952 }), "Retest only recognized the hammer chain or ignored OR/open prerequisites.");
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("gm-quest-retest");
        using var scope = fixture.Enter();
        GmQuestRetestStore.Install(fixture.Target);
        var account = fixture.CreateAccount("retest"); var character = fixture.CreateCharacter(account, 0, "任务重测");
        new CharacterProgressStore(fixture.Target).GetOrCreate(character);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(fixture.Target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "retest-source", [new(0, 12)],
            [new(0, 0, 30297, 1), new(0, 1, 30298, 1), new(0, 2, 10003, 1)]);
        var assets = fixture.Target.EnableAssets(); var session = Guid.NewGuid();
        await assets.AttachAsync(account, character.Id, session);
        var removedSource = Guid.NewGuid(); var keptSource = Guid.NewGuid();
        assets.Mutate(account, character.Id, context => new CharacterAssetMutation<bool>(context.State.Inventory,
            context.State.Profile with { Experience = 17, QuestTrackingSlots = [new(3238, 1), new(49949, 2)] }, true)
        { Quests = context.State.Quests with
            {
                Progress = new Dictionary<uint, QuestProgress> { [3234] = new(3234, QuestStatus.Completed, 3),
                    [3235] = new(3235, QuestStatus.Completed, 3), [3236] = new(3236, QuestStatus.Completed, 2),
                    [3237] = new(3237, QuestStatus.Completed, 3), [3238] = new(3238, QuestStatus.Active, 1) },
                Objectives = new Dictionary<QuestObjectiveKey, long> { [new(3238, 1)] = 1 },
                EventReceipts = new Dictionary<QuestEventReceiptKey, uint> { [new(QuestObjectiveEventKind.MonsterKilled, removedSource)] = 40338,
                    [new(QuestObjectiveEventKind.MonsterKilled, keptSource)] = 40323 },
                ReceiptOrder = [new(QuestObjectiveEventKind.MonsterKilled, removedSource), new(QuestObjectiveEventKind.MonsterKilled, keptSource)],
                SceneBuffs = new Dictionary<uint, QuestPersistentSceneBuff> { [45134] = new(1, 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600000, true) }
            } });
        await assets.FlushAsync(character.Id);
        var store = new GmQuestRetestStore(fixture.Target, resources);
        var selection = new GmQuestRetestSelection(account, character.Id, 3235, 3234);
        var online = store.Preview(selection);
        Require(online.Blockers.Length != 0, "An active Game owner was admitted for offline retesting.");
        await assets.DetachAsync(character.Id, session);
        var preview = store.Preview(selection);
        Require(preview.Blockers.Length == 0 && preview.ResetMissions.SequenceEqual(new uint[] { 3235, 3236, 3237, 3238 })
            && preview.RemoveItems.Select(item => item.ItemId).ToHashSet().SetEquals(new uint[] { 30297, 30298 }),
            "Preview did not report actual successor states and retained rewards separately.");
        var request = new GmQuestRetestApply(Guid.NewGuid(), selection, preview.PlanHash, "最小重测验证");
        var committed = store.Apply(request);
        var replay = store.Apply(request);
        Require(replay.Replayed && replay.AssetVersion == committed.AssetVersion, "Same request did not resolve its original durable receipt.");
        Reject(() => store.Apply(request with { Reason = "changed" }));
        Reject(() => store.Apply(request with { RequestId = Guid.NewGuid() }));
        session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        var restored = await assets.ReadAsync(account, character.Id);
        Require(restored.Quests.Progress.Count == 1 && restored.Quests.Progress[3234] is { Status: QuestStatus.Completed, Revision: 3 }
            && restored.Quests.Objectives.Count == 0 && restored.Inventory.Items.Single().TemplateId == 10003
            && restored.Profile.Experience == 17 && restored.Profile.QuestTrackingSlots!.SequenceEqual(new[] { new QuestTrackingSlot(49949, 2) })
            && !restored.Quests.SceneBuffs.ContainsKey(45134)
            && !restored.Quests.EventReceipts.ContainsKey(new(QuestObjectiveEventKind.MonsterKilled, removedSource))
            && restored.Quests.EventReceipts.ContainsKey(new(QuestObjectiveEventKind.MonsterKilled, keptSource)),
            $"Real PG reload differs: progress={string.Join(',', restored.Quests.Progress.Keys)}, objectives={restored.Quests.Objectives.Count}, items={string.Join(',', restored.Inventory.Items.Select(item => item.TemplateId))}, xp={restored.Profile.Experience}, tracking={string.Join(',', restored.Profile.QuestTrackingSlots ?? [])}, buff={restored.Quests.SceneBuffs.ContainsKey(45134)}, removedReceipt={restored.Quests.EventReceipts.ContainsKey(new(QuestObjectiveEventKind.MonsterKilled, removedSource))}, keptReceipt={restored.Quests.EventReceipts.ContainsKey(new(QuestObjectiveEventKind.MonsterKilled, keptSource))}.");
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var native = NativeQuestStore.CreateCurrent(fixture.Target, resources, inventory, equipment);
        Require(native.PreviewAcceptanceMemory(restored, account, character.Id, 3235).Success,
            "The reset role could not accept its actual root quest again.");
        await assets.DetachAsync(character.Id, session);
        var missingAnchor = store.Preview(selection with { PreserveCompletedMissionId = 3237 });
        Require(missingAnchor.Blockers.Length != 0, "Retest fabricated a completed prerequisite.");
    }
    private static QuestDefinition Definition(uint id, string condition)
    { var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = id.ToString(); fields[11] = condition;
      fields[14] = "#:"; fields[15] = "#:MonsterKilled 40338 1 0"; fields[19] = "#:"; return QuestDefinition.Parse(fields); }
    private static void Reject(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Stale or changed retest request was accepted."); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
