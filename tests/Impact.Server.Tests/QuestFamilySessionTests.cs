using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestFamilySessionTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        using var directory = new SqliteTestDirectory("quest-family-session");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-family-tcp");
        var character = characters.Create(account, 0, "任务掉落衔接", 4, new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath); var initial = progress.GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "quest-family-tcp", [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        {
            using var cmd = db.CreateCommand(); CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(equipment.Rebuild(initial, inventory.Get(account, character.Id)).Profile));
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,3237,1,1);";
            cmd.Parameters.AddWithValue("$c", character.Id);
            cmd.ExecuteNonQuery();
        }
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment);
        var services = new QuestSessionServices(new(resources), store, source => NativeQuestStore.CreateCurrent(
            characters.DatabasePath, resources, inventory, equipment, activeEquipment: new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem),
            activeAttributeSource: _ => source));
        var rewardStore = new MonsterRewardStore(characters.DatabasePath, inventory, new(new(resources), equipment));
        var rewards = new MonsterRewardServices(new(resources, items.GetItem, data), rewardStore);
        var tasks = new ClientQuestCatalog(resources);
        var goals = tasks.Get(3238)!.Scripts[QuestPhase.Objective].Instructions;
        var currentMap = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!;
        var skills = new ClientSkillCatalog(resources);
        _ = skills.Gathering.Definitions;
        var placements = new List<SceneBiologyPlacement>();
        void Place(uint id, int quantity)
        {
            if (currentMap.Biology.FirstOrDefault(p => p.BiologyClientId == id
                && LocalSceneInteraction.FromDefinition(p.Definition).Type == 2) is { } gatherSource)
            { placements.Add(gatherSource); return; }
            var definition = new SceneBiologyDefinition(id, "Current family fixture", null, "1",
                resources.GetByClientId("C_Biology.ini", id).Single().Fields, TemplateMaxHp: 10, TemplateLevel: 1);
            for (var i = 0; i < quantity; i++) placements.Add(SceneTestData.Placement(checked((uint)placements.Count + 1), definition, 466.198f, 437.207f));
        }
        Place(10215, 1); Place(10206, 1);
        foreach (var goal in goals) Place(uint.Parse(goal.Arguments[0]), int.Parse(goal.Arguments[3]));
        var map = new SceneMapData(2, "Current task drop fixture", "S002", placements, [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory,
            map, world, new(resources), services, skills: skills, monsterRewards: rewards))
        {
            await transport.Enter(); await transport.Operation(9, 3238); await transport.Drain();
            await transport.Operation(1, 3238); await transport.Drain();
            Require(store.Get(account, character.Id, 3238)?.Status == QuestStatus.Active, "Current collection task was not accepted.");
            foreach (var goal in goals)
            {
                var expected = 0;
                foreach (var target in world.World.Snapshot().Actors.Where(a => a.IsAlive && a.BiologyId == uint.Parse(goal.Arguments[0])).Take(int.Parse(goal.Arguments[3])))
                {
                    var isGather = LocalSceneInteraction.FromDefinition(placements.First(p => p.BiologyClientId == target.BiologyId).Definition).Type == 2;
                    if (isGather)
                    {
                        var gatherSource = placements.First(p => p.BiologyClientId == target.BiologyId);
                        var radius = SceneBiologyPlayerCombatProfile.GetBodyRadius(gatherSource.Definition)!.Value;
                        // Real edge approach: outside the old center-only range2.
                        var approach = new ScenePoint(target.Position.X + radius + 1.5f + 1.9f, target.Position.Y);
                        world.World.MovePlayer(transport.Lease, approach);
                        await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage && U32(p, 2) == target.ActorId);
                        var use = new PacketWriter(CombatRequests.TargetedSkillMessage).U16(62034).U32(target.ActorId).U16(0).Build()[2..];
                        await transport.Handle(CombatRequests.TargetedSkillMessage, use);
                        var preparing = await transport.ReadUntil(p => Id(p) == 40994);
                        Require(preparing.Last()[13] == 1 && preparing.Last()[12] == 1,
                            "Gather did not enable the current bending preparation action.");
                        await transport.Handle(CombatRequests.TargetedSkillMessage, use);
                        var repeat = await transport.Drain();
                        Require(repeat.All(p => Id(p) != 40994 || p[12] != 0), "Duplicate click sent failure into accepted gathering.");
                        var moved = new ScenePoint(approach.X - .2f, approach.Y);
                        await transport.Handle(MovementRequests.MoveMessage, new PacketWriter(MovementRequests.MoveMessage)
                            .U32(BitConverter.SingleToUInt32Bits(moved.X)).U32(BitConverter.SingleToUInt32Bits(moved.Y))
                            .U32(BitConverter.SingleToUInt32Bits(moved.X)).U32(BitConverter.SingleToUInt32Bits(moved.Y))
                            .U16(0).U16(0).U16(0).U32(0).Build()[2..]);
                        var cancelled = await transport.Drain();
                        Require(cancelled.Any(p => Id(p) == 63186) && cancelled.Any(p => Id(p) == 16863)
                            && cancelled.Any(p => Id(p) == 40994 && p[12] == 0)
                            && world.World.Snapshot().Actors.Single(a => a.ActorId == target.ActorId).IsAlive,
                            "Movement cancellation omitted native state release or killed the collectible.");
                        await transport.Handle(CombatRequests.TargetedSkillMessage,
                            new PacketWriter(CombatRequests.TargetedSkillMessage).U16(62033).U32(target.ActorId).U16(0).Build()[2..]);
                    }
                    else Require(world.World.TryDamage(transport.Lease, target.ActorId, 10, 2).Accepted, "Could not create current objective death.");
                    expected++;
                    var received = await transport.ReadUntil(p => Id(p) == 13039 && p[2] == 1
                        && U32(p, 3) == target.BiologyId && U32(p, 7) == ((3238u << 16) | 2) && U16(p, 11) == expected);
                    Require(received.All(p => Id(p) != GroundTreasurePackets.SpawnMessage), "Free main bag quest reward fell on the floor.");
                    Require(received.Any(p => Id(p) == GroundTreasurePackets.PickUpOkMessage && U32(p, 6) == uint.Parse(goal.Arguments[2])),
                        "Automatic task delivery omitted the native receiving-item notification.");
                    if (isGather)
                        Require(received.Any(p => Id(p) == 16863 && U16(p, 10) == 62033)
                            && received.Any(p => Id(p) == 8941 && U16(p, 2) == 62033)
                            && received.Count(p => Id(p) == 40994 && p[12] == 1) == 1,
                            "Gather completion omitted action/result or started a second preparation.");
                }
            }
            Require(store.Get(account, character.Id, 3238)?.Status == QuestStatus.Ready, "Final TCP pickup did not immediately complete the collection goal.");
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10215);
            world.World.MovePlayer(transport.Lease, npc.Position);
            await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage && U32(p, 2) == npc.ActorId);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 3238); var next = await transport.Drain();
            Require(store.Get(account, character.Id, 3238)?.Status == QuestStatus.Completed
                && next.Any(p => Id(p) == 14457 && U16(p, 2) == 1 && U32(p, 4) == 3239)
                && goals.All(g => inventory.Get(account, character.Id).Items.All(i => i.TemplateId != uint.Parse(g.Arguments[2]))),
                "Collection turn-in did not recycle the original items and offer current3239.");
            await transport.Operation(1, 3239); var ready = await transport.Drain();
            Require(store.Get(account, character.Id, 3239)?.Status == QuestStatus.Ready
                && ready.Any(p => Id(p) == 13039 && U32(p, 3) == 3239 && U16(p, 11) == 4)
                && inventory.Get(account, character.Id).Items.Any(i => i.TemplateId == 30295), "NPC delivery item was not derived at TCP acceptance.");
        }
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory,
            map, world, new(resources), services, monsterRewards: rewards))
        {
            var entry = await transport.Enter();
            Require(entry.Any(p => Id(p) == 13039 && U32(p, 3) == 3239 && U16(p, 11) == 4), "Reentry lost derived NPCItem readiness.");
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10206);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 3239); await transport.Drain();
            Require(store.Get(account, character.Id, 3239)?.Status == QuestStatus.Completed
                && inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 30295), "Reentered NPCItem delivery did not finish/recycle once.");
        }
        var full = characters.Create(account, 1, "任务满包拾取", 4, new byte[32]);
        inventory.EnsureInitial(account, full.Id, "quest-full", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)], [new(0, 0, 10534, 1)]);
        var fullProfile = equipment.Rebuild(progress.GetOrCreate(full), inventory.Get(account, full.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath)) using (var cmd = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, full.Id, CharacterCurrencyStore.SerializeProfile(fullProfile));
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,3237,1,1);";
            cmd.Parameters.AddWithValue("$c", full.Id);  cmd.ExecuteNonQuery();
        }
        var fallbackWorld = ZoneSceneRuntime.CreateSharedScene(map);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(full, progress, inventory, map,
            fallbackWorld, new(resources), services, monsterRewards: rewards))
        {
            await transport.Enter(); await transport.Operation(9, 3238); await transport.Drain();
            await transport.Operation(1, 3238); await transport.Drain();
            var enemy = fallbackWorld.World.Snapshot().Actors.First(a => a.BiologyId == 40325);
            Require(fallbackWorld.World.TryDamage(transport.Lease, enemy.ActorId, 10, 2).Accepted, "Full-bag owned death failed.");
            var packets = await transport.ReadUntil(p => Id(p) == GroundTreasurePackets.SpawnMessage && U16(p, 22) == 30298);
            var actorId = U32(packets.Last(), 2);
            // Clear only the fixture's filler; production capacity handling is tested by the actual pickup.
            using (var db = BusinessDatabase.Open(characters.DatabasePath)) using (var cmd = db.CreateCommand())
            { cmd.CommandText = "DELETE FROM inventory_items WHERE character_id=$c AND template_id=10534;"; cmd.Parameters.AddWithValue("$c", full.Id); cmd.ExecuteNonQuery(); }
            await transport.Handle(GroundTreasurePackets.PickUpMessage, new PacketWriter(GroundTreasurePackets.PickUpMessage).U32(actorId).Build()[2..]);
            var picked = await transport.Drain();
            Require(picked.Any(p => Id(p) == GroundTreasurePackets.PickUpOkMessage)
                && picked.Any(p => Id(p) == 13039 && p[2] == 1 && U32(p, 3) == 40325 && U16(p, 11) == 1)
                && store.Get(account, full.Id, 3238)?.Status == QuestStatus.Active, "Manual pickup did not publish partial type2 progress before readiness.");
        }
        directory.Complete();
        Console.WriteLine("VERIFIED current3238->3239 TCP: original goals, automatic owned blood delivery, original mushroom generator and unlearned built-in gathering, partial PMS type2 updates/Ready, recycle/reward, followup, derived NPCItem and reentry. Fixture prerequisite3237 does not verify that task.");
    }
    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
