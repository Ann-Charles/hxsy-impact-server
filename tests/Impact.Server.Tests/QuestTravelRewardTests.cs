using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestTravelRewardTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        using var directory = new SqliteTestDirectory("quest-travel-reward");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-travel");
        var character = characters.Create(account, 0, "传送任务回归", 1 << 20, new byte[32]);
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "travel", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment),
            new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)], [new(1, 5, 110196, 1), new(0, 0, 110217, 1)]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var experience = new CharacterExperienceStore(new(resources), equipment, adapter);
        using (var db = BusinessDatabase.Open(path))
        using (var tx = db.BeginTransaction())
        {
            var profile = experience.SetLevelInTransaction(db, tx, character.Id, 7);
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(profile), tx);
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,3242,1,2);";
            cmd.Parameters.AddWithValue("$c", character.Id);
            cmd.ExecuteNonQuery(); tx.Commit();
        }
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment, starterEffects: starter);
        var transferInstructions = new ClientQuestCatalog(resources).GetAll()
            .SelectMany(m => m.Scripts[QuestPhase.AcceptAction].Instructions.Where(i => i.Name == "AcceptTPA")
                .Select(i => (Mission: m.Id, Instruction: i))).ToArray();
        var qualifiedTransfers = transferInstructions.Count(p => p.Instruction.Arguments.Count == 2
            && SceneTransferStore.Validate(starter.SceneEvents, QuestNativeRules.U(p.Instruction.Arguments[0]),
                QuestNativeRules.U(p.Instruction.Arguments[1])) is null);
        Require(transferInstructions.Length > 1 && qualifiedTransfers > 1, "Transport capability was limited to one mission.");
        Console.WriteLine($"AcceptTPA resource family: destinations {qualifiedTransfers}/{transferInstructions.Length}; scene gameplay prerequisites remain independent.");
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, new(path));
        var sceneCatalog = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var registry = new LocalSceneRegistry(2, sceneCatalog.GetMap, _ => null);
        var locations = new CharacterLocationStore(path); var transfers = new SceneTransferStore(path);
        var main = new ClientMainWeaponCatalog(resources, adapter); var skills = new ClientSkillCatalog(resources);
        var weapon = new PlayerWeaponResourceStore(path, main);
        var use = new ItemUseStore(path, inventory, _ => null);
        var targets = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        foreach (var id in new uint[] { 3243, 3244, 3245, 3246 })
            Require(store.Check(id).Count == 0, $"Successor{id} blocked: {string.Join(';', store.Check(id))}");
        Require(starter.SceneEvents.Transports.Get(622, 21).Destination is { EntryEventId: 0 },
            "normal_area editor row was mistaken for a scene event identity.");
        var gates = starter.SceneEvents.Gateways.Get(622);
        Require(gates.Gateways.Any(g => g.EventId == 1) && gates.Gateways.Any(g => g.EventId == 101), "Current scene entry/return gates unresolved.");
        Require(starter.SceneEvents.GetForMap(622, 1).Graph is not null && starter.SceneEvents.GetForMap(622, 101).Graph is not null,
            "Actual instance entry/exit event closure blocked.");
        async Task<NativeQuestSessionTests.Transport> Open(LocalSceneWorld world, Character? current = null,
            LocalSceneRegistry? selectedRegistry = null) =>
            await NativeQuestSessionTests.Transport.Open(current ?? character, progress, inventory, world.Map!, world.Definition,
                new(resources), services, main, skills, weapon, itemUse: use, targetSkills: targets,
                locationStore: locations, sceneRegistry: selectedRegistry ?? registry);
        var original = registry.Get(2);
        // A genuinely unavailable destination still rejects before changing the
        // task/checkpoint. Unrelated future callbacks no longer reject entry.
        var unavailable = new LocalSceneRegistry(2, id => id == 622 ? null : sceneCatalog.GetMap(id), _ => null);
        await using (var transport = await Open(original, selectedRegistry: unavailable))
        {
            await transport.Enter(); await transport.Operation(9, 3243); var offer = await transport.Drain();
            Require(offer.Any(p => Id(p) == ChannelTextPackets.Message)
                && !offer.Any(p => Id(p) == QuestPackets.WindowMessage), "An unavailable destination was offered without its admission diagnosis.");
            await transport.Operation(1, 3243); var rejected = await transport.Drain();
            Require(rejected.Any(p => Id(p) == RequestFailurePackets.FailureMessage)
                && store.Get(account, character.Id, 3243) is null && transfers.Pending(account, character.Id) is null,
                "An unavailable destination accepted a task/checkpoint before admission.");
        }
        // The persistence/transport subset is tested independently of the still
        // blocked scene boss lifecycle. Never report this fixture as a playable3243.
        try { store.ExecuteWithReceipt(account, character.Id, 3243, QuestOperation.Accept,
            _ => throw new InvalidDataException("rollback fixture")); }
        catch (InvalidDataException e) when (e.Message == "rollback fixture") { }
        Require(store.Get(account, character.Id, 3243) is null && transfers.Pending(account, character.Id) is null,
            "Task/checkpoint/outbox rollback was split.");
        var accepted = store.ExecuteWithReceipt(account, character.Id, 3243, QuestOperation.Accept);
        Require(accepted.Commit.Planning.Success && transfers.Pending(account, character.Id) is { MapId: 622 } receipt
            && receipt.InstanceId == character.Id, "Canonical acceptance effects did not persist the qualified transport subset.");
        var saved = locations.Get(account, character.Id)!;
        Require(saved.MapClientId == 622 && saved.InstanceId == character.Id, "Old scene disposal overwrote transfer.");
        var instance = registry.Select(saved);
        Require(!ReferenceEquals(instance.Definition.World, registry.Get(622, character.Id + 1).Definition.World), "Mission instances share event/monster state.");
        await using (var transport = await Open(instance))
        {
            await transport.Enter();
            var syntheticBoss = new SharedSceneActor(0xC0000100, SceneActorKind.Biology, 1, 41165, new(33, 89), 7, 0, 10, true);
            var death = new SceneBiologyDeathRecord(new(1, syntheticBoss.ActorId, transport.Lease.ActorId), Guid.NewGuid(),
                syntheticBoss, TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled);
            var credited = store.RecordOwnedDeath(account, character.Id, transport.Lease.ActorId, death);
            Require(credited is not null && !credited.Duplicate && store.Get(account, character.Id, 3243)?.Status == QuestStatus.Ready,
                "Owned-death fixture did not reach Ready through the common objective entry.");
            var exit = gates.Gateways.Single(g => g.EventId == 101);
            instance.Definition.World.MovePlayer(transport.Lease, exit.Center);
            await transport.TransferRequested.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Require(locations.Get(account, character.Id) is { MapClientId: 2, InstanceId: 0 }, "Return gate did not commit public-map checkpoint.");
        await using (var transport = await Open(original))
        {
            await transport.Enter();
            var npc = original.Definition.World.Snapshot().Actors.Single(a => a.BiologyId == 10221);
            original.Definition.World.MovePlayer(transport.Lease, npc.Position);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 3243); var packets = await transport.Drain();
            Require(store.Get(account, character.Id, 3243)?.Status == QuestStatus.Completed
                && progress.GetOrCreate(character).EudemonStage == 0
                && packets.Any(p => Id(p) == 57191 && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == 1045),
                "Turn-in omitted persistent/current-native source stage publication.");
            await transport.ReadUntil(p => Id(p) == InventoryPackets.SlotUpdateMessage);
            Require(inventory.Get(account, character.Id).Items.Any(i => i.TemplateId == 110217 && i.ContainerId != 0),
                "Body event did not equip the owned template through common inventory move.");
            await transport.Operation(9, 3244); var next = await transport.Drain();
            Require(next.Any(p => Id(p) == QuestPackets.WindowMessage), "Stage0 blocked next task window.");
            await transport.Operation(1, 3244); var nextAccepted = await transport.Drain();
            Require(store.Get(account, character.Id, 3244)?.Status == QuestStatus.Active
                && !nextAccepted.Any(p => Id(p) == RequestFailurePackets.FailureMessage), "Stage0 blocked actual successor acceptance.");
        }
        await using (var reentry = await Open(original)) await reentry.Enter();
        // All current body families execute the same real event38; no sex/ID special case.
        var graph = starter.SceneEvents.GetForMap(2, 38).Graph!;
        for (uint body = 0; body < 4; body++)
        {
            var bytes = new byte[32]; BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(24), (ulong)body << 36);
            Require(CharacterBodyType.Read(bytes) == body, "Current appearance body decode drifted.");
            var applied = 0;
            SceneEventExecutor.Execute(graph.Events[38], new("S002", ClientQuestSceneEventCatalog.Capabilities,
                c => c is ScenePlayerEventCondition pc && (pc.Macro == "Event_If_Gender"
                    ? CharacterBodyType.TryEventSelector(pc.First, out var expected) && expected == body : pc.First == 27),
                a => { if (a is ScenePlayerEquipOwned) applied++; return true; }));
            Require(applied == 1, "Gender event matched zero/multiple current body branches.");
        }
        var equipped = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 110217);
        var again = inventory.EquipOwnedTemplates(account, character.Id, [110217, 110218]);
        Require(again.Items.Single(i => i.TemplateId == 110217).InstanceId == equipped.InstanceId
            && again.Items.All(i => i.TemplateId != 110218), "Replay changed owned equipment or created a missing item.");
        var transition = SessionExitPackets.WorldMapTransition(1, (uint)character.Id, 622);
        Require(transition.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(transition.AsSpan(10)) == 1,
            "Automatic transition lost current client +42 branch.");
        Console.WriteLine("Travel/reward: unavailable destination rejected before mutation; transaction/rollback, private622 admission, actual gateway101 return, isolated ready3243 turn-in/stage0/body equip/next window/reentry and four body branches verified.");
        directory.Complete();
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
