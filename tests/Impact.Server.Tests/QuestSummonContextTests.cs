using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestSummonContextTests
{
    internal static async Task Run()
    {
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(database, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var uses = new ClientItemUseCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        VerifyAtomicSummons(effects);
        var maps = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(new(database, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        using var directory = new SqliteTestDirectory("quest-summon-context-tcp");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var locations = new CharacterLocationStore(characters.DatabasePath);
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, new(characters.DatabasePath));
        var itemUse = new ItemUseStore(characters.DatabasePath, inventory, uses.GetByClientId, uses.GetBatchByClientId, uses.Plan);
        var skills = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        Character Create(string name, params uint[] seeds)
        {
            var account = characters.GetOrCreateLocalAccount(name);
            var character = characters.Create(account, 0, name, 4, new byte[32]);
            inventory.EnsureInitial(account, character.Id, name, [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                seeds.Select((id, i) => new InitialInventoryItem(0, checked((ushort)i), id, 1)).ToArray());
            var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
            using var db = BusinessDatabase.Open(characters.DatabasePath); CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(profile)); return character;
        }
        void ActiveSeasonalFixture(Character character)
        {
            // Current8054 has If_CharLevel>=999. Preserve that acceptance gate;
            // this fixture models an already active seasonal task, never live acceptance.
            using var db = BusinessDatabase.Open(characters.DatabasePath); using var cmd = db.CreateCommand();
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,8054,3,1);";
            cmd.Parameters.AddWithValue("$c", character.Id); cmd.ExecuteNonQuery();
        }
        var main = Create("SummonQuest", 31175, 31176, 31177, 31191);
        ActiveSeasonalFixture(main);
        Require(store.Check(8054).Any(d => d.Name == "RewardBuff") && store.Check(8054).Any(d => d.Name == "AcceptInventoryItem"),
            "Current disabled seasonal task was silently qualified beyond this summon/context scope.");
        var map = maps.GetMap(3)!;
        map = map with { Biology = map.Biology.Where(b => b.BiologyClientId == 11536 || b.ClientId is 438 or 439).ToArray() };
        var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map, clock);
        locations.Save(main.AccountId, main.Id, new(3, "S003", 0, new(212, 450), Now()));
        await using (var transport = await Open(main, map, world))
        {
            await transport.Enter(); await Task.Delay(400); await transport.Drain();
            var otherCharacter = Create("BirdBystander"); ActiveSeasonalFixture(otherCharacter);
            locations.Save(otherCharacter.AccountId, otherCharacter.Id, new(3, "S003", 0, new(212, 450), Now()));
            await using var other = await Open(otherCharacter, map, world);
            await other.Enter(); await Task.Delay(400); await other.Drain();
            foreach (var placement in map.Biology.Where(b => b.ClientId is 438 or 439))
            {
                var lifecycle = world.World.Snapshot().Actors.Single(a => a.PlacementId == placement.ClientId && a.IsAlive);
                var profile = CandidateSceneGeneratorProfile.Create(placement, true,
                    CandidateSceneGeneratorLifecycle.Qualify(map).GetValueOrDefault(placement.ClientId
                        ?? throw new InvalidDataException("Missing capture placement client ID.")));
                Require(profile is { BirthPointMode: 2 } && profile.Slots.Any(p => p.Position == lifecycle.Position)
                    && lifecycle.PatrolMotion is null, "Current capturing object did not birth stationary at a mode2 source point.");
                world.World.MovePlayer(transport.Lease, lifecycle.Position);
                world.World.MovePlayer(other.Lease, lifecycle.Position);
                await Task.Delay(400); await transport.Drain(); await other.Drain();
                Require(world.World.TryDamage(transport.Lease, lifecycle.ActorId, lifecycle.CurrentHp, 1000).Change?.Death is not null,
                    "Current capture object could not produce a death.");
                clock.Advance(.6);
                await Task.Delay(600); await transport.Drain(); await other.Drain();
                Require(world.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(44585, 1, 1))
                    && !world.World.EvaluatePlayerSceneCondition(other.Lease, new ScenePlayerBuffCondition(44585, 1, 1)),
                    "Current capture event992 did not select the actual killer.");
                clock.Advance(profile!.RebornSeconds);
                await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage
                    && U16(p, 6) == placement.BiologyClientId && U32(p, 2) != lifecycle.ActorId);
                var fresh = world.World.Snapshot().Actors.Where(a => a.PlacementId == placement.ClientId && a.IsAlive).ToArray();
                Require(fresh.Length > 0 && fresh.All(a => a.ActorId != lifecycle.ActorId && profile.Slots.Any(s => s.Position == a.Position)),
                    "Mode2 capture object failed shared death/rebirth.");
            }
            world.World.MovePlayer(transport.Lease, new(212, 450));
            await Task.Delay(400); await transport.Drain();
            foreach (var itemId in new uint[] { 31175, 31176, 31177, 31191 })
                await UseAndExpire(main, itemId, map, world, clock, transport);
            Require(world.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(44586, 1, 1)),
                "Actual companion item event did not produce the seasonal goal marker.");
        }
        foreach (var (itemId, mapId) in new (uint, uint)[] { (32555, 37), (32673, 4) })
        {
            var character = Create("Summon" + itemId, itemId);
            var currentMap = maps.GetMap(mapId)!;
            // These item graphs are kept intact; only unrelated map population
            // is excluded.32673 requires actual generator720.
            currentMap = currentMap with { Biology = itemId == 32673
                ? currentMap.Biology.Where(b => b.ClientId == 720).ToArray() : [] };
            var currentClock = new Clock(); var currentWorld = ZoneSceneRuntime.CreateSharedScene(currentMap, currentClock);
            locations.Save(character.AccountId, character.Id, new(checked((ushort)mapId), currentMap.SceneKey, 0, new(100, 100), Now()));
            await using var transport = await Open(character, currentMap, currentWorld);
            await transport.Enter(); await Task.Delay(400); await transport.Drain();
            await UseAndExpire(character, itemId, currentMap, currentWorld, currentClock, transport);
        }
        // Newly qualified mode2 activation family: preserve item31373 and its
        // complete S026518..524 graph. Only the prerequisite60317 is a fixture;
        // this is not an acceptance/delivery claim for associated mission1878.
        var activator = Create("Mode2Activation", 31373, 31373, 31373);
        var activationMap = maps.GetMap(26)!;
        activationMap = activationMap with { Biology = activationMap.Biology.Where(b => b.ClientId is 115 or 116 or 117).ToArray() };
        var activationClock = new Clock(); var activationWorld = ZoneSceneRuntime.CreateSharedScene(activationMap, activationClock);
        locations.Save(activator.AccountId, activator.Id, new(26, "S026", 0, new(608, 301), Now()));
        await using (var transport = await Open(activator, activationMap, activationWorld))
        {
            await transport.Enter(); await Task.Delay(400); await transport.Drain();
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(activationWorld.World, transport.Lease, skills, out var runtime, out var sources),
                "Mode2 activation shared effect owner unavailable.");
            var self = new CombatEffectEntity(transport.Lease.ActorId, transport.Lease.Token);
            var prerequisite = runtime!.PrepareBatch([new(60317, self, self, 1, 1, 36000)], activationWorld.World.Snapshot().Elapsed);
            Require(activationWorld.World.TryCommitCombatEffectState(prerequisite, CurrentOrdinaryEffectBuffBindings.Resolve(prerequisite.Result,
                _ => sources!.GetValueOrDefault(self), "mode2 activation prerequisite fixture")), "Current activation prerequisite failed.");
            await transport.Drain();
            for (uint index = 0; index < 3; index++)
            {
                var placement = activationMap.Biology.Single(b => b.ClientId == 115 + index);
                activationWorld.World.MovePlayer(transport.Lease, new(placement.X, placement.Y));
                if (index != 0) await Task.Delay(1100); else await Task.Delay(400);
                await transport.Drain();
                var item = inventory.Get(activator.AccountId, activator.Id).Items.First(i => i.TemplateId == 31373);
                var definition = uses.LookupSelfEventItem(31373).Definition!;
                await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(0).U16(item.Slot).U32(0).U32(31373)
                    .String("").U16(0).U16(0).U16(0).Build()[2..]);
                if (definition.CastTenths != 0)
                { await transport.ReadUntil(p => Id(p) == 34132); activationClock.Advance(definition.CastTenths / 10d); }
                if (definition.Spell is { } spell)
                { await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage); activationClock.Advance(spell.PreparationTenths / 10d); }
                await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage && U16(p, 6) == placement.BiologyClientId);
                Require(activationWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(60553, 3, checked((ushort)(index + 1)))),
                    "Mode2 activation item did not progress its actual BuffCheck branches.");
                var born = activationWorld.World.Snapshot().Actors.Single(a => a.PlacementId == placement.ClientId && a.IsAlive);
                var profile = CandidateSceneGeneratorProfile.Create(placement, true,
                    CandidateSceneGeneratorLifecycle.Qualify(activationMap).GetValueOrDefault(placement.ClientId!.Value));
                Require(profile is { BirthPointMode: 2 } && profile.Slots.Any(s => s.Position == born.Position),
                    "Current inactive object activated outside mode2 source points.");
                activationClock.Advance(5); await Task.Delay(400); await transport.Drain();
                Require(!activationWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new SceneGeneratorStateCondition(placement.ClientId.Value, true)),
                    "Current delayed control failed to suspend the activated generator.");
            }
            Require(itemUse.PendingSceneEvents(activator.AccountId, activator.Id, 26).Count == 0,
                "Mode2 activation complete graph left an unfinished receipt.");
        }
        var hunter = Create("GeneratorQuest");
        var bystander = Create("GeneratorOther");
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,3289,1,1);";
            cmd.Parameters.AddWithValue("$c", hunter.Id); cmd.ExecuteNonQuery();
        }
        Require(store.Check(1105).Count == 0, "Current1105 task graph unqualified: " + string.Join(';', store.Check(1105)));
        var hunterMap = maps.GetMap(4)!;
        var mission = new ClientQuestCatalog(resources).Get(1105)!;
        hunterMap = hunterMap with { Biology = hunterMap.Biology.Where(b => b.ClientId == 48
            || b.BiologyClientId == mission.StartNpcId || b.BiologyClientId == mission.FinishNpcId).ToArray() };
        var hunterClock = new Clock(); var hunterWorld = ZoneSceneRuntime.CreateSharedScene(hunterMap, hunterClock);
        locations.Save(hunter.AccountId, hunter.Id, new(4, "S004", 0, new(880, 595), Now()));
        locations.Save(bystander.AccountId, bystander.Id, new(4, "S004", 0, new(880, 595), Now()));
        var data = new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var rewardStore = new MonsterRewardStore(characters.DatabasePath, inventory, new(new(resources), equipment,
            new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem)));
        var rewards = new MonsterRewardServices(new(resources, items.GetItem, data), rewardStore);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(hunter, progress, inventory, hunterMap, hunterWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations, monsterRewards: rewards))
        await using (var other = await Open(bystander, hunterMap, hunterWorld))
        {
            await transport.Enter(); await other.Enter(); await Task.Delay(400); await transport.Drain(); await other.Drain();
            var npc = hunterWorld.World.Snapshot().Actors.Single(a => a.BiologyId == mission.StartNpcId);
            hunterWorld.World.MovePlayer(transport.Lease, npc.Position); await Task.Delay(400); await transport.Drain();
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(1, 1105); await transport.Drain();
            Require(store.Get(hunter.AccountId, hunter.Id, 1105)?.Status == QuestStatus.Active, "Actual1105 acceptance failed.");
            var enemy = hunterWorld.World.Snapshot().Actors.Single(a => a.PlacementId == 48);
            hunterWorld.World.MovePlayer(transport.Lease, enemy.Position); await Task.Delay(400); await transport.Drain();
            Require(hunterWorld.World.TryDamage(transport.Lease, enemy.ActorId, enemy.CurrentHp, 1000).Change?.Death is not null,
                "Actual1105 generator kill failed.");
            hunterClock.Advance(.6);
            var dropGoal = mission.Scripts[QuestPhase.Objective].Instructions.First(i => i.Name == "MonsterTreasureGot");
            await transport.ReadUntil(p => Id(p) == 13039 && p[2] == 1 && U32(p, 3) == uint.Parse(dropGoal.Arguments[0]) && U16(p, 11) == 1);
            Require(inventory.Get(hunter.AccountId, hunter.Id).Items.Any(i => i.TemplateId == 30063),
                "Actual generator quest drop did not use automatic inventory delivery.");
            if (store.Get(hunter.AccountId, hunter.Id, 1105)?.Status != QuestStatus.Ready)
                await transport.ReadUntil(p => Id(p) == 13039 && U32(p, 3) == 1105 && U16(p, 11) == 4);
            Require(hunterWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(45320, 3, 1)),
                "Actual generator140 BuffCheck branch did not produce the task marker.");
            Require(!hunterWorld.World.EvaluatePlayerSceneCondition(other.Lease, new ScenePlayerBuffCondition(45320, 1, 1))
                && itemUse.PendingSceneEvents(bystander.AccountId, bystander.Id, 4).Count == 0,
                "Actual generator player graph selected a nearby non-killer.");
            hunterClock.Advance(2.1); // Existing native fade/reentry window for the NPC left behind.
            var finish = hunterWorld.World.Snapshot().Actors.Single(a => a.BiologyId == mission.FinishNpcId);
            Require(hunterWorld.World.MovePlayer(transport.Lease, finish.Position), "Cannot approach actual task finisher: "
                + hunterWorld.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId));
            await Task.Delay(600); await transport.Drain();
            await transport.Handle(27827, new PacketWriter(27827).U32(finish.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 1105); await transport.Drain();
            Require(store.Get(hunter.AccountId, hunter.Id, 1105)?.Status == QuestStatus.Completed
                && hunterWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new ScenePlayerBuffCondition(45320, 3, 0)),
                "Actual1105 delivery did not reward and atomically recycle the generated marker.");
        }
        directory.Complete();
        Console.WriteLine("VERIFIED six current1070 item TCP births/expiry; S003438/439 mode2 birth/death/event992/exact killer44585/rebirth; current31373 full TCP graph518..524, three mode2 activations, BuffCheck60553 and delayed suspend; current1105 acceptance, death140/BuffCheck45320,pickup,Ready,delivery/recycling. Seasonal8054 fixture retains acceptance/reward blockers; predecessor3289 and activation60317 fixtures only, no1878 acceptance/delivery claim.");

        Task<NativeQuestSessionTests.Transport> Open(Character character, SceneMapData currentMap, ZoneSceneDefinition currentWorld)
            => NativeQuestSessionTests.Transport.Open(character, progress, inventory, currentMap, currentWorld, new(resources), services,
                itemUse: itemUse, targetSkills: skills, locationStore: locations);
        async Task UseAndExpire(Character character, uint itemId, SceneMapData currentMap, ZoneSceneDefinition currentWorld,
            Clock currentClock, NativeQuestSessionTests.Transport transport)
        {
            var definition = uses.LookupSelfEventItem(itemId).Definition ?? throw new InvalidDataException(uses.LookupSelfEventItem(itemId).Diagnostic);
            var commands = definition.EffectIds.SelectMany(id => effects.Programs.Get(id).Program!.Once.OfType<CandidateEffectSummonCommand>()).ToArray();
            Require(commands.Length > 0, "Current item lost its real summon command.");
            var item = inventory.Get(character.AccountId, character.Id).Items.Single(i => i.TemplateId == itemId);
            var before = currentWorld.World.Snapshot().Actors.Select(a => a.ActorId).ToHashSet();
            await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(0).U16(item.Slot).U32(0).U32(itemId)
                .String("").U16(0).U16(0).U16(0).Build()[2..]);
            if (definition.CastTenths != 0)
            { await transport.ReadUntil(p => Id(p) == 34132); currentClock.Advance(definition.CastTenths / 10d); }
            if (definition.Spell is { } spell)
            { await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage); currentClock.Advance(spell.PreparationTenths / 10d); }
            var wire = await transport.ReadUntil(p => Id(p) == SceneEntityPackets.SpawnMessage
                && commands.Any(c => U16(p, 6) == c.Definition.ClientId));
            await Task.Delay(400); wire = wire.Concat(await transport.Drain()).ToArray();
            var births = currentWorld.World.Snapshot().Actors.Where(a => !before.Contains(a.ActorId)
                && commands.Any(c => c.Definition.ClientId == a.BiologyId)).ToArray();
            Require(births.Length == commands.Sum(c => c.Count) && births.All(a => a.Position == new ScenePoint(100, 100)
                || a.Position == new ScenePoint(212, 450)) && births.All(a => a.CurrentHp == commands.Single(c => c.Definition.ClientId == a.BiologyId).Definition.TemplateMaxHp),
                "Actual item summon lost current count/position/templateHP.");
            Require(wire.Count(p => Id(p) == SceneEntityPackets.SpawnMessage && births.Any(a => U32(p, 2) == a.ActorId)) == births.Length,
                "Actual item spawned without one native appearance per incarnation.");
            Require(itemUse.PendingSceneEvents(character.AccountId, character.Id, currentMap.MapClientId).Count == 0,
                "Summon companion event graph did not execute.");
            currentClock.Advance(commands.Max(c => c.LifetimeTenths) / 10d + .01); currentWorld.World.Snapshot();
            await transport.ReadUntil(p => Id(p) == 63709 && births.Any(a => U32(p, 2) == a.ActorId));
            currentClock.Advance(.6);
            await transport.ReadUntil(p => Id(p) == SceneEntityPackets.RemoveMessage && births.Any(a => U32(p, 2) == a.ActorId));
            Require(currentWorld.World.Snapshot().Actors.All(a => !births.Any(b => b.ActorId == a.ActorId)), "Expired summons leaked live actors.");
            var deaths = currentWorld.World.ReadBiologyDeaths().Where(d => births.Any(b => b.ActorId == d.Death.ActorId)).ToArray();
            Require(deaths.Length == births.Length && deaths.All(d => d.IsToolRemoval && d.KillerLease is null && d.RewardOwnerCharacterId is null),
                "Summon expiry fabricated a rewardable player kill.");
        }
    }

    private static void VerifyAtomicSummons(CurrentSkillEffectCatalog effects)
    {
        foreach (var id in new uint[] { 44590, 44591, 44592, 44634, 88655, 71820, 71580 })
        {
            var original = effects.Programs.Get(id).Program!;
            Require(original.Gaps.Count == 0, "Current summon effect unqualified: " + string.Join(';', original.Gaps));
            var commands = original.Once.OfType<CandidateEffectSummonCommand>().ToArray();
            // Isolated macro participant/atomicity proof, separate from the full item TCP cases.
            var isolated = original with { Once = commands, Conditions = [] };
            var clock = new Clock(); var scene = ZoneSceneRuntime.CreateSharedScene(new(3, "SummonFixture", "S003", [], [], []), clock);
            var a = scene.World.RegisterPlayer(1, 1, new(100, 100), 100, 100);
            var b = scene.World.RegisterPlayer(2, 2, new(150, 150), 100, 100);
            var caster = new CombatEffectEntity(a.ActorId, a.Token); var target = new CombatEffectEntity(b.ActorId, b.Token);
            var runtime = new CandidateCombatEffectRuntime(_ => new(isolated, null), (_, _, _) => null, _ => 1);
            Require(scene.World.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([
                new(caster, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty),
                new(target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Summon runtime binding failed.");
            var failed = runtime.PrepareBatch([new(id, caster, target, 1, 1, -1)], TimeSpan.Zero);
            try { scene.World.TryCommitCombatEffectState(failed, persist: () => throw new IOException("rollback fixture")); }
            catch (IOException) { }
            Require(scene.World.Snapshot().Actors.All(x => x.Kind == SceneActorKind.Player) && scene.AppearanceByPlacement.Count == 0,
                "Failed durable effect transaction published a summoned actor or appearance.");
            var proposal = runtime.PrepareBatch([new(id, caster, target, 1, 1, -1)], TimeSpan.Zero);
            Require(scene.World.TryCommitCombatEffectState(proposal), "Atomic current summon commit failed.");
            var born = scene.World.Snapshot().Actors.Where(x => x.Kind == SceneActorKind.Biology).ToArray();
            Require(born.Length == commands.Sum(c => c.Count) && born.All(x => x.Position == (commands[0].AtCaster ? new(100, 100) : new ScenePoint(150, 150))), "Summon participant selector ignored.");
            Require(!scene.World.TryCommitCombatEffectState(proposal) && scene.World.Snapshot().Actors.Count(x => x.Kind == SceneActorKind.Biology) == born.Length,
                "Repeated committed effect proposal spawned twice.");
            var stale = runtime.PrepareBatch([new(id, caster, target, 1, 1, -1)], TimeSpan.Zero);
            scene.World.UnregisterPlayer(b);
            scene.World.RegisterPlayer(2, 2, new(150, 150), 100, 100);
            Require(!scene.World.TryCommitCombatEffectState(stale), "Summon rebound a stale target incarnation.");
        }
    }
    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private static ushort Id(byte[] packet) => U16(packet, 0);
    private static ushort U16(byte[] packet, int at) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(at));
    private static uint U32(byte[] packet, int at) => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(at));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public void Advance(double seconds) => Interlocked.Add(ref now, TimeSpan.FromSeconds(seconds).Ticks);
    }
}
