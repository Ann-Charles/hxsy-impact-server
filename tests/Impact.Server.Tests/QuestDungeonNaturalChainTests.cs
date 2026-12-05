using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class QuestDungeonNaturalChainTests
{
    internal static void Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        const string absent = "work/tmp/quest-dungeon-chain-20261017/absent.db";
        var inventory = new InventoryStore(absent, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var catalog = new ClientQuestCatalog(resources);
        var events = new ClientQuestSceneEventCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var profile = new CharacterExperienceStore(new(resources), equipment).PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 6).Durable;
        var character = new Character(191, 161, 0, "副本正常链复现", 4, new byte[32]);
        var state = new CharacterAssetSnapshot(bag, profile, 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
            { [3242] = new(3242, QuestStatus.Completed, 1), [3243] = new(3243, QuestStatus.Active, 1) } } };
        Require(store.Check(3243).Count == 0 && store.Check(3244).Count == 0,
            "Canonical task chain still has a public capability gap: " + string.Join(';', store.Check(3243).Concat(store.Check(3244))));
        var clock = new Clock();
        var skills = new ClientMonsterSkillCatalog(resources);
        var definition = SceneDefinitionFactory.CreateSharedScene(scenes.GetMap(622), clock, monsterSkills: skills.GetSceneProfile);
        var world = definition.World;
        Require(world.TryResumeGenerator(1), "Canonical boss birth failed.");
        var boss = world.Snapshot().Actors.Single(a => a.PlacementId == 1);
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense), "Canonical player offensive baseline failed.");
        var player = world.RegisterPlayer(191, 191, boss.Position, profile.CurrentHp, profile.MaxHp, profile.Level,
            offensiveCache: offense, attributeProfile: profile);
        world.EnableMapSceneEventProduction(); world.SetMapSceneEventProductionAllowance(player, 128);
        var melee = new ClientPlayerOrdinaryCombatCatalog(resources);
        Require(melee.TryCreate(profile, new byte[32], bag, .5f, definition.CombatProfiles[boss.BiologyId].BodyRadius!.Value,
            out var attack, out var reason), "Canonical player action failed: " + reason);
        var attacks = 0;
        var sawGuard = false;
        for (var attempt = 0; attempt < 3000 && world.ReadBiologyDeaths().Count == 0; attempt++)
        {
            var live = world.Snapshot().Actors.Single(a => a.ActorId == boss.ActorId);
            world.MovePlayer(player, live.Position);
            Require(world.TryGetBiologyCombatTarget(player, boss.ActorId, out var target), "Live exact boss target disappeared.");
            var error = world.TryBeginPlayerOrdinaryAttack(player, target!, definition.CombatProfiles[boss.BiologyId].Attributes,
                attack!, () => new(true), out var plan);
            Require(error is null or ScenePlayerOrdinaryAttackError.Cooldown or ScenePlayerOrdinaryAttackError.SourceControlled,
                "Normal attack refused: " + error);
            if (plan is not null) attacks++;
            clock.Advance(TimeSpan.FromSeconds(3));
            for (var cut = 0; cut < attack!.Action.Slices.Count; cut++) world.DispatchPlayerOrdinaryCombat();
            sawGuard |= world.Snapshot().CombatBuffs?.Active.Any(b => b.Owner.ActorId == boss.ActorId && b.Instance.Definition.EffectId == 113267) == true;
        }
        var death = world.ReadBiologyDeaths().Single(d => d.FinalActor.ActorId == boss.ActorId);
        Require(attacks > 1 && sawGuard && death.KillerLease == player && death.RewardOwnerCharacterId == character.Id,
            "Normal combat did not cross its sourced guard and preserve the real reward owner.");
        Require(world.Snapshot().PlayerOrdinaryEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted
            && e.HealthChange?.AfterHp == 0 && e.HealthChange.Death is not null), "No player ordinary hit actually killed the boss.");
        Require(world.PeekMapProducedSceneEvents(player).Count(e => e.EventId == 201) == 1,
            "Natural terminal hit lost/duplicated its source201.");
        var earned = store.PlanOwnedDeathsMemory(Context(state), character.AccountId, character.Id, player.ActorId,
            [death], world.Key, 10000, _ => () => 0);
        state = state with { Inventory = earned.Inventory, Profile = earned.Profile, Quests = earned.Quests! };
        Require(state.Quests.Progress[3243].Status == QuestStatus.Ready, "Real death did not make the actual quest Ready.");
        var repeated = store.PlanOwnedDeathsMemory(Context(state), character.AccountId, character.Id, player.ActorId,
            [death], world.Key, 10000, _ => () => 0);
        Require(!repeated.Changed, "Repeated natural death recredited quest progress/rewards.");
        var exit = RunDeathStory(world, player, clock, events);
        var transferContext = new QuestMemoryEffectsContext(character.Id, Context(state))
            { Quests = state.Quests, Inventory = state.Inventory, Profile = state.Profile };
        SceneTransferStore.PlanMemory(transferContext, events, exit.MapId, exit.AreaId, capturedUtcMs: 10000, sourceIdentity: Guid.NewGuid());
        Require(transferContext.Quests.SceneTransfers.Last().MapId == 2, "Actual exit transport did not produce a role transfer.");
        var home = scenes.GetMap(exit.MapId)!;
        var npcSource = home.Biology.Single(a => a.BiologyClientId == catalog.Get(3243)!.FinishNpcId);
        var homeWorld = SceneDefinitionFactory.CreateSharedScene(home with { Biology = [npcSource] }, clock).World;
        var npc = homeWorld.Snapshot().Actors.Single(a => a.BiologyId == npcSource.BiologyClientId);
        var homePlayer = homeWorld.RegisterPlayer(191, 191, npc.Position, state.Profile.CurrentHp, state.Profile.MaxHp, state.Profile.Level);
        var authority = homeWorld.CaptureNpcInteraction(homePlayer, npc.ActorId, npc.BiologyId, true)!;
        Require(authority is not null, "Actual return NPC incarnation/range failed.");
        var business = new GameQuestBusiness(new(catalog, store, _ => store), new(resources), inventory);
        GameQuestSceneFacts Facts() => new(Guid.NewGuid(), 191, state.Profile.CurrentHp, state.Profile.MaxHp, state.Profile.Level,
            0, SceneKnownEnchantState.KnownEmpty, npc, authority);
        var opened = business.Plan(Context(state), character, new(), NpcInteractionPackets.InteractMessage,
            new(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(npc.ActorId).Build()[2..]), Facts());
        Require(opened.Result.NextSession.Window is { MissionId: 3243, State: 2 }, "Return NPC did not offer actual earned reward.");
        var delivered = business.Plan(Context(state), character, opened.Result.NextSession, QuestPackets.OperationMessage,
            new(new PacketWriter(QuestPackets.OperationMessage).U16(2).U32(3243).U32(uint.MaxValue).Build()[2..]), Facts());
        Require(delivered.Quests!.Progress[3243].Status == QuestStatus.Completed
            && delivered.Result.NextSession.Window is { MissionId: 3244, State: 1 }, "Reward did not open canonical next task.");
        Require(delivered.Result.SceneEvents.Count > 0 && delivered.Profile != state.Profile,
            "Actual reward lost its progression or authored event outbox.");
        state = state with { Inventory = delivered.Inventory, Profile = delivered.Profile, Quests = delivered.Quests };
        var duplicateRejected = false;
        try
        {
            business.Plan(Context(state), character, opened.Result.NextSession, QuestPackets.OperationMessage,
                new(new PacketWriter(QuestPackets.OperationMessage).U16(2).U32(3243).U32(uint.MaxValue).Build()[2..]), Facts());
        }
        catch (InvalidDataException) { duplicateRejected = true; }
        Require(duplicateRejected, "Replayed completed task was allowed to reward again.");
        var next = business.Plan(Context(state), character, delivered.Result.NextSession, QuestPackets.OperationMessage,
            new(new PacketWriter(QuestPackets.OperationMessage).U16(1).U32(3244).U32(uint.MaxValue).Build()[2..]), Facts());
        Require(next.Quests!.Progress[3244].Status == QuestStatus.Ready && next.Result.SceneEvents.Count > 0,
            "Next report task acceptance lost its objective or authored follow-up event.");
        Require(!File.Exists(absent), "Pure component reproduction opened business storage.");
        Console.WriteLine($"NORMAL CHAIN PASS: {attacks} canonical player attacks; sourced guard -> actual terminal hit -> original death201/descendants/256 -> quest Ready -> actual gateway exit -> NPC reward -> next task3244/event outbox. No script kill, GM HP change, live service or PG write.");
    }
    private static CharacterAssetMutationContext Context(CharacterAssetSnapshot state)
        => new(state, () => 100, () => throw new InvalidOperationException("Unexpected cold storage."), _ => false, _ => false);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan by) => ticks += by.Ticks;
    }
}
