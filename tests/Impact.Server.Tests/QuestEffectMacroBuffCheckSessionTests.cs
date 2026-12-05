using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestEffectMacroBuffCheckSessionTests
{
    public static async Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var maps = new ClientSceneCatalog(reference, resources.GameSha256, resources.PackageIndexSha256);
        var uses = new ClientItemUseCatalog(resources);
        using var directory = new SqliteTestDirectory("quest-macros-buffcheck-tcp");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-macros-buffcheck");
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var locations = new CharacterLocationStore(characters.DatabasePath);
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, new(characters.DatabasePath));
        var itemUse = new ItemUseStore(characters.DatabasePath, inventory, uses.GetByClientId, uses.GetBatchByClientId, uses.Plan);
        var skills = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        Character Create(int slot, string name, IReadOnlyList<InitialInventoryItem> seeds)
        {
            var character = characters.Create(account, slot, name, 4, new byte[32]);
            inventory.EnsureInitial(account, character.Id, name, [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], seeds);
            var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
            using var db = BusinessDatabase.Open(characters.DatabasePath); CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(profile)); return character;
        }
        var markerCharacter = Create(0, "BuffCheckTCP", [new(0, 0, 32982, 1), new(0, 1, 32982, 1), new(0, 2, 32982, 1)]);
        var markerMap = maps.GetMap(43)! with { Biology = [] };
        locations.Save(account, markerCharacter.Id, new(43, "S043", 0, new(100, 100), Now()));
        var markerClock = new Clock(); var markerWorld = ZoneSceneRuntime.CreateSharedScene(markerMap, markerClock);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(markerCharacter, progress, inventory, markerMap, markerWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await transport.Enter(); await Task.Delay(400); await transport.Drain();
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(markerWorld.World, transport.Lease, skills, out var runtime, out var sources),
                "Marker common effect runtime unavailable.");
            var self = new CombatEffectEntity(transport.Lease.ActorId, transport.Lease.Token);
            async Task Use()
            {
                var item = inventory.Get(account, markerCharacter.Id).Items.First(i => i.TemplateId == 32982);
                await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(item.Slot).U16(0).U32(0).U32(32982)
                    .String("").U16(0).U16(0).U16(0).Build()[2..]);
            }
            await Use(); var rejected = await transport.Drain();
            Require(rejected.Any(p => Id(p) == 17962)
                && inventory.Get(account, markerCharacter.Id).Items.Count(i => i.TemplateId == 32982) == 3, "False BuffCheck consumed an item.");
            for (uint index = 0; index < 3; index++)
            {
                // Current prerequisite markers are explicitly supplied by the
                // fixture. Actual item32982, event422/423 and effects are intact.
                var proposal = runtime!.PrepareBatch([new(111962 + index, self, self, 1, 1, 36000)], markerWorld.World.Snapshot().Elapsed);
                Require(markerWorld.World.TryCommitCombatEffectState(proposal, CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                    _ => sources!.GetValueOrDefault(self), "current BuffCheck marker prerequisite fixture")), "Prerequisite marker failed.");
                if (index != 0) await Task.Delay(1100); // current real-time item cooldown
                await Use(); await transport.ReadUntil(p => Id(p) == 34132);
                markerClock.Advance(1);
                await transport.ReadUntil(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 111966 + index);
                Require(markerWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(111966 + index, 3, 1)),
                    "Actual BuffCheck branch lost its committed marker.");
                if (index != 2)
                {
                    markerClock.Advance(1); await Task.Delay(350); await transport.Drain();
                    Require(!markerWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(111969, 1, 1)),
                        "Incomplete marker set completed event423.");
                    Require(markerWorld.World.TryCommitCombatEffectState(runtime.PrepareRemoval(self, [111962 + index])), "Prerequisite removal failed.");
                }
            }
            markerClock.Advance(1);
            await transport.ReadUntil(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 111969);
            var known = markerWorld.World.CaptureCommittedPlayerEnchants(transport.Lease);
            Require(known.Stacks.GetValueOrDefault(111969u) == 1 && new uint[] { 111966, 111967, 111968 }.All(id => !known.Stacks.ContainsKey(id)),
                "Actual aggregate BuffCheck failed common GiveBuff/DeleteBuff cleanup.");
            Require(itemUse.PendingSceneEvents(account, markerCharacter.Id, 43).Count == 0, "Completed marker event kept a pending receipt.");
        }
        await using (var reentry = await NativeQuestSessionTests.Transport.Open(markerCharacter, progress, inventory, markerMap, markerWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await reentry.Enter(); await Task.Delay(400); await reentry.Drain();
            Require(markerWorld.World.EvaluatePlayerSceneCondition(reentry.Lease, new ScenePlayerBuffCondition(111969, 3, 1)), "Marker reconnect lost its deadline/state.");
            markerClock.Advance(3601); await reentry.ReadUntil(p => Id(p) == BuffPackets.RemoveMessage && U32(p, 6) == 111969);
            Require(markerWorld.World.EvaluatePlayerSceneCondition(reentry.Lease, new ScenePlayerBuffCondition(111969, 3, 0)), "Expired marker still matched BuffCheck.");
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(markerWorld.World, reentry.Lease, skills, out var runtime, out var sources),
                "Stack marker runtime unavailable.");
            var self = new CombatEffectEntity(reentry.Lease.ActorId, reentry.Lease.Token);
            for (var count = 1; count <= 3; count++)
            {
                var elapsed = markerWorld.World.Snapshot().Elapsed;
                var proposal = runtime!.PrepareBatch([new(60115, self, self, 1, 1, 100) { PersistSelfEffect = true }], elapsed);
                Require(markerWorld.World.TryCommitCombatEffectState(proposal, CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                    _ => sources!.GetValueOrDefault(self), "current stack marker fixture"),
                    () => itemUse.SaveSceneEffectTransitions(account, markerCharacter.Id, reentry.Lease.ActorId, proposal.Result, elapsed, Now())),
                    "Stack marker failed common atomic persistence/publication.");
                Require(markerWorld.World.EvaluatePlayerSceneCondition(reentry.Lease, new ScenePlayerBuffCondition(60115, 3, (ushort)count))
                    && itemUse.ReadSceneBuffs(account, markerCharacter.Id, Now()).Single(b => b.EffectId == 60115).Stack == count,
                    "Accepted marker stacks were replaced by requested stack1 in persistence.");
            }
        }
        await using (var reentry = await NativeQuestSessionTests.Transport.Open(markerCharacter, progress, inventory, markerMap, markerWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await reentry.Enter(); await Task.Delay(400); await reentry.Drain();
            Require(markerWorld.World.EvaluatePlayerSceneCondition(reentry.Lease, new ScenePlayerBuffCondition(60115, 3, 3)), "Stack3 marker restore reverted to1.");
            markerClock.Advance(11); await reentry.ReadUntil(p => Id(p) == BuffPackets.RemoveMessage && U32(p, 6) == 60115);
            Require(markerWorld.World.EvaluatePlayerSceneCondition(reentry.Lease, new ScenePlayerBuffCondition(60115, 3, 0)), "Stack marker expiry retained its condition.");
        }
        Console.WriteLine("VERIFIED current32982/422/423: false rejection, three actual branches, aggregate marker, cleanup, reconnect and expiry; prerequisites supplied by fixture.");
        var questCharacter = Create(1, "MarkerQuestTCP", []);
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,2726,1,3);";
            cmd.Parameters.AddWithValue("$c", questCharacter.Id); cmd.ExecuteNonQuery();
        }
        Require(store.Check(2727).Count == 0, "Canonical2727 marker goal unqualified: " + string.Join(';', store.Check(2727)));
        var questMap = maps.GetMap(37)!;
        questMap = questMap with { Biology = questMap.Biology.Where(b => b.BiologyClientId == 13707).ToArray() };
        locations.Save(account, questCharacter.Id, new(37, "S037", 0, new(100, 100), Now()));
        var questClock = new Clock(); var questWorld = ZoneSceneRuntime.CreateSharedScene(questMap, questClock);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(questCharacter, progress, inventory, questMap, questWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await transport.Enter(); await transport.Operation(9, 2727); await transport.Drain();
            await transport.Operation(1, 2727); await transport.Drain();
            Require(store.Get(account, questCharacter.Id, 2727)?.Status == QuestStatus.Active, "Current2727 did not accept.");
            var item = inventory.Get(account, questCharacter.Id).Items.Single(i => i.TemplateId == 36180);
            await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(item.Slot).U16(0).U32(0).U32(36180)
                .String("").U16(0).U16(0).U16(0).Build()[2..]);
            await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage);
            questClock.Advance(uses.LookupSelfEventItem(36180).Definition!.Spell!.PreparationTenths / 10d);
            await transport.ReadUntil(p => Id(p) == 21882);
            questClock.Advance(3);
            await transport.ReadUntil(p => Id(p) == 13039 && U32(p, 3) == 2727 && U16(p, 11) == 4);
            Require(questWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(10385, 3, 1)), "Current task marker was not actually produced.");
            var npc = questWorld.World.Snapshot().Actors.Single(a => a.BiologyId == 13707);
            questWorld.World.MovePlayer(transport.Lease, npc.Position); await Task.Delay(500); await transport.Drain();
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 2727); await transport.Drain();
            Require(store.Get(account, questCharacter.Id, 2727)?.Status == QuestStatus.Completed
                && questWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(10385, 3, 0))
                && !itemUse.ReadSceneBuffs(account, questCharacter.Id, Now()).Any(b => b.EffectId == 10385),
                "Current task delivery did not atomically reward/recycle its marker.");
        }
        Console.WriteLine("VERIFIED current2727/36180: accept, actual item preparation,520/521,10385,Ready, NPC delivery and durable marker recycling; completed predecessor fixture only.");
        directory.Complete();
    }
    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int at) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(at));
    private static uint U32(byte[] p, int at) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(at));
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public void Advance(double seconds) => Interlocked.Add(ref now, TimeSpan.FromSeconds(seconds).Ticks);
    }
}
