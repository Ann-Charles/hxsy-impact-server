using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static async Task ExistingQuestPrefaceProposal(BusinessDatabaseTarget target, Character character)
    {
        CharacterInitialProfile profile; InventorySnapshot inventory; CharacterQuestAssetState quests;
        using (var db = BusinessDatabase.Open(target, readOnly: true))
        using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
        {
            var state = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id);
            profile = state.Profile; inventory = state.Inventory;
            quests = CharacterQuestAssetStore.Load(db, tx, character.AccountId, character.Id); tx.Commit();
        }
        var resources = Resources(); var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inv = new InventoryStore(target, items.GetItem);
        var starter = new QuestStarterEffects(resources, inv);
        var skillCatalog = new ClientSkillCatalog(resources);
        var effects = QuestTransactionalEffects.ForInventoryRewards(inv, starter.ItemFactory); starter.Register(effects);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(target, resources, inv, equipment, starterEffects: starter);
        var source = new CharacterAssetSnapshot(inventory, profile, 0, 0, 0) { Quests = quests };
        CharacterAssetMutationContext Context(CharacterAssetSnapshot image) => new(image,
            () => throw new InvalidDataException("This retained-role component replay cannot allocate items."),
            () => throw new InvalidDataException("This replay cannot allocate ground."), _ => false, _ => false);
        var families = new List<object>();
        foreach (var definition in catalog.GetAll().Where(d => d.Scripts.Values.SelectMany(s => s.Instructions).Any(i =>
            i.Name is "RewardEudemonLevel" or "RewardAddElf" or "TeachingComplete" || i.Name == "MC" && i.Arguments.FirstOrDefault() == "get_spell")))
        {
            var diagnostics = store.Check(definition.Id);
            var critical = diagnostics.Where(d => d.Name is "RewardEudemonLevel" or "RewardAddElf" or "TeachingComplete"
                || d.Name == "MC" && definition.Scripts[d.Phase].Instructions.Any(i => i.Slot == d.Slot && i.Arguments.FirstOrDefault() == "get_spell")).ToArray();
            Require(critical.All(d => d.Name == "TeachingComplete" && d.Reason == "Teaching action producer is not connected for this current teaching type."),
                $"Shared preface macro rejected mission={definition.Id}: {JsonSerializer.Serialize(critical)}");
            foreach (var instruction in definition.Scripts[QuestPhase.RewardAction].Instructions)
            {
                var kind = instruction.Name switch { "RewardEudemonLevel" => QuestNativeEffects.EudemonStage,
                    "RewardAddElf" => QuestNativeEffects.AddEidolon,
                    "MC" when instruction.Arguments.FirstOrDefault() == "get_spell" => QuestNativeEffects.LearnSkill, _ => null };
                if (kind is null) continue;
                var args = kind == QuestNativeEffects.LearnSkill ? instruction.Arguments.Skip(1).ToArray() : instruction.Arguments;
                var cut = new QuestMemoryEffectsContext(character.Id, Context(source));
                effects.ApplyMemory(cut, [new(kind, args)]);
                var first = JsonSerializer.Serialize(cut.Profile);
                effects.ApplyMemory(cut, [new(kind, args)]);
                Require(first == JsonSerializer.Serialize(cut.Profile), "Permanent reward replay duplicated its source.");
                _ = skillCatalog.GetInitialAbilities(cut.Profile);
                var roundtrip = JsonSerializer.Deserialize<CharacterInitialProfile>(JsonSerializer.Serialize(cut.Profile))!;
                Require(roundtrip.QuestEidolonRewards.SequenceEqual(cut.Profile.QuestEidolonRewards)
                    && roundtrip.UtilityAbilities.SequenceEqual(cut.Profile.UtilityAbilities), "Async profile lost a permanent reward source.");
            }
            families.Add(new { definition.Id, RemainingDiagnostics = diagnostics });
        }
        // Real retained role identity/resources; an isolated Map replay does not
        // take its online owner or write a fabricated role/quest to PostgreSQL.
        var follower = new ClientEidolonCatalog(resources).GetPrefaceFollower();
        var clock = new QuestPrefaceClock();
        var scene = SceneDefinitionFactory.CreateSharedScene(new ClientSceneCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!, clock);
        var world = scene.World;
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, new(557, 231), profile.CurrentHp,
            profile.MaxHp, profile.Level, initializingMapActor: true);
        world.SynchronizeProgressFollower(lease, true, follower);
        world.SynchronizeProgressFollower(lease, true, follower);
        world.MarkMapPlayerReady(lease);
        Require(world.Snapshot().Actors.Count(a => a.OwnerActorId == lease.ActorId && a.BiologyId == follower.Definition.ClientId) == 1,
            "Stage0 did not create exactly one sourced follower.");
        Require(world.MovePlayer(lease, new(560, 231)), "Retained-role motion sample was rejected.");
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(world.Snapshot().Actors.Single(a => a.OwnerActorId == lease.ActorId).Position.X > 557,
            "The progression follower did not actually follow the moving owner.");
        var reservation = world.TryReserveMapAction(Guid.NewGuid(), lease, [])!;
        reservation.Install(() => { world.SynchronizeProgressFollower(lease, false, null, reservation); return true; });
        reservation.ConfirmCompletion();
        Require(world.Snapshot().Actors.All(a => a.OwnerActorId != lease.ActorId), "Awakening left the preface follower behind.");
        world.UnregisterPlayer(lease);
        var wire = new PacketWriter(QuestTeachingPackets.CompleteRequest).U16(0).U16(6).Build();
        Require(MapGameBusinessMessages.Contains(wire) && QuestTeachingPackets.ReadCompletion(new(wire.AsSpan(2).ToArray())) == 6,
            "Native teaching completion is not routed/decoded.");
        Reject(() => QuestTeachingPackets.ReadCompletion(new(new byte[] { 1, 0, 6, 0 })));
        Reject(() => store.PlanTeachingMemory(Context(source), character.AccountId, character.Id, 63));
        var landing = SceneEntityPackets.GroundedRelocation(lease.ActorId, 557.156f, 231.398f, 3);
        Require(BitConverter.ToUInt16(landing, 10) == 110 && BitConverter.ToUInt32(landing, 14) == 3,
            "Ground relocation changed the native mode or movement epoch.");
        var chain = new uint[] { 3243,3244,3245,3246,3247,3280,3248,3249,3250,3251,3252,3253,3258,3254,3255,3256,3257,3277,3259,1440 };
        var mountCatalog = new ClientMountCatalog(resources, new(new(resources), new(resources)));
        var mountRewards = catalog.GetAll().SelectMany(d => d.Scripts[QuestPhase.RewardAction].Instructions
            .Where(i => i.Name == "RewardItem" && i.Arguments.Count == 2)
            .Select(i => new { Mission = d.Id, Item = QuestNativeRules.U(i.Arguments[0]) }))
            .Where(p => items.GetItem(p.Item)?.ItemType == 41).ToArray();
        foreach (var reward in mountRewards)
        {
            _ = mountCatalog.Get(reward.Item);
            Require(store.Check(reward.Mission).All(d => d.Name != "RewardItem"), "Mount quest reward has a blocked item branch.");
        }
        Require(mountRewards.Length == 5, "Current mount reward family changed; audit the new members.");
        Require(GlobalPropertyPackets.InitialCapability(GlobalPropertyPackets.FateTowerCapability) == 1
            && catalog.Get(3252)!.FeatureRewards.Contains(CharacterFeatures.DungeonEntry), "Toolbar source gates lost their data-driven rewards.");
        var food = new ClientEidolonFeedCatalog(resources).Plan(130012, 1, new(7, 1, 1, new Dictionary<byte, uint>()), profile.Level);
        Require(food.Granted == 6000 && food.Level > 1, "The current feeding family did not produce real growth.");
        WeaponInfusionTests.VerifyStateCodecAndResidual();
        var publicChains = QuestPublicChainReplay(target, character, source, resources, catalog, items);
        var report = new { character.Id, character.Name, Source = "Read-only retained role; detached production planner/Map replay; no live gameplay acceptance",
            PublicChains = publicChains,
            Follower = follower.Definition.ClientId, Families = families, MountRewards = mountRewards, FoodGrowth = food,
            Chain = chain.Select(id => new { Id = id, catalog.Get(id)!.Name, Diagnostics = store.Check(id) }),
            CompletedRewards = quests.Progress.Values.Where(p => p.Status == QuestStatus.Completed).Select(p => new
                { p.MissionId, Reward = catalog.Get(p.MissionId)!.Scripts[QuestPhase.RewardAction].Instructions }) };
        var path = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
        Directory.CreateDirectory(path);
        await File.WriteAllTextAsync(Path.Combine(path, "preface-proposal.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Retained-role preface macro/Map replay passed; family missions={families.Count}; evidence={path}. Remaining whole-mission diagnostics are separate.");

        static void Reject(Action run)
        {
            try { run(); } catch (InvalidDataException) { return; }
            throw new InvalidDataException("Unqualified preface request was accepted.");
        }
    }

    private sealed class QuestPrefaceClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
}
