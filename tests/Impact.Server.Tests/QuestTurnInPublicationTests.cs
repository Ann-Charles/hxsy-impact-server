using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestTurnInPublicationTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        await Verify(resources, 3239, true);
        await Verify(resources, 3227, true);
        await Verify(resources, 3239, false);
        await Verify(resources, 3241, true);
        await Verify(resources, 3242, true);
        await Verify(resources, 3242, false);
        await Verify(resources, 3242, true, fullBag: true);
    }

    private static async Task Verify(ClientResourceCatalog resources, uint mission, bool nearThreshold, bool fullBag = false)
    {
        using var directory = new SqliteTestDirectory("quest-turnin-publication");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-publication");
        var character = characters.Create(account, 0, "任务升级回归", 1 << 20, new byte[32]);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(path, items.GetItem, new ClientEquipmentScoreCatalog(resources, items.GetItem));
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        inventory.EnsureInitial(account, character.Id, "quest-publication", [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)],
            fullBag ? new[] { new InitialInventoryItem(1, 5, 110196, 1) }
                .Concat(Enumerable.Range(0, 30).Select(s => new InitialInventoryItem(0, checked((ushort)s), 30295, 1))).ToArray()
                : [new(1, 5, 110196, 1), new(0, 0, 30295, 1)]);
        var skills = new ClientSkillCatalog(resources);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var growth = new ClientCharacterGrowthCatalog(resources);
        var experience = new CharacterExperienceStore(growth, equipment, adapter);
        // Accepted task/level are isolated fixtures; the real requests below exercise
        // turn-in, growth, equipment, passive sources, skills and reconnect together.
        using (var db = BusinessDatabase.Open(path))
        using (var tx = db.BeginTransaction())
        {
            var prepared = experience.SetLevelInTransaction(db, tx, character.Id, 4);
            prepared = prepared with { AdventureRoadNodes = [40, 41], Experience = nearThreshold ? growth.GetNormalExperienceRequired(4) - 1 : 0 };
            prepared = equipment.InitializeStatPoints(prepared);
            prepared = prepared with { StatPoints = prepared.StatPoints.Allocate(0, 3, 0, 0) };
            prepared = equipment.Rebuild(prepared, InventoryStore.ReadSnapshot(db, tx, character.Id)).Profile;
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(prepared), tx);
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,$m,3,1);";
            cmd.Parameters.AddWithValue("$c", character.Id); cmd.Parameters.AddWithValue("$m", (long)mission);
            cmd.ExecuteNonQuery();
            foreach (var goal in new ClientQuestCatalog(resources).Get(mission)!.Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name is "NPCItem" or "MonsterKilled"))
            {
                using var objective = db.CreateCommand(); objective.Transaction = tx;
                objective.CommandText = "INSERT INTO character_quest_objectives VALUES($c,$m,$s,1);";
                objective.Parameters.AddWithValue("$c", character.Id); objective.Parameters.AddWithValue("$m", (long)mission);
                objective.Parameters.AddWithValue("$s", goal.Slot); objective.ExecuteNonQuery();
            }
            tx.Commit();
        }
        var starter = new QuestStarterEffects(resources, inventory, skills);
        var read = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment, starterEffects: starter);
        var services = new QuestSessionServices(new(resources), read,
            activity => NativeQuestStore.CreateCurrent(path, resources, inventory, equipment,
                activeEquipment: adapter, activeAttributeSource: _ => activity, starterEffects: starter),
            starter.SceneEvents, new(path));
        var main = new ClientMainWeaponCatalog(resources, adapter);
        var weapon = new PlayerWeaponResourceStore(path, main);
        var road = new AdventureRoadServices(new(path, new(resources, new(resources)), weapon), new(resources));
        var canonical = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!;
        var definition = services.Catalog.Get(mission)!;
        var map = canonical with { Biology = [canonical.Biology.First(p => p.BiologyClientId == definition.FinishNpcId)] };
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        var before = progress.GetOrCreate(character);
        CharacterInitialProfile after;
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory,
            map, world, new(resources), services, main, skills, weapon, adventureRoad: road))
        {
            await transport.Enter();
            try { world.World.ValidatePlayerAttributeProfile(transport.Lease, before with { Level = 5 }); throw new InvalidOperationException("Missing growth plan passed preflight."); }
            catch (InvalidDataException error) when (error.Message == "attribute-level-transition-build-plan-unavailable") { }
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == definition.FinishNpcId);
            world.World.MovePlayer(transport.Lease, npc.Position);
            await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage && U32(p, 2) == npc.ActorId);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            Require(read.Get(account, character.Id, mission)?.Status == QuestStatus.Ready, "NPC/inventory did not make the fixture ready.");
            if (fullBag)
            {
                await transport.Operation(2, mission); var denied = await transport.Drain();
                var failed = progress.GetOrCreate(character);
                Require(denied.Any(p => Id(p) == RequestFailurePackets.FailureMessage)
                    && !denied.Any(p => Id(p) == CharacterExperiencePackets.LevelUpMessage)
                    && failed.Level == before.Level && failed.Experience == before.Experience
                    && failed.ExtendedProperties.SequenceEqual(before.ExtendedProperties)
                    && read.Get(account, character.Id, mission)?.Status == QuestStatus.Ready
                    && inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 130101),
                    "Full bag committed an earlier XP/level/currency reward or changed the task.");
                inventory.Discard(account, character.Id, new(0, 0), 1);
                await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            }
            await transport.Operation(2, mission); var packets = await transport.Drain();
            after = progress.GetOrCreate(character);
            var actor = world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId);
            Require(after.Level == (nearThreshold ? 5 : 4) && read.Get(account, character.Id, mission)?.Status == QuestStatus.Completed
                && packets.Any(p => Id(p) == QuestPackets.ProgressMessage && U32(p, 3) == mission && U16(p, 11) == 1)
                && packets.Any(p => Id(p) == CharacterExperiencePackets.ExperienceMessage)
                && packets.Count(p => Id(p) == CharacterExperiencePackets.LevelUpMessage) == (nearThreshold ? 1 : 0),
                "Turn-in did not publish completion, XP and exactly one level notification.");
            Require(actor.Attributes?.Core is { } core && core.Level == after.Level && actor.Attributes.CanCalculateCombat
                && actor.MaxHp == core.MaxHp && actor.CurrentHp == after.CurrentHp
                && actor.Attributes.Channels["baseline.level"].Value == after.Level
                && actor.Attributes.Totals.SelectMany(t => t.Sources).Any(s => s.Source.Instance == "adventure-road/1048576/41")
                && after.StatPoints.Damage == 3 && after.AdventureRoadNodes.Contains(41u),
                "Growth lost the factory core, HP, selected passive sources or allocated points.");
            if (nearThreshold)
                Require(packets.Any(p => Id(p) == InitialStatsPackets.DerivedStatsMessage)
                    && packets.Any(p => Id(p) == PlayerSkillRegistrationPackets.ValuesMessage), "Growth omitted panel or ordinary skill updates.");
            if (mission == 3239)
                Require(inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 30295)
                    && packets.Any(p => Id(p) == QuestPackets.WindowMessage && U16(p, 2) == 1 && U32(p, 4) == 3240),
                    "Delivery lost its inventory debit or next-task offer.");
            if (mission == 3241)
            {
                Require(packets.Any(p => Id(p) == QuestPackets.WindowMessage && U16(p, 2) == 1 && U32(p, 4) == 3242),
                    "The completed conversation did not offer its equipment-reward successor.");
                await transport.Operation(1, 3242); await transport.Drain();
                Require(read.Get(account, character.Id, 3242)?.Status == QuestStatus.Active, "The offered successor was not actually accepted.");
                foreach (var id in new uint[] { 40326, 40327 })
                {
                    var dead = new SharedSceneActor(0xC0000100 + id, SceneActorKind.Biology, 1, id, npc.Position, 1, 0, 10, true);
                    var death = new SceneBiologyDeathRecord(new(1, dead.ActorId, transport.Lease.ActorId), Guid.NewGuid(), dead, TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled);
                    var credit = read.RecordOwnedDeath(account, character.Id, transport.Lease.ActorId, death);
                    Require(credit is not null && !credit.Duplicate, "Successor kill was not credited through the common owned-death entry.");
                }
                Require(read.Get(account, character.Id, 3242)?.Status == QuestStatus.Ready, "Both successor goals did not reach Ready.");
            }
            if (mission == 3242)
            {
                var reward = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 130101);
                Require(reward.Quantity == 1 && reward.AttributeQuality == default(ItemAttributeQuality)
                    && reward.QualityCombos is { } combos && combos.Slot0.ReferenceId != 0
                    && !packets.Any(p => Id(p) == RequestFailurePackets.FailureMessage),
                    "Static reward or successful delivery receipt was corrupted.");
                Require(packets.Any(p => Id(p) == QuestPackets.WindowMessage && U16(p, 2) == 1 && U32(p, 4) == 3243),
                    "The qualified transfer/Eudemon/gender successor was not offered.");
            }
            await transport.Operation(2, mission); var replay = await transport.Drain();
            Require(replay.Any(p => Id(p) == RequestFailurePackets.FailureMessage) && progress.GetOrCreate(character).Experience == after.Experience,
                "Replayed completed turn-in granted XP twice.");
            await transport.Handle(18447, new PacketWriter(18447).U32(0).Build()[2..]); await transport.Drain();
        }
        await using (var reentry = await NativeQuestSessionTests.Transport.Open(character, progress, inventory,
            map, world, new(resources), services, main, skills, weapon, adventureRoad: road))
        {
            var packets = await reentry.Enter();
            Require(packets.Any(p => Id(p) == QuestPackets.ProgressMessage && U32(p, 3) == mission && U16(p, 11) == 1)
                && progress.GetOrCreate(character).Experience == after.Experience, "Reentry lost the durable task or replayed its reward.");
        }
        directory.Complete();
        Console.WriteLine($"VERIFIED task{mission}: level4->{after.Level}, fullBag={fullBag}, cannon/road40+41/allocated points, complete wire publication, next request, replay and reconnect.");
    }

    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
