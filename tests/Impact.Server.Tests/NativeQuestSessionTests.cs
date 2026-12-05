using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class NativeQuestSessionTests
{
    internal static async Task Run()
    {
        var mappedSnapshot = QuestPackets.Snapshot(new([
            new(3227, QuestStatus.Completed, 3), new(3234, QuestStatus.Active, 1)], [3233], [new(3234, 40323, 1)]));
        Require(mappedSnapshot.SequenceEqual(Convert.FromHexString(
            "0B4802009B0C0100A20C030000000100839D00000100A20C010000000100A10C0000010000000000")),
            "S18443 explicit history/monster goals/closed branches differs from the mapped current reader.");
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) return;
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, game, index));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        using var directory = new SqliteTestDirectory("quest-session-tests");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-card-session");
        var character = characters.Create(account, 0, "任务卡接取", 4, new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "quest-card-fixture", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + characters.DatabasePath))
        {
            db.Open();
            CharacterProfileTestSupport.WriteJson(db, character.Id, JsonSerializer.Serialize(equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile));
        }
        var read = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment);
        var services = new QuestSessionServices(new(resources), read,
            activity => NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment,
                activeEquipment: adapter, activeAttributeSource: _ => activity));
        var raw = resources.GetByClientId("C_Biology.ini", 10219).Single();
        var npc = new SceneBiologyDefinition(10219, "Current quest NPC", null, "1", raw.Fields, TemplateMaxHp: 10, TemplateLevel: 1);
        var merchantRaw = resources.GetByClientId("C_Biology.ini", 10209).Single();
        var merchant = new SceneBiologyDefinition(10209, "Current merchant", null, "1", merchantRaw.Fields,
            TemplateMaxHp: 108, TemplateLevel: 1);
        var map = new SceneMapData(2, "Quest session fixture", "S002",
            [SceneTestData.Placement(11, npc, 466.198f, 437.207f),
                SceneTestData.Placement(12, merchant, 466.198f, 437.207f)], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        var npcCatalog = new ClientNpcInteractionCatalog(resources);
        var identity = QuestPackets.ReadOperation(new PacketReader([9, 0, 0x9b, 0x0c, 0, 0, 255, 255, 255, 255]));
        Require(identity == new QuestWindowRequest(9, 3227, uint.MaxValue), "Live click bytes did not decode as remote card open.");
        Require(read.Check(3227).Count == 0, "Current first task still lacks normal-creation or revive-point consumer.");
        await using (var transport = await Transport.Open(character, progress, inventory, map, world, npcCatalog, services))
        {
            await transport.Enter();
            await transport.Operation(1);
            Require((await transport.Drain()).Any(p => Id(p) == 1978) && read.Get(account, character.Id, 3227) is null,
                "Client acceptance bypassed the server-opened window.");
            await transport.Handle(27827, new PacketWriter(27827).U32(0).Build()[2..]);
            await transport.Operation(9);
            await transport.Handle(27827, new PacketWriter(27827).U32(0).Build()[2..]);
            var cardPackets = await transport.Drain();
            var opened = cardPackets.Single(p => Id(p) == QuestPackets.WindowMessage);
            Require(Id(opened) == 14457 && U16(opened, 2) == 1 && U32(opened, 4) == 3227 && U32(opened, 8) == 0
                && read.Get(account, character.Id, 3227) is null, "Card click did not open exact state1/context0 without accepting, or actor0 closed it.");
            Require(cardPackets.Count == 2 && cardPackets[0].SequenceEqual(NpcInteractionPackets.CloseDialogue())
                && cardPackets[1].SequenceEqual(opened),
                "Task-card trailing actor0 reset the client mission after opening its task window.");
            await transport.Operation(1);
            var accepted = await transport.Drain();
            Require(accepted.Any(p => Id(p) == 13039 && U16(p, 11) == 4)
                && read.Get(account, character.Id, 3227)?.Status == QuestStatus.Ready
                && progress.GetOrCreate(character).QuestRevivePoint == new QuestRevivePoint(2, 11),
                "Real first-task acceptance/revive point and initialized report target did not commit together or send state4.");
            await transport.Operation(1);
            Require((await transport.Drain()).Any(p => Id(p) == 1978), "Acceptance reused a consumed window.");
            await transport.Handle(27827, new PacketWriter(27827).U32(0).Build()[2..]);
            Require((await transport.Drain()).Single().SequenceEqual(NpcInteractionPackets.CloseDialogue()),
                "Closing the task card left native NPC requests disabled.");
            var merchantActor = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10209).ActorId;
            await transport.Handle(27827, new PacketWriter(27827).U32(merchantActor).Build()[2..]);
            Require((await transport.Drain()).Any(p => Id(p) == NpcInteractionPackets.DialogueMessage && U32(p, 2) == 5153),
                "Merchant dialogue could not follow the remote task-card close.");
            await transport.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]);
            Require((await transport.Drain()).Any(p => Id(p) == NpcInteractionPackets.EnterShopMessage
                && U32(p, 2) == 10209 && U16(p, 6) == 1),
                "Merchant store could not follow the remote task-card close.");
            await transport.Handle(27827, new PacketWriter(27827).U32(0xdeadbeef).Build()[2..]);
            await transport.Drain();
            Require(read.Get(account, character.Id, 3227)?.Status == QuestStatus.Ready, "Unverified NPC changed an initialized report task.");
            var actor = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10219).ActorId;
            await transport.Handle(27827, new PacketWriter(27827).U32(actor).Build()[2..]);
            var ready = await transport.Drain();
            Require(ready.Any(p => Id(p) == 14457 && U16(p, 2) == 2 && U32(p, 8) == 10219),
                "Qualified report NPC did not open the delivery window.");
            await transport.Operation(2);
            var delivered = await transport.Drain();
            Require(delivered.Any(p => Id(p) == 14457 && U16(p, 2) == 4)
                && delivered.Any(p => Id(p) == 13039 && U16(p, 11) == 1)
                && delivered.Any(p => Id(p) == 19201) && delivered.Any(p => Id(p) == 30580)
                && progress.GetOrCreate(character) is { Level: 1, Experience: 109, QuestRevivePoint: { MapClientId: 2, NodeId: 11 } } saved
                && saved.ExtendedProperties.GetValueOrDefault((ushort)1) == 10,
                "Delivery did not publish current finish/progress/XP/gold or lost the saved revive point.");
            Require(delivered.Count(p => Id(p) == ChannelTextPackets.Message && p[2] == 12) == 1
                && delivered.Count(p => Id(p) == ChannelTextPackets.Message && p[2] == 13) == 1,
                "Quest delivery missed or duplicated classified XP/gold notifications.");
            Require(delivered.Any(p => Id(p) == 14457 && U16(p, 2) == 1 && U32(p, 4) == 3261),
                "First task delivery did not offer the qualified career followup without another NPC click.");
            await transport.Operation(2);
            Require((await transport.Drain()).All(p => Id(p) != ChannelTextPackets.Message || p[2] is not (12 or 13 or 14)),
                "Rejected quest replay emitted reward notifications.");
            Require(progress.GetOrCreate(character).Experience == 109 && read.Get(account, character.Id, 3227)?.Status == QuestStatus.Completed,
                "Replayed task delivery granted another reward.");
        }
        await using (var reopened = await Transport.Open(character, progress, inventory, map, world, npcCatalog, services))
        {
            var restored = await reopened.Enter();
            Require(restored.Any(p => Id(p) == 13039 && U16(p, 11) == 1), "Reentry lost the committed current task state.");
            await reopened.Operation(9);
            Require((await reopened.Drain()).Any(p => Id(p) == 1978), "Completed task reopened for reward replay.");
        }
        directory.Complete();
        await VerifyStarter(resources, items, equipment, adapter, 1048576, 3233, 110196);
        await VerifyStarter(resources, items, equipment, adapter, 4, 3261, 110178);
        Console.WriteLine("VERIFIED current3227 TCP task card9/window1/accept3/qualified NPC4/turn-in1, revive/XP/gold, consumed-window replay and reentry.");
    }

    private static async Task VerifyStarter(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientStrengtheningAttributeCatalog equipment, ClientMainWeaponStrengtheningAdapter adapter,
        uint mask, uint mission, uint itemId)
    {
        using var directory = new SqliteTestDirectory("quest-starter-session-tests");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("starter-chain");
        var character = characters.Create(account, 0, "职业分支", checked((int)mask), new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "starter-chain", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + characters.DatabasePath))
        {
            db.Open();
            CharacterProfileTestSupport.WriteJson(db, character.Id, JsonSerializer.Serialize(profile));
            using var write = db.CreateCommand();
            write.CommandText = "INSERT INTO character_quests VALUES($character,3227,1,3);";
            write.Parameters.AddWithValue("$character", character.Id); write.ExecuteNonQuery();
        }
        var initialSkills = new ClientSkillCatalog(resources);
        var starter = new QuestStarterEffects(resources, inventory, initialSkills);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        var check = store.Check(mission);
        Require(check.Count == 0, $"Starter {mission} still blocked: " + string.Join(";", check.Select(c => c.Name + ":" + c.Reason)));
        var services = new QuestSessionServices(new(resources), store,
            activity => NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment,
                activeEquipment: adapter, activeAttributeSource: _ => activity, starterEffects: starter));
        // Same static preflight/XP threshold warmup as the real host; no character
        // mutation. The live constructor below also reuses the reward equipment adapter.
        services.SupportedAtNpc(10219);
        starter.Growth.GetDefinition(2);
        var raw = resources.GetByClientId("C_Biology.ini", 10219).Single();
        var npc = new SceneBiologyDefinition(10219, "Current starter NPC", null, "1", raw.Fields, TemplateMaxHp: 10, TemplateLevel: 1);
        var placements = new List<SceneBiologyPlacement> { SceneTestData.Placement(11, npc, 466.198f, 437.207f) };
        var nextNpc = new SceneBiologyDefinition(10213, "Current rabbit task turn-in NPC", null, "1",
            resources.GetByClientId("C_Biology.ini", 10213).Single().Fields, TemplateMaxHp: 10, TemplateLevel: 1);
        placements.Add(SceneTestData.Placement(12, nextNpc, 466.198f, 437.207f));
        foreach (var id in new uint[] { 40323, 40324 })
        {
            var monster = new SceneBiologyDefinition(id, "Current objective monster", null, "1",
                resources.GetByClientId("C_Biology.ini", id).Single().Fields, TemplateMaxHp: 10, TemplateLevel: 1);
            for (var n = 0; n < 3; n++) placements.Add(SceneTestData.Placement(checked((uint)placements.Count + 20), monster, 466.198f, 437.207f));
        }
        var map = new SceneMapData(2, "Starter fixture", "S002", placements, [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        var mainWeapon = new ClientMainWeaponCatalog(resources, adapter);
        var weaponResources = new PlayerWeaponResourceStore(characters.DatabasePath, mainWeapon);
        await using var transport = await Transport.Open(character, progress, inventory, map, world, new(resources), services,
            mainWeapon, initialSkills, weaponResources);
        await transport.Enter();
        var actor = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10219).ActorId;
        var oldKill = world.World.Snapshot().Actors.First(a => a.BiologyId == 40323);
        Require(world.World.TryDamage(transport.Lease, oldKill.ActorId, 10, 2).Accepted, "Could not create a qualified pre-acceptance death.");
        await transport.Handle(27827, new PacketWriter(27827).U32(actor).Build()[2..]);
        var opened = await transport.Drain();
        Require(opened.Any(p => Id(p) == 14457 && U16(p, 2) == 1 && U32(p, 4) == mission), "NPC did not offer the current profession's starter branch.");
        await transport.Operation(1, mission); await transport.Drain();
        var granted = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == itemId);
        var expectedQuality = ushort.Parse(resources.GetByClientId("C_Item.ini", itemId).Single().Fields[17], System.Globalization.CultureInfo.InvariantCulture);
        Require(granted is { ContainerId: 0, Quantity: 1 } && granted.QualityCode == expectedQuality
            && granted.AttributeQuality is not null && granted.Field58 >= granted.Durability && granted.Field58 != 0,
            "Starter grant is not a qualified current equipment instance.");
        Require(progress.GetOrCreate(character).QuestDisabledMissions.Count == 20
            && !progress.GetOrCreate(character).QuestDisabledMissions.Contains(mission)
            && !store.PreviewAcceptance(account, character.Id, mask == 4 ? 3233u : 3261u).Success,
            "Competing career branch was completed, re-opened or not disabled.");
        var acceptedSnapshot = store.ReadClientSnapshot(account, character.Id);
        Require(acceptedSnapshot.DisabledMissions.Count == 20 && acceptedSnapshot.Progress.Single(p => p.MissionId == 3227).Status == QuestStatus.Completed,
            "Client snapshot lost closed branches or completed prerequisite history.");
        await transport.Handle(54095, new PacketWriter(54095).U16(0).U16(granted.Slot).U16(0).U16(1).U16(5).U16(0).Build()[2..]);
        var equipped = await transport.Drain();
        Require(store.Get(account, character.Id, mission)?.Status == QuestStatus.Ready
            && equipped.Any(p => Id(p) == 13039 && U32(p, 3) == mission && U16(p, 11) == 4), "Live equipment change did not refresh the task objective.");
        await transport.Handle(27827, new PacketWriter(27827).U32(actor).Build()[2..]); await transport.Drain();
        await transport.Operation(2, mission); var delivered = await transport.Drain();
        Require(store.Get(account, character.Id, mission)?.Status == QuestStatus.Completed
            && progress.GetOrCreate(character).Experience == 109
            && delivered.Any(p => Id(p) == 42299), "Starter turn-in failed or lost its transactional spell_on reward.");
        var deliverySnapshot = ReadSnapshot(delivered.Single(p => Id(p) == 18443));
        Require(deliverySnapshot.States[mission] == 1 && deliverySnapshot.States[3227] == 1
            && deliverySnapshot.States.Count(p => p.Value == 5) == 20 && deliverySnapshot.Completed == 2,
            "Starter delivery did not repair the native diary's completed history and disabled alternatives.");
        var bars = new HotbarStore(characters.DatabasePath).Get(account, character.Id);
        Require(bars.Count == 4 && bars[0].Any(v => v != ulong.MaxValue && v >> 56 == 6), "Starter did not persist qualified initial skill shortcuts.");
        Require(delivered.Any(p => Id(p) == 14457 && U16(p, 2) == 1 && U32(p, 4) == 3234)
            && store.Get(account, character.Id, 3234) is null,
            "Delivery did not automatically OFFER the next task while retaining its acceptance confirmation.");
        await transport.Operation(2, mission); await transport.Drain();
        Require(progress.GetOrCreate(character).Experience == 109 && inventory.Get(account, character.Id).Items.Count(i => i.TemplateId == itemId) == 1,
            "Starter replay duplicated XP or equipment.");
        await transport.Operation(1, 3234); var acceptedNext = await transport.Drain();
        Require(store.Get(account, character.Id, 3234)?.Status == QuestStatus.Active, "The following monster task could not be accepted.");
        Require(acceptedNext.Any(p => IsGoal(p, 0x0CA2000100009D83UL, 0))
            && acceptedNext.Any(p => IsGoal(p, 0x0CA2000100009D84UL, 0)),
            "Acceptance did not initialize both current native monster goal keys.");
        Require(store.ReadObjectives(account, character.Id, 3234).Count == 0, "Pre-acceptance death was credited to the following task.");
        var foreign = world.World.RegisterPlayer(99, 99, new(466.198f, 437.207f), 100, 100);
        var foreignTarget = world.World.Snapshot().Actors.First(a => a.BiologyId == 40324 && a.IsAlive);
        Require(world.World.TryDamage(foreign, foreignTarget.ActorId, 10, 2).Accepted, "Could not create foreign death.");
        await transport.Handle(27827, new PacketWriter(27827).U32(0).Build()[2..]); await transport.Drain();
        Require(store.ReadObjectives(account, character.Id, 3234).Count == 0, "Foreign death credited a solo task.");
        var killGoals = new ClientQuestCatalog(resources).Get(3234)!.Scripts[QuestPhase.Objective].Instructions;
        var observedKills = new List<byte[]>();
        foreach (var goal in killGoals)
        {
            foreach (var target in world.World.Snapshot().Actors.Where(a => a.BiologyId == uint.Parse(goal.Arguments[0]) && a.IsAlive)
                .Take(int.Parse(goal.Arguments[1])))
                Require(world.World.TryDamage(transport.Lease, target.ActorId, 10, 2).Accepted, "Own authoritative kill was rejected.");
            // No incoming request: the session's serialized tick must publish the goal.
            var key = goal.Arguments[0] == "40323" ? 0x0CA2000100009D83UL : 0x0CA2000100009D84UL;
            observedKills.AddRange(await transport.ReadUntil(p => IsGoal(p, key, 1)));
            if (goal.Arguments[0] == "40323") Require(store.Get(account, character.Id, 3234)?.Status == QuestStatus.Active,
                "A single monster completed both independent task goals.");
        }
        var kills = observedKills;
        var objectives = store.ReadObjectives(account, character.Id, 3234);
        Require(store.Get(account, character.Id, 3234)?.Status == QuestStatus.Ready && objectives.Count == 2
            && killGoals.All(g => objectives.GetValueOrDefault(g.Slot) == long.Parse(g.Arguments[1]))
            && kills.Any(p => Id(p) == 13039 && U32(p, 3) == 3234 && U16(p, 11) == 4),
            "Death journal did not complete and publish the following task's two goals.");
        await transport.Handle(27827, new PacketWriter(27827).U32(0).Build()[2..]); await transport.Drain();
        Require(store.ReadObjectives(account, character.Id, 3234).OrderBy(c => c.Key).SequenceEqual(objectives.OrderBy(c => c.Key)),
            "Death journal replay duplicated goal credit.");
        // A reconnect retires the previous session/journal owner before acquiring the replacement.
        await transport.DisposeAsync();
        await using (var reentry = await Transport.Open(character, progress, inventory, map, world, new(resources), services,
            mainWeapon, initialSkills, weaponResources))
        {
            var restored = await reentry.Enter();
            var full = ReadSnapshot(restored.Single(p => Id(p) == 18443));
            Require(full.States[mission] == 1 && full.States[3234] == 4 && full.States.Count(p => p.Value == 5) == 20
                && full.Goals.GetValueOrDefault(0x0CA2000100009D83UL) == 1
                && full.Goals.GetValueOrDefault(0x0CA2000100009D84UL) == 1,
                "Native full-state reentry lost completed/disabled states or authoritative goal counts.");
            Require(restored.Any(p => IsGoal(p, 0x0CA2000100009D83UL, 1))
                && restored.Any(p => IsGoal(p, 0x0CA2000100009D84UL, 1)), "Reentry lost persisted monster goal counters.");
            var nextActor = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10213).ActorId;
            await reentry.Handle(27827, new PacketWriter(27827).U32(nextActor).Build()[2..]); await reentry.Drain();
            await reentry.Operation(2, 3234); var rabbitDelivered = await reentry.Drain();
            var finished = ReadSnapshot(rabbitDelivered.Single(p => Id(p) == 18443));
            Require(finished.States[3234] == 1 && finished.Completed == 3 && finished.Goals.Count == 0
                && finished.States.Count(p => p.Value == 5) == 20
                && store.ReadObjectives(account, character.Id, 3234).Count == 0,
                "Rabbit delivery retained an active/goal state or lost completed/disabled history.");
        }
        directory.Complete();
        Console.WriteLine($"WARM quest NPC/operation handler maxMs={transport.QuestTimings.Max():F2}, requests={transport.QuestTimings.Count}; static warmup excluded.");
        Console.WriteLine($"VERIFIED profession{mask} task{mission}: grant/equip/turn-in/shortcuts/replay -> automatic3234 offer/confirm; tick-only kind1 partial/Ready goals and reentry; old/foreign/replayed death excluded.");
    }

    internal static async Task VerifyTargetTool(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientStrengtheningAttributeCatalog equipment, SceneMapData currentMap, ClientItemUseCatalog use, uint? workerPlacementId = null)
    {
        using var directory = new SqliteTestDirectory("quest-tool-session-tests");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("tool-tcp");
        var character = characters.Create(account, 0, "任务锤协议", 4, new byte[32]);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "tool-tcp", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var write = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, JsonSerializer.Serialize(profile));
            write.CommandText = "INSERT INTO character_quests VALUES($character,3234,1,3);";
            write.Parameters.AddWithValue("$character", character.Id); write.ExecuteNonQuery();
        }
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment);
        var services = new QuestSessionServices(new(resources), store,
            activity => NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment,
                activeEquipment: adapter, activeAttributeSource: _ => activity));
        var workerSource = currentMap.Biology.First(b => b.BiologyClientId == 40338
            && (workerPlacementId is null || b.ClientId == workerPlacementId));
        var lifecycle = CandidateSceneGeneratorLifecycle.Qualify(currentMap)[workerSource.ClientId!.Value];
        var linked = TargetToolTests.LinkedPlacements(lifecycle);
        var map = currentMap with { Biology = [workerSource, currentMap.Biology.First(b => b.BiologyClientId == 10213),
            .. currentMap.Biology.Where(b => b.ClientId is { } key && linked.Contains(key))] };
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        var itemUse = new ItemUseStore(characters.DatabasePath, inventory, use.GetByClientId, use.GetBatchByClientId, use.Plan);
        await using var transport = await Transport.Open(character, progress, inventory, map, world, new(resources), services, itemUse: itemUse);
        await transport.Enter();
        await transport.Operation(9, 3235); await transport.Drain();
        await transport.Operation(1, 3235); var accepted = await transport.Drain();
        Require(store.Get(account, character.Id, 3235)?.Status == QuestStatus.Active
            && accepted.Any(p => Id(p) == 13039 && U32(p, 3) == 3235), "TCP could not accept the hammer task.");
        var tool = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 30297);
        var worker = world.World.Snapshot().Actors.Single(a => a.BiologyId == 40338);
        var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10213);
        async Task<IReadOnlyList<byte[]>> Use(uint target)
        {
            await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(tool.Slot).U16(0)
                .U32(target).U32(30297).String("").U16(0).U16(0).U16(0).Build()[2..]);
            return await transport.Drain();
        }
        await Use(worker.ActorId); // player's initial landing is far away
        Require(store.ReadObjectives(account, character.Id, 3235).Count == 0 && world.World.Snapshot().Actors.Single(a => a.ActorId == worker.ActorId).IsAlive,
            "TCP accepted an out-of-range tool.");
        world.World.MovePlayer(transport.Lease, worker.Position);
        await Use(npc.ActorId);
        Require(store.ReadObjectives(account, character.Id, 3235).Count == 0, "TCP wrong template received kill credit.");
        var used = await Use(worker.ActorId);
        Require(store.Get(account, character.Id, 3235)?.Status == QuestStatus.Ready
            && used.Any(p => Id(p) == 13039 && p[2] == 1 && U16(p, 11) == 1)
            && used.Any(p => Id(p) == 18443) && used.Any(p => Id(p) == 40994)
            && inventory.Get(account, character.Id).Items.Single().InstanceId == tool.InstanceId,
            "C21783 did not immediately publish Ready, count, full diary, use start and reusable slot.");
        await Use(worker.ActorId);
        Require(store.ReadObjectives(account, character.Id, 3235).Values.Single() == 1, "TCP replay counted twice.");
        var wake = await transport.ReadUntil(p => Id(p) == 41006);
        var awake = world.World.Snapshot().Actors.Single(a => linked.Contains(a.PlacementId));
        var expectedAction = CandidateSceneGeneratorLifecycle.Qualify(currentMap)[awake.PlacementId]
            .PatrolEvents.Values.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<SceneGeneratorAction>().Single().ActionId;
        Require(wake.Any(p => Id(p) == 25361 && U32(p, 2) == awake.ActorId && U16(p, 6) == expectedAction)
            && wake.Any(p => Id(p) == 41006 && U32(p, 2) == awake.ActorId && p[6] == 9),
            "Wake-up generator did not publish current action/say packets after registering its actor.");
        world.World.MovePlayer(transport.Lease, npc.Position);
        await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
        await transport.Operation(2, 3235); var delivered = await transport.Drain();
        Require(store.Get(account, character.Id, 3235)?.Status == QuestStatus.Completed
            && delivered.Any(p => Id(p) == 18443) && progress.GetOrCreate(character).Experience != profile.Experience,
            "Hammer completion could not deliver its current reward through the native task flow.");
        directory.Complete();
        Console.WriteLine($"VERIFIED current3235 TCP workerPlacement={workerSource.ClientId} accept/tool/grant -> wrong target and range rejection -> immediate goal1/Ready -> current wake action/say -> NPC turn-in, reuse and replay isolation.");
    }

    internal sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer, ZoneSession session) : IAsyncDisposable
    {
        private bool disposed;
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(25));
        internal List<double> QuestTimings { get; } = [];
        internal (long PendingReads, long StateReads) SceneEventDatabaseReads => session.QuestSceneDatabaseReads;
        internal long AutomaticQuestObservations => session.QuestAutomaticObservationCount;
        internal bool HasObservedQuestInventory => typeof(ZoneSession).GetField("questObservedInventory",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session) is not null;
        internal InventorySnapshot InventoryPublicationBaseline => (InventorySnapshot)typeof(ZoneSession).GetProperty("snapshot",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        internal async Task WaitForSceneEventColdReadsAsync(long minimumPendingReads)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            while (SceneEventDatabaseReads.PendingReads < minimumPendingReads)
            {
                if (started.Elapsed > TimeSpan.FromSeconds(10))
                    throw new InvalidOperationException($"Cold scene-event initialization did not complete: expected>={minimumPendingReads}, observed={SceneEventDatabaseReads}.");
                await Task.Delay(10, timeout.Token);
            }
            // Counters increment before their PG SELECTs. Wait behind the current
            // per-session operation before declaring this cold read completed.
            var gate = (SemaphoreSlim)typeof(ZoneSession).GetField("operationGate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
            await gate.WaitAsync(timeout.Token);
            gate.Release();
        }
        internal async Task DeliverQuestView(QuestClientSnapshot view, long account, long character)
        {
            var gate = (SemaphoreSlim)typeof(ZoneSession).GetField("operationGate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
            await gate.WaitAsync(timeout.Token);
            try
            {
                var job = new DeathRewardWork(Guid.NewGuid(), account, character, Lease.ActorId,
                    new("quest-late-view"), [], [], null);
                var method = typeof(ZoneSession).GetMethod("ApplyDeathRewardResultAsync",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                // The result inventory is ignored when the live owner is available.
                await (Task)method.Invoke(session, [job, new DeathRewardResult(null, [], new([], []), view, []), connection, timeout.Token])!;
            }
            finally { gate.Release(); }
        }
        internal Task TransferRequested => session.AutomaticTransferRequested;
        internal ScenePlayerLease Lease => (ScenePlayerLease)typeof(ZoneSession).GetField("sceneLease",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        internal static async Task<Transport> Open(Character character, CharacterProgressStore progress, InventoryStore inventory,
            SceneMapData map, ZoneSceneDefinition world, ClientNpcInteractionCatalog npc, QuestSessionServices services,
            ClientMainWeaponCatalog? mainWeapon = null, ClientSkillCatalog? skills = null, PlayerWeaponResourceStore? weaponResources = null,
            ItemUseStore? itemUse = null, PlayerTargetSkillServices? targetSkills = null, CharacterLocationStore? locationStore = null,
            MonsterRewardServices? monsterRewards = null, AdventureRoadServices? adventureRoad = null,
            LocalSceneRegistry? sceneRegistry = null)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient(); await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token); var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer, new ZoneSession(character, progress, inventory, [], map,
                    sharedSceneDefinition: world, npcInteractionCatalog: npc, questServices: services,
                    mainWeaponCatalog: mainWeapon, skillCatalog: skills,
                    weaponResources: weaponResources, itemUse: itemUse, targetSkills: targetSkills, locationStore: locationStore,
                    monsterRewards: monsterRewards, adventureRoad: adventureRoad, sceneRegistry: sceneRegistry));
            }
            finally { listener.Stop(); }
        }
        internal async Task Handle(ushort id, byte[] body)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            Require(await session.HandleAsync(id, new(body), connection, timeout.Token), "Task request was not handled.");
            if (id is 27827 or 59378) QuestTimings.Add(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        internal Task Operation(ushort state, uint mission = 3227) => Handle(59378, new PacketWriter(59378).U16(state).U32(mission).U32(uint.MaxValue).Build()[2..]);
        internal async Task<IReadOnlyList<byte[]>> Enter()
        {
            await Handle(43672, []); await peer.ReadAsync(timeout.Token);
            foreach (var id in ZoneInitializationPackets.RequestSequence) { await Handle(id, []); await peer.ReadAsync(timeout.Token); }
            await Handle(15433, []); return await Drain();
        }
        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token, includeEconomicNotifications: true); if (Id(packet) == ushort.MaxValue) return packets; packets.Add(packet); }
        }
        internal async Task<IReadOnlyList<byte[]>> ReadUntil(Func<byte[], bool> match)
        {
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token, includeEconomicNotifications: true); packets.Add(packet); if (match(packet)) return packets; }
        }
        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static bool IsGoal(byte[] p, ulong key, ushort count) => Id(p) == 13039 && p[2] == 1
        && BinaryPrimitives.ReadUInt64LittleEndian(p.AsSpan(3)) == key && U16(p, 11) == count;
    internal static (Dictionary<uint, ushort> States, Dictionary<ulong, ushort> Goals, ushort Completed,
        IReadOnlyList<Impact.Server.Domain.Quests.QuestTrackingSlot> Tracking) ReadSnapshot(byte[] packet)
    {
        var reader = new PacketReader(packet[2..]);
        var states = new Dictionary<uint, ushort>(); var goals = new Dictionary<ulong, ushort>();
        var a = reader.U16(); for (var n = 0; n < a; n++) states.Add(reader.U16(), reader.U16());
        Require(reader.U16() == 0, "Unexpected repeat count family in ordinary snapshot.");
        var c = reader.U16(); for (var n = 0; n < c; n++)
        { var low = reader.U32(); var high = reader.U32(); goals.Add(((ulong)high << 32) | low, reader.U16()); }
        Require(reader.U16() == 0, "Unexpected compressed bitmap instead of explicit history.");
        var e = reader.U16(); for (var n = 0; n < e; n++) states.Add(reader.U16(), 5);
        var tracking = new List<Impact.Server.Domain.Quests.QuestTrackingSlot>();
        var f = reader.U16(); for (var n = 0; n < f; n++) tracking.Add(new(reader.U32(), reader.Byte()));
        var completed = reader.U16(); Require(reader.U16() == 0 && reader.U16() == 0, "Unexpected additional task counters.");
        reader.End(); return (states, goals, completed, tracking);
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
