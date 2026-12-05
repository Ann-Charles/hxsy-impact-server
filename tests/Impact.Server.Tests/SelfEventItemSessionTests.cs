using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SelfEventItemSessionTests
{
    public static async Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"), resources);
        var uses = new ClientItemUseCatalog(resources);
        Require(uses.Plan(30300, ItemUseRequestKind.Normal).SelfEvent is { CastTenths: 15 },
            "Canonical painkiller not qualified: " + uses.Plan(30300, ItemUseRequestKind.Normal).Diagnostic);
        Require(!uses.Plan(30300, ItemUseRequestKind.Batch).Supported, "Batch request bypassed the single cast owner.");
        var family = uses.ReadUseInventory().Where(i => i.ItemType == 57 && i.TargetMode == 2
            && i.Effects.Any(e => e.MacroKinds.Contains(1076u))).ToArray();
        var qualified = family.Where(i => uses.LookupSelfEventItem(i.ItemId).Definition is not null).Select(i => i.ItemId).ToArray();
        Console.WriteLine($"SELF EVENT FAMILY {qualified.Length}/{family.Length}: {string.Join(',', qualified)}");
        var scenes = new ClientQuestSceneEventCatalog(resources);
        var maps = new ClientSceneCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var readyItems = new List<uint>();
        var scanMaps = new Dictionary<uint, SceneMapData>();
        foreach (var id in qualified)
        {
            var definition = uses.LookupSelfEventItem(id).Definition!;
            var ready = true;
            foreach (var root in definition.Events)
            {
                var graph = scenes.GetForMap(root.MapId, root.EventId).Graph!;
                if (!scanMaps.TryGetValue(root.MapId, out var scanMap))
                    scanMaps.Add(root.MapId, scanMap = maps.GetMap(root.MapId)
                        ?? throw new InvalidDataException($"Missing current map{root.MapId}."));
                var candidateScene = ZoneSceneRuntime.CreateSharedScene(scanMap);
                var lease = candidateScene.World.RegisterPlayer(1, 1, new(0, 0), 100, 100);
                ready &= candidateScene.World.PreparePlayerSceneEvents(lease, graph.InitialEventStates, graph.Events.Values);
            }
            if (ready) readyItems.Add(id);
        }
        Console.WriteLine($"SELF EVENT GENERATOR FAMILY {readyItems.Count}/{family.Length}: {string.Join(',', readyItems)}");
        Require(readyItems.SequenceEqual(new uint[] { 30181, 30300, 30570, 31128, 31175, 31176, 31177, 31191, 31373,
            31466, 31467, 32555, 32673, 32917, 32982, 36180 }),
            "Generator lifecycle gate changed; review whole death/leave-battle graphs before updating this inventory.");
        Require(uses.LookupSelfEventItem(30181).Definition?.Spell is { SkillId: 62053, PreparationTenths: 19 },
            "Canonical preparation-only spell shell was not mapped.");
        foreach (var candidate in family.Where(i => i.Effects.All(e => e.MacroKinds.All(m => m == 1076))).Take(35))
            Console.WriteLine($"SELF EVENT GAP {candidate.ItemId}: {uses.LookupSelfEventItem(candidate.ItemId).Diagnostic}");
        Require(CandidatePlayerMovement.Speed(8, 1) == 8.08f && CandidatePlayerMovement.Speed(8, -100) == 4
            && CandidatePlayerMovement.Speed(8, 10000) == 80, "Candidate movement rate/clamps changed.");
        await VerifyDispatch(resources, items, uses);
    }

    // Keep the static capability inventory's strict historical gate in Run.
    // Event delivery has its own scoped entry, without weakening that inventory.
    internal static async Task EventDispatch()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256,
            resources.PackageIndexSha256), resources);
        var uses = new ClientItemUseCatalog(resources);
        Require(uses.Plan(30300, ItemUseRequestKind.Normal).SelfEvent is { CastTenths: 15 }, "Canonical medicine must remain qualified.");
        await VerifyDispatch(resources, items, uses);
    }

    private static async Task VerifyDispatch(ClientResourceCatalog resources, ClientItemCatalog items, ClientItemUseCatalog uses)
    {
        var maps = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        using var directory = new SqliteTestDirectory("self-event-item");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("self-event-item");
        var character = characters.Create(account, 0, "止痛药剂事件", 4, new byte[32]);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "self-event-item", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var write = db.CreateCommand())
        {
            // Fixture only supplies the completed predecessor. Task3237 and its
            // real item/effects/event scripts are unchanged current resources.
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(profile));
            write.CommandText = "INSERT INTO character_quests VALUES($c,3236,1,3);";

            write.Parameters.AddWithValue("$c", character.Id); write.ExecuteNonQuery();
        }
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        Require(store.Check(3237).Count == 0, "Canonical village doctor goal remains blocked.");
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, new(characters.DatabasePath));
        var map = new ClientSceneCatalog(resources.DatabasePath, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388").GetMap(2)!;
        map = map with { Biology = map.Biology.Where(b => b.BiologyClientId == 10215 || b.ClientId == 10).ToArray() };
        var clock = new Clock(); var world = ZoneSceneRuntime.CreateSharedScene(map, clock);
        ItemUseSpellPreparation? injectedSpell = null;
        var itemUse = new ItemUseStore(characters.DatabasePath, inventory, uses.GetByClientId, uses.GetBatchByClientId,
            (id, kind) =>
            {
                var plan = uses.Plan(id, kind);
                return injectedSpell is null || plan.SelfEvent is null ? plan
                    : plan with { SelfEvent = plan.SelfEvent with { Spell = injectedSpell } };
            });
        var skills = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world,
            new(resources), services, itemUse: itemUse, targetSkills: skills))
        {
            await transport.Enter(); await transport.Operation(9, 3237); await transport.Drain();
            await transport.Operation(1, 3237); await transport.Drain();
            Require(store.Get(account, character.Id, 3237)?.Status == QuestStatus.Active, "Doctor task did not accept.");
            var medicine = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 30300);
            async Task<IReadOnlyList<byte[]>> Use()
            {
                await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(medicine.Slot).U16(0)
                    .U32(0).U32(30300).String("").U16(0).U16(0).U16(0).Build()[2..]);
                return await transport.Drain();
            }
            var started = await Use();
            Require(started.Any(p => Id(p) == 34132 && U32(p, 10) == 15)
                && inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId), "Cast start consumed the item or omitted native timer.");
            world.World.MovePlayer(transport.Lease, new(467, 437));
            await transport.ReadUntil(p => Id(p) == 50777);
            Require(itemUse.PendingSceneEvents(account, character.Id, 2).Count == 0
                && inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId), "Interrupted cast consumed or queued an effect.");
            // Mechanism fixture: keep the real medicine graph but attach each
            // current preparation carrier. This is not a playthrough claim for
            // the carriers' original (still generator-blocked) item graphs.
            foreach (var shell in new[] { new ItemUseSpellPreparation(62053, 19), new ItemUseSpellPreparation(62054, 35) })
            {
                injectedSpell = shell;
                await Use(); clock.Advance(1.5);
                var preparing = await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage);
                var packet = preparing.Last(p => Id(p) == SkillCastPackets.StartMessage);
                Require(U16(packet, 2) == shell.SkillId && U32(packet, 4) == shell.PreparationTenths
                    && inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId),
                    "Item preparation omitted its current timer or consumed before the spell phase.");
                clock.Advance((shell.PreparationTenths - 1) / 10d); await Task.Delay(300);
                Require(itemUse.PendingSceneEvents(account, character.Id, 2).Count == 0,
                    "Spell shell queued an event before its deadline.");
                var actor = world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId);
                world.World.MovePlayer(transport.Lease, actor.Position with { X = actor.Position.X + 1 });
                await transport.ReadUntil(p => Id(p) == 63186);
                Require(inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId),
                    "Interrupted spell shell consumed the item.");
            }
            injectedSpell = null;
            await Use();
            var duplicate = await Use(); Require(!duplicate.Any(p => Id(p) == 34132), "Repeated click opened a second cast.");
            clock.Advance(1);
            await Task.Delay(300);
            Require(inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId), "Cast completed before 1.5 seconds.");
            clock.Advance(0.5);
            var ready = await transport.ReadUntil(p => Id(p) == 13039 && U32(p, 3) == 3237 && U16(p, 11) == 4);
            Require(!inventory.Get(account, character.Id).Items.Any(i => i.InstanceId == medicine.InstanceId)
                && world.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(45134u) == 1
                && world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).MovementSpeed > profile.DerivedField64 / 100f,
                "Completed cast failed real consumption, Buff objective or movement contribution.");
            Require(ready.Any(p => Id(p) == 50777), "Completed cast did not clear native casting state.");
            clock.Advance(2);
            await transport.ReadUntil(p => Id(p) == BuffPackets.RemoveMessage && U32(p, 6) == 45132);
            Require(itemUse.PendingSceneEvents(account, character.Id, 2).Count == 0
                && world.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(45414u) == 1,
                "Delayed event omitted replacement control or left an unfinished receipt.");
            clock.Advance(2); await Task.Delay(300); await transport.Drain();
            Require(itemUse.ReadSceneBuffs(account, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .Any(b => b.EffectId == 45134 && b.DurationTenths <= 360000), "Finite scene Buff checkpoint missing.");
        }
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world,
            new(resources), services, itemUse: itemUse, targetSkills: skills))
        {
            await transport.Enter();
            if (world.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(45134u) == 0)
                await transport.ReadUntil(p => Id(p) == 13039 && U32(p, 3) == 3237 && U16(p, 11) == 4);
            Require(world.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(45134u) == 1
                && !inventory.Get(account, character.Id).Items.Any(i => i.TemplateId == 30300),
                "Reconnect lost a consumed item's actual movement Buff or granted another item.");
            // Short control's UTC duration can outlive the accelerated test clock.
            clock.Advance(3); await Task.Delay(300); await transport.Drain();
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10215);
            world.World.MovePlayer(transport.Lease, npc.Position);
            await Task.Delay(600); await transport.Drain(); // interest publication after moving into NPC range
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 3237); await transport.Drain();
            Require(store.Get(account, character.Id, 3237)?.Status == QuestStatus.Completed
                && world.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(45134u) == 0
                && world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).MovementSpeed == profile.DerivedField64 / 100f,
                "Doctor delivery did not recycle its movement Buff and complete the task.");
            Require(!itemUse.ReadSceneBuffs(account, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Any(b => b.EffectId == 45134),
                "Delivery left a persisted Buff that would resurrect on reconnect.");
            var definitions = new ClientCombatEffectCatalog(resources);
            var programs = new ClientCombatEffectProgramCatalog(definitions, new(resources));
            var movement = definitions.ReadAll().Where(r => r.Definition is { } d && d.Macros.Count == 1
                && d.Macros[0].Kind == 2051 && d.EffectId != 45134 && programs.Get(d.EffectId).Program is { Gaps.Count: 0 })
                .Select(r => r.Definition!).ToArray();
            Console.WriteLine($"SAME CLASS pure qualified movement effects: {movement.Length}");
            Require(movement.Length > 1, "No other qualified movement effects in current resources.");
            Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(world.World, transport.Lease, skills,
                out var runtime, out var sources), "Same-class effect owner is unavailable.");
            var self = new CombatEffectEntity(transport.Lease.ActorId, transport.Lease.Token);
            foreach (var definition in movement.Take(2))
            {
                var proposal = runtime!.PrepareBatch([new(definition.EffectId, self, self, 1, 1, 10)], world.World.Snapshot().Elapsed);
                var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, _ => sources!.GetValueOrDefault(self), "same-class current movement verification");
                Require(world.World.TryCommitCombatEffectState(proposal, bindings), $"Same-class movement {definition.EffectId} failed.");
                var expected = CandidatePlayerMovement.Speed(profile.DerivedField64 / 100f, (float)definition.Macros[0].Command!.Parameters[0]);
                Require(world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).MovementSpeed == expected,
                    $"Same-class movement {definition.EffectId} failed its common attribute projection.");
                clock.Advance(1);
                Require(world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).MovementSpeed == profile.DerivedField64 / 100f,
                    "Same-class expiry failed to roll back speed.");
                Console.WriteLine($"VERIFIED SAME CLASS movement {definition.EffectId}: common apply and expiry.");
            }
        }
        // A second canonical item exercises the registered (one-hour) branch,
        // rather than the doctor's direct-only parent effect.
        var longCharacter = characters.Create(account, 1, "限时道具生命周期", 4, new byte[32]);
        inventory.EnsureInitial(account, longCharacter.Id, "self-item-duration", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 31128, 1)]);
        var longProfile = equipment.Rebuild(progress.GetOrCreate(longCharacter), inventory.Get(account, longCharacter.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var write = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, longCharacter.Id, CharacterCurrencyStore.SerializeProfile(longProfile));
        }
        var longMap = maps.GetMap(21)! with { Biology = [] };
        var locations = new CharacterLocationStore(characters.DatabasePath);
        locations.Save(account, longCharacter.Id, new(21, "S021", 0, new(100, 100), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var longClock = new Clock(); var longWorld = ZoneSceneRuntime.CreateSharedScene(longMap, longClock);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(longCharacter, progress, inventory, longMap, longWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await transport.Enter();
            await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(0).U16(0).U32(0).U32(31128).String("").U16(0).U16(0).U16(0).Build()[2..]);
            await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage);
            longClock.Advance(1.8); await Task.Delay(300);
            Require(inventory.Get(account, longCharacter.Id).Items.Any(i => i.TemplateId == 31128), "Preparation consumed before deadline.");
            longClock.Advance(0.1);
            var notifications = await transport.ReadUntil(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 60133);
            if (!notifications.Any(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 47721))
                await transport.ReadUntil(p => Id(p) == BuffPackets.AddMessage && U32(p, 6) == 47721);
            Require(!inventory.Get(account, longCharacter.Id).Items.Any(i => i.TemplateId == 31128), "Registered item was not consumed.");
            Require(itemUse.ReadSceneBuffs(account, longCharacter.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .Any(b => b.EffectId == 60133 && b.RestoreWithoutOnce && b.DurationTenths > 35900), "Registered effect missing durable deadline.");
        }
        int EventCount()
        {
            using var db = BusinessDatabase.Open(characters.DatabasePath); using var read = db.CreateCommand();
            read.CommandText = "SELECT count(*) FROM character_item_scene_events WHERE character_id=$c AND event_id=605;";
            read.Parameters.AddWithValue("$c", longCharacter.Id); return Convert.ToInt32(read.ExecuteScalar());
        }
        var eventCount = EventCount();
        await using (var transport = await NativeQuestSessionTests.Transport.Open(longCharacter, progress, inventory, longMap, longWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await transport.Enter(); await Task.Delay(500); await transport.Drain();
            Require(longWorld.World.CaptureCommittedPlayerEnchants(transport.Lease).Stacks.GetValueOrDefault(60133u) == 1
                && EventCount() == eventCount, "Restore lost the item effect or replayed its Once event.");
            longClock.Advance(3601);
            await transport.ReadUntil(p => Id(p) == BuffPackets.RemoveMessage && U32(p, 6) == 60133);
            await Task.Delay(300);
            Require(!itemUse.ReadSceneBuffs(account, longCharacter.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Any(b => b.EffectId == 60133),
                "Expired item effect would resurrect from the checkpoint.");
            Require(longWorld.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).MovementSpeed == longProfile.DerivedField64 / 100f,
                "Registered item expiry retained its movement contribution.");
        }
        Console.WriteLine("VERIFIED current31128: preparation, actual60133/605/47721, atomic consumption, reconnect without Once replay, expiry and checkpoint removal.");
        var generatorCharacter = characters.Create(account, 2, "生成器事件闭环", 4, new byte[32]);
        inventory.EnsureInitial(account, generatorCharacter.Id, "self-item-generator", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 30181, 1)]);
        var generatorProfile = equipment.Rebuild(progress.GetOrCreate(generatorCharacter), inventory.Get(account, generatorCharacter.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var write = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, generatorCharacter.Id, CharacterCurrencyStore.SerializeProfile(generatorProfile));
        }
        var generatorMap = maps.GetMap(8)!;
        generatorMap = generatorMap with { Biology = generatorMap.Biology.Where(b => b.ClientId == 263).ToArray() };
        locations.Save(account, generatorCharacter.Id, new(8, "S008", 0, new(452, 444), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var generatorClock = new Clock(); var generatorWorld = ZoneSceneRuntime.CreateSharedScene(generatorMap, generatorClock);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(generatorCharacter, progress, inventory, generatorMap, generatorWorld,
            new(resources), services, itemUse: itemUse, targetSkills: skills, locationStore: locations))
        {
            await transport.Enter();
            await transport.Handle(21783, new PacketWriter(21783).U16(0).U16(0).U16(0).U32(0).U32(30181).String("").U16(0).U16(0).U16(0).Build()[2..]);
            await transport.ReadUntil(p => Id(p) == SkillCastPackets.StartMessage);
            generatorClock.Advance(1.9);
            await transport.ReadUntil(p => Id(p) == 63186); await Task.Delay(400); await transport.Drain();
            Require(!generatorWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new SceneEventStateCondition(106, true)),
                "Real item did not suspend its root while awaiting the generator.");
            generatorClock.Advance(3); await Task.Delay(400); await transport.Drain();
            var monster = generatorWorld.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
            // Current mode4 birth route is invulnerable until its one-way walk ends.
            generatorClock.Advance(10); await Task.Delay(300); await transport.Drain();
            monster = generatorWorld.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
            generatorWorld.World.MovePlayer(transport.Lease, monster.Position);
            var killed = generatorWorld.World.TryDamage(transport.Lease, monster.ActorId, monster.MaxHp, 1000);
            Require(killed.Accepted, "Generated monster could not die: " + killed.Error);
            generatorClock.Advance(1); await Task.Delay(500); await transport.Drain();
            Require(generatorWorld.World.EvaluatePlayerSceneCondition(transport.Lease, new SceneEventStateCondition(106, true))
                && !generatorWorld.World.ReadGeneratorStates()[263].Enabled,
                "Death169 did not travel through the player producer and restore106/suspend263.");
            generatorClock.Advance(4); await Task.Delay(400); await transport.Drain();
            Require(itemUse.PendingSceneEvents(account, generatorCharacter.Id, 8).Count == 0,
                "Generator death left an undelivered event receipt.");
            Console.WriteLine("VERIFIED current30181: preparation,106/167 spawn263, real death169, producer delivery and event106 reopening.");
        }
        directory.Complete();
        Console.WriteLine("VERIFIED current3237: acceptance, current30300 cast, interruption, repeat click, consumption, full event1/12, real2051, Ready and recycle/turn-in.");
    }
    private static ushort Id(byte[] p) => U16(p, 0);
    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public void Advance(double seconds) => Interlocked.Add(ref now, TimeSpan.FromSeconds(seconds).Ticks);
    }
}
