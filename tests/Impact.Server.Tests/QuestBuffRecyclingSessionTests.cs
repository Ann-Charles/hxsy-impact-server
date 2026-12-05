using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestBuffRecyclingSessionTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        using var directory = new SqliteTestDirectory("quest-buff-recycling-tcp");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("buff-recycling-tcp");
        var character = characters.Create(account, 0, "Buff回收TCP", 4, new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath); var profile = progress.GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "buff-recycling-tcp", [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(equipment.Rebuild(profile, inventory.Get(account, character.Id)).Profile));
        }
        var catalog = new ClientQuestCatalog(resources);
        // This isolated transport fixture replaces its scripts explicitly; it
        // proves the common host path, not the original current3227 lifecycle.
        var fields = resources.GetByClientId("C_Mission.ini", 3227).Single().Fields.ToArray();
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
        fields[15] = "#:CheckBuff 1 43713 1 0 0 0 0 1"; fields[19] = "#:RewardGold 1 7";
        var fixture = QuestDefinition.Parse(fields);
        QuestDefinition? Resolve(uint id) => id == fixture.Id ? fixture : catalog.Get(id);
        NativeQuestStore Store() => new(characters.DatabasePath, Resolve, QuestTransactionalEffects.ForInventoryRewards(inventory),
            validateObservedBuff: new ClientQuestBuffCatalog(resources).Validate);
        var store = Store(); var services = new QuestSessionServices(catalog, store, _ => Store());
        var npcRow = resources.GetByClientId("C_Biology.ini", fixture.FinishNpcId).Single();
        var npcDefinition = new SceneBiologyDefinition(fixture.FinishNpcId, "Fixture turn-in NPC", null, "1", npcRow.Fields,
            TemplateMaxHp: 10, TemplateLevel: 1);
        var map = new SceneMapData(2, "Buff recycle TCP fixture", "S002", [SceneTestData.Placement(1, npcDefinition, 466.198f, 437.207f)], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world, new(resources), services))
        {
            await transport.Enter(); await transport.Operation(9); await transport.Drain();
            await transport.Operation(1); await transport.Drain();
            Require(store.Get(account, character.Id, fixture.Id)?.Status == QuestStatus.Active, "Buff TCP task was not accepted.");
            var owner = new CombatEffectEntity(transport.Lease.ActorId, transport.Lease.Token);
            var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
            var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0,
                (_, _, _, _) => new(true, true, "qualified TCP fixture control"));
            runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
            var proposal = runtime.PrepareBatch([new(43713, owner, owner, 1, 1, 300)], world.World.Snapshot().Elapsed);
            Require(world.World.TryCommitCombatEffectState(proposal, CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                _ => checked((uint)character.Id), "Current fixture self owner")), "TCP Buff producer failed.");
            var ready = await transport.ReadUntil(p => Id(p) == 13039 && U32(p, 3) == fixture.Id && U16(p, 11) == 4);
            if (!ready.Any(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 43713))
                await transport.ReadUntil(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 43713);
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == fixture.FinishNpcId);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2); var delivered = await transport.Drain();
            Require(store.Get(account, character.Id, fixture.Id)?.Status == QuestStatus.Completed
                && runtime.Snapshot(owner).Count == 0 && new CharacterCurrencyStore(characters.DatabasePath).GetBalance(account, character.Id, 1) == 7
                && delivered.Any(p => Id(p) == BuffPackets.RemoveMessage && U32(p, 6) == 43713),
                "TCP delivery did not commit reward and publish the common native Buff removal.");
            await transport.Operation(2); var replay = await transport.Drain();
            Require(replay.Any(p => Id(p) == RequestFailurePackets.FailureMessage)
                && new CharacterCurrencyStore(characters.DatabasePath).GetBalance(account, character.Id, 1) == 7,
                "Replayed task window duplicated a Buff reward.");
        }
        await using (var reentry = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world, new(resources), services))
        {
            var entry = await reentry.Enter();
            Require(store.Get(account, character.Id, fixture.Id)?.Status == QuestStatus.Completed
                && !entry.Any(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 43713), "Reentry resurrected a recycled Buff.");
        }
        directory.Complete();
        Console.WriteLine("VERIFIED isolated Buff recycling TCP: authoritative add, tick Ready, NPC turn-in, reward + common native removal, replay rejection and reentry; original3227 scripts are not claimed here.");
    }
    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
