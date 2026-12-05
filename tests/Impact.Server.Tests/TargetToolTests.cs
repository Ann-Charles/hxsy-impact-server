using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class TargetToolTests
{
    internal static IReadOnlySet<uint> LinkedPlacements(SceneGeneratorLifecycle lifecycle)
    {
        var programs = lifecycle.Hooks.TryGetValue(10, out var graph) ? graph.Events.Values
            : lifecycle.DeathProgram is { } legacy ? new[] { legacy } : Enumerable.Empty<SceneEventProgram>();
        return programs.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<SceneGeneratorControl>()
            .Where(a => a.Resume).Select(a => a.PlacementId).ToHashSet();
    }
    internal static async Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) throw new InvalidOperationException("Current tool verification requires canonical resources.");
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, game, index);
        var use = new ClientItemUseCatalog(resources);
        var hammer = use.LookupTargetTool(30297);
        Require(hammer.Definition is { SkillId: 62068, Consumption: ItemUseConsumption.ReusableCandidate },
            "Current task hammer qualification failed: " + hammer.Diagnostic);
        var feather = use.LookupTargetTool(32692);
        Require(feather.Definition is { SkillId: 62053, Parameter2Raw: 47508 },
            "The second current record did not reuse tool capabilities: " + feather.Diagnostic);
        Require(!use.Plan(30297, ItemUseRequestKind.Batch).Supported, "A targeted tool entered quantity use.");
        var coverage = use.ReadUseInventory().Where(i => i.Effects.SelectMany(e => e.MacroKinds).Any(k => k == 6024)
            && i.Effects.SelectMany(e => e.MacroKinds).All(k => k is 6024 or 1076 or 1092))
            .Select(i => new { i.ItemId, Lookup = use.LookupTargetTool(i.ItemId) }).ToArray();
        Directory.CreateDirectory("work/logs/20261010/quest-tools");
        File.WriteAllText("work/logs/20261010/quest-tools/tool-capability-coverage.json",
            JsonSerializer.Serialize(coverage, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"COVERAGE core candidates={coverage.Length}, complete target-removal plans={coverage.Count(i => i.Lookup.Definition is not null)}; world lifecycle qualification is checked separately.");
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, game, index), resources);
        var map = new ClientSceneCatalog(reference, game, index).GetMap(2)!;
        var workerSources = map.Biology.Where(b => b.BiologyClientId == hammer.Definition!.Checks.Single().Minimum).ToArray();
        var qualifiedLifecycles = CandidateSceneGeneratorLifecycle.Qualify(map);
        Require(workerSources.Length == 8 && workerSources.All(b => qualifiedLifecycles.ContainsKey(b.ClientId!.Value)),
            "A current task worker is still blocked by a different linked patrol definition: "
            + string.Join(',', workerSources.Where(b => !qualifiedLifecycles.ContainsKey(b.ClientId!.Value)).Select(b => b.ClientId)));
        var source = map.Biology.First(b => b.BiologyClientId == 40338);
        var clock = new Clock();
        var world = ZoneSceneRuntime.CreateSharedScene(map, clock).World;
        var target = world.Snapshot().Actors.Single(a => a.PlacementId == source.ClientId);
        Require(!target.IsOffensiveTarget && world.ReadGeneratorStates().ContainsKey(target.PlacementId),
            "Current sleeping worker lost NPC attack isolation or its refresh consumer.");
        using var directory = new SqliteTestDirectory("target-tool-tests");
        var path = Path.Combine(directory.Path, "business.db");
        var chars = new CharacterStore(path); chars.Initialize();
        var account = chars.GetOrCreateLocalAccount("tool-owner");
        var other = chars.GetOrCreateLocalAccount("tool-foreign");
        var character = chars.Create(account, 0, "任务工具测试", 4, new byte[32]);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "tool", [new(0, 10), new(1, 28, InventoryContainerKind.Equipment)], []);
        var progress = new CharacterProgressStore(path); var profile = progress.GetOrCreate(character);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var quests = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        Require(quests.Check(3235).Count == 0, "Task hammer grant still misclassified as equipment or unsupported tool.");
        using (var db = BusinessDatabase.Open(path))
        using (var sql = db.CreateCommand())
        {
            sql.CommandText = "INSERT INTO character_quests VALUES($character,3234,1,3);";
            sql.Parameters.AddWithValue("$character", character.Id); sql.ExecuteNonQuery();
        }
        Require(quests.Execute(account, character.Id, 3235, QuestOperation.Accept).Planning.Success, "Current hammer acceptance failed.");
        var granted = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 30297);
        Require(granted.Quantity == 1 && granted.AttributeQuality is null && granted.Durability == 0,
            "Single non-equipment tool received equipment quality or durability.");
        var store = new ItemUseStore(path, inventory, use.GetByClientId, use.GetBatchByClientId, use.Plan);
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, target.Position, profile.CurrentHp, profile.MaxHp);
        Require(world.TryDamage(lease, target.ActorId, 100, 3).Error == SceneDamageError.TargetNotOffensive,
            "Tool support enabled ordinary damage to NPCs.");
        ItemUseExecutionResult Persist(ToolTargetAuthority authority, long owner = 0) => store.Execute(owner == 0 ? account : owner,
            character.Id, new(granted.ContainerId, granted.Slot), 30297, 1, 1000, ItemUseRequestKind.Normal, authority, quests);
        Expect<InvalidDataException>(() => world.TryCommitTargetTool(lease, target.ActorId, hammer.Definition!,
            authority => Persist(authority, other), out _, out _));
        Require(world.Snapshot().Actors.Single(a => a.ActorId == target.ActorId).IsAlive
            && quests.ReadObjectives(account, character.Id, 3235).Count == 0, "Owner failure mutated target/quest.");
        world.MovePlayer(lease, new(target.Position.X + 10, target.Position.Y));
        Require(!world.TryCommitTargetTool(lease, target.ActorId, hammer.Definition!, authority => Persist(authority), out _, out _),
            "Out-of-range tool executed.");
        world.MovePlayer(lease, target.Position);
        // Caller-owned event receipt must roll back rather than leak into a later tool use.
        using (var db = BusinessDatabase.Open(path))
        using (var tx = db.BeginTransaction())
        {
            quests.RecordEvent(db, tx, account, character.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40338));
            tx.Rollback();
        }
        Require(quests.ReadObjectives(account, character.Id, 3235).Count == 0, "Caller rollback leaked credit.");
        ToolTargetAuthority? captured = null;
        Require(world.TryCommitTargetTool(lease, target.ActorId, hammer.Definition!, authority =>
        { captured = authority; return Persist(authority); }, out var used, out _), "Qualified hammer did not commit.");
        Require(used!.TargetTool!.QuestCredit.Progress.Single().Status == QuestStatus.Ready
            && quests.Get(account, character.Id, 3235)?.Status == QuestStatus.Ready
            && used.TargetTool.Messages.Count == 0 && inventory.Get(account, character.Id).Items.Single().InstanceId == granted.InstanceId,
            "Tool lost Ready/reuse semantics or remapped the old event mission1010 to3235.");
        Expect<ItemUseOperationException>(() => Persist(captured!));
        Require(!world.TryCommitTargetTool(lease, target.ActorId, hammer.Definition!, authority => Persist(authority), out _, out _),
            "Dead incarnation accepted another tool use.");
        var death = world.ReadBiologyDeaths().Single();
        Require(death.IsToolRemoval && death.RewardOwnerCharacterId is null && death.Death.KillerActorId is null,
            "Tool removal entered ordinary rewards or duplicate death credit.");
        clock.Seconds = .5; Require(world.Snapshot().Actors.All(a => a.ActorId != target.ActorId), "Tool target was not removed.");
        Require(world.Snapshot().GeneratorActions.Any(a => a.ActionId == 828 && a.Dialogue == "好痛，我现在去工作就是了！"),
            "Current wake-up patrol omitted its animation/dialogue event.");
        clock.Seconds = 5.5;
        var replacement = world.Snapshot().Actors.Single(a => a.PlacementId == target.PlacementId);
        Require(replacement.IsAlive && replacement.ActorId != target.ActorId && !replacement.IsOffensiveTarget,
            "Tool target did not refresh with a fresh NPC identity.");
        var lifecycle = CandidateSceneGeneratorLifecycle.Qualify(map)[target.PlacementId];
        var awakenedPlacement = LinkedPlacements(lifecycle).Single();
        clock.Seconds = 6;
        Require(!world.ReadGeneratorStates()[awakenedPlacement].Enabled
            && world.Snapshot().Actors.All(a => a.PlacementId != awakenedPlacement),
            "Awakened NPC expiry did not consume its death hook and suspend/clear the generator.");
        VerifyConsumableRollback(directory.Path, items, use, feather.Definition!);
        VerifyAllWorkerPlacements(directory.Path, items, resources, equipment, map, use, hammer.Definition!);
        await NativeQuestSessionTests.VerifyTargetTool(resources, items, equipment, map, use);
        await NativeQuestSessionTests.VerifyTargetTool(resources, items, equipment, map, use, 49);
        directory.Complete();
    }

    private static void VerifyAllWorkerPlacements(string directory, ClientItemCatalog items, ClientResourceCatalog resources,
        ClientStrengtheningAttributeCatalog equipment, SceneMapData map, ClientItemUseCatalog use, TargetToolDefinition tool)
    {
        var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map, clock).World;
        var targets = world.Snapshot().Actors.Where(a => a.BiologyId == tool.Checks.Single().Minimum).ToArray();
        var path = Path.Combine(directory, "all-worker-placements.db");
        var chars = new CharacterStore(path); chars.Initialize();
        var inventory = new InventoryStore(path, items.GetItem);
        var quests = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        var store = new ItemUseStore(path, inventory, use.GetByClientId, use.GetBatchByClientId, use.Plan);
        var progress = new CharacterProgressStore(path);
        var identities = new List<(uint Placement, uint Actor, uint Awake)>();
        var plans = CandidateSceneGeneratorLifecycle.Qualify(map);
        foreach (var target in targets)
        {
            var account = chars.GetOrCreateLocalAccount("worker-placement-" + target.PlacementId);
            var character = chars.Create(account, 0, "工人测试" + target.PlacementId, 4, new byte[32]);
            inventory.EnsureInitial(account, character.Id, "worker", [new(0, 10), new(1, 28, InventoryContainerKind.Equipment)], []);
            var profile = progress.GetOrCreate(character);
            using (var db = BusinessDatabase.Open(path))
            using (var sql = db.CreateCommand())
            {
                sql.CommandText = "INSERT INTO character_quests VALUES($character,3234,1,3);";
                sql.Parameters.AddWithValue("$character", character.Id); sql.ExecuteNonQuery();
            }
            Require(quests.Execute(account, character.Id, 3235, QuestOperation.Accept).Planning.Success,
                "Cannot accept current tool task for placement " + target.PlacementId);
            var item = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == tool.ItemId);
            var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, target.Position, profile.CurrentHp, profile.MaxHp);
            Require(world.TryCommitTargetTool(lease, target.ActorId, tool, authority => store.Execute(account, character.Id,
                new(item.ContainerId, item.Slot), item.TemplateId, 1, 1000, ItemUseRequestKind.Normal, authority, quests),
                out var result, out var diagnostic), $"Current worker {target.PlacementId} rejected: {diagnostic}");
            Require(result!.TargetTool!.QuestCredit.Progress.Single().Status == QuestStatus.Ready
                && quests.ReadObjectives(account, character.Id, 3235).Values.Single() == 1,
                "Current worker lost immediate goal/Ready: " + target.PlacementId);
            var identity = (Placement: target.PlacementId, Actor: target.ActorId, Awake: LinkedPlacements(plans[target.PlacementId]).Single());
            identities.Add(identity);
        }
        clock.Seconds = .5; var awakeSnapshot = world.Snapshot();
        foreach (var identity in identities)
        {
            var awake = awakeSnapshot.Actors.SingleOrDefault(a => a.PlacementId == identity.Awake);
            Require(awake is not null, $"Worker {identity.Placement} did not resume linked placement {identity.Awake}.");
            var action = plans[identity.Awake].PatrolEvents.Values.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<SceneGeneratorAction>().Single();
            Require(awakeSnapshot.Actors.All(a => a.ActorId != identity.Actor)
                && awakeSnapshot.GeneratorActions.Any(e => e.ActorId == awake!.ActorId && e.ActionId == action.ActionId && e.Dialogue == action.Dialogue),
                "Current worker failed removal/wake/action: " + identity.Placement);
        }
        clock.Seconds = 5.5; var refresh = world.Snapshot();
        Require(identities.All(i => refresh.Actors.Any(a => a.PlacementId == i.Placement && a.ActorId != i.Actor && a.IsAlive)),
            "Some current task workers did not respawn with a fresh identity.");
        clock.Seconds = 6; var expired = world.Snapshot(); var generators = world.ReadGeneratorStates();
        Require(identities.All(i => expired.Actors.All(a => a.PlacementId != i.Awake) && !generators[i.Awake].Enabled),
            "Some current awakened workers did not expire and suspend their generators.");
        Console.WriteLine("VERIFIED all current task-worker placements: " + string.Join(',', identities.Select(i => i.Placement))
            + "; use/goal/Ready, wake/action/say, lifespan, refresh; NPC ordinary attack isolation retained.");
    }

    private static void VerifyConsumableRollback(string directory, ClientItemCatalog items,
        ClientItemUseCatalog catalog, TargetToolDefinition definition)
    {
        // Exercise the SAME capability with its current record, changing only the
        // fixture consumption candidate so rollback is covered independently of reusable flags.
        var consume = definition with { Consumption = ItemUseConsumption.ConsumeOne };
        var path = Path.Combine(directory, "consume.db"); var chars = new CharacterStore(path); chars.Initialize();
        var account = chars.GetOrCreateLocalAccount("tool-consume"); var ch = chars.Create(account, 0, "工具回滚", 4, new byte[32]);
        var profile = new CharacterProgressStore(path).GetOrCreate(ch);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, ch.Id, "consume", [new(0, 2)], [new(0, 0, definition.ItemId, 1)]);
        var quests = new NativeQuestStore(path, _ => throw new InvalidDataException("fixture quest consumer failed"), new());
        using (var db = BusinessDatabase.Open(path))
        using (var sql = db.CreateCommand())
        { sql.CommandText = "INSERT INTO character_quests VALUES($character,1,3,1);"; sql.Parameters.AddWithValue("$character", ch.Id); sql.ExecuteNonQuery(); }
        var store = new ItemUseStore(path, inventory, catalog.GetByClientId, catalog.GetBatchByClientId,
            (id, request) => new(ItemUseRoute.TargetTool, null, null, null) { TargetTool = consume });
        var target = new SharedSceneActor(0xC0000000, SceneActorKind.Biology, 1, consume.Checks[0].Minimum, new(10, 10), 1, 1, 1, false);
        var authority = new ToolTargetAuthority(new(checked((uint)ch.Id), SceneActorKind.Player, 0, 0, new(10, 10), 1, profile.CurrentHp, profile.MaxHp, false),
            target, Guid.NewGuid(), definition.Events[0].SceneKey);
        Expect<InvalidDataException>(() => store.Execute(account, ch.Id, new(0, 0), definition.ItemId, 1, 1000,
            ItemUseRequestKind.Normal, authority, quests));
        Require(inventory.Get(account, ch.Id).Items.Single().Quantity == 1, "Quest consumer failure did not roll back consumption.");
    }

    private sealed class Clock : TimeProvider
    {
        internal double Seconds { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => (long)(Seconds * TimeSpan.TicksPerSecond);
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + TimeSpan.FromSeconds(Seconds);
    }
    private static void Require(bool condition, string why) { if (!condition) throw new InvalidOperationException(why); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
}
