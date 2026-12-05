using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestItemTransferTests
{
    private static ClientResourceCatalog Resources() => new("work/runtime/sqlite/impact_client_18_0_1_58.db",
        PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");

    public static Task Families()
    {
        var resources = Resources(); var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        using var directory = new SqliteTestDirectory("quest-transfer-families");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("transfer-families");
        var foreign = characters.GetOrCreateLocalAccount("transfer-foreign");
        var character = characters.Create(account, 0, "任务物品整类", 4, []);
        new CharacterProgressStore(characters.DatabasePath).GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "transfer-families", [new(0, 100)], []);
        var source = catalog.GetAll().Where(d => d.Scripts[QuestPhase.Objective].Instructions.Any(QuestItemTransfers.IsTransfer)).ToArray();
        var definitions = source.ToDictionary(d => d.Id, ProjectTransfers);
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, new QuestStarterEffects(resources, inventory).ItemFactory);
        var store = new NativeQuestStore(characters.DatabasePath, id => definitions.GetValueOrDefault(id), effects,
            validateItemTransfer: catalog.ValidateItemTransfer);
        var completed = 0; var selections = 0; var blocked = new List<string>();
        foreach (var definition in definitions.Values.OrderBy(d => d.Id))
        {
            var diagnostics = store.Check(definition.Id);
            if (diagnostics.Count != 0)
            {
                var before = inventory.Get(account, character.Id);
                Require(!store.Execute(account, character.Id, definition.Id, QuestOperation.Accept).Planning.Success
                    && inventory.Get(account, character.Id).Items.SequenceEqual(before.Items), "Unqualified transfer partially accepted/granted.");
                blocked.Add($"{definition.Id}: {string.Join("; ", diagnostics.Select(d => d.Reason))}"); continue;
            }
            Require(store.Execute(account, character.Id, definition.Id, QuestOperation.Accept).Progress?.Status == QuestStatus.Active,
                $"Source{definition.Id}: transfer acceptance failed or bypassed NPC selection.");
            var instructions = definition.Scripts[QuestPhase.Objective].Instructions;
            foreach (var group in instructions.Where(i => i.Name == "ItemGiven").GroupBy(i => uint.Parse(i.Arguments[2])))
                Require(Count(group.Key) == group.Sum(i => (long)uint.Parse(i.Arguments[3])), "Acceptance did not derive every delivery grant.");
            foreach (var instruction in instructions)
            {
                var npc = uint.Parse(instruction.Arguments[0]);
                var selected = store.GetItemTransfers(account, character.Id, npc).Single(t => t.MissionId == definition.Id && t.Slot == instruction.Slot);
                Expect<InvalidDataException>(() => store.ExecuteItemTransfer(foreign, character.Id, npc, selected));
                Expect<InvalidDataException>(() => store.ExecuteItemTransfer(account, character.Id, npc + 1, selected));
                Expect<InvalidDataException>(() => store.ExecuteItemTransfer(account, character.Id, npc, selected with { ItemId = selected.ItemId + 1 }));
                var commit = store.ExecuteItemTransfer(account, character.Id, npc, selected); selections++;
                Require(commit.Inventory is not null && commit.BeforeInventory is not null && store.ReadObjectives(account, character.Id, definition.Id)[instruction.Slot] == 1,
                    "NPC transfer inventory/PMS did not commit together.");
                Expect<InvalidDataException>(() => store.ExecuteItemTransfer(account, character.Id, npc, selected));
                var current = store.ReadClientSnapshot(account, character.Id);
                var packed = NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(current));
                var key = ((ulong)definition.Id << 48) | ((ulong)selected.Kind << 32) | npc;
                Require(packed.Goals.GetValueOrDefault(key) == 1, "Current type3/4 snapshot uses wrong native NPC key/count.");
            }
            Require(store.Get(account, character.Id, definition.Id)?.Status == QuestStatus.Ready, "Same-class final transfer did not become Ready.");
            Require(store.Execute(account, character.Id, definition.Id, QuestOperation.TurnIn).Progress?.Status == QuestStatus.Completed,
                "Same-class transfer could not finish.");
            Require(!store.Execute(account, character.Id, definition.Id, QuestOperation.TurnIn).Planning.Success && inventory.Get(account, character.Id).Items.Count == 0,
                "Transfer completion duplicated rewards or retained/double-consumed a delivery item.");
            completed++;
        }
        Require(source.Count(d => d.Scripts[QuestPhase.Objective].Instructions.Any(i => i.Name == "ItemGiven")) == 50
            && source.Count(d => d.Scripts[QuestPhase.Objective].Instructions.Any(i => i.Name == "ItemGot")) == 42
            && completed >= 80 && selections >= 130, "Current transfer family identities/functional coverage changed.");
        Console.WriteLine($"VERIFIED current transfer macro family: sourceTasks={source.Length}, functionalLifecycles={completed}, NPC selections={selections}, qualified rejections={blocked.Count}. Other phases were projected out, so these are not full-task coverage counts.");
        foreach (var reason in blocked) Console.WriteLine("TRANSFER GAP " + reason);
        CapacityAndHeldItem(characters, account, inventory, definitions, effects, catalog);
        directory.Complete(); return Task.CompletedTask;

        long Count(uint item) => inventory.Get(account, character.Id).Items.Where(i => i.TemplateId == item).Sum(i => (long)i.Quantity);
    }

    private static void CapacityAndHeldItem(CharacterStore characters, long account, InventoryStore inventory,
        Dictionary<uint, QuestDefinition> definitions, QuestTransactionalEffects effects, ClientQuestCatalog catalog)
    {
        var character = characters.Create(account, 1, "领取满包回滚", 4, []);
        new CharacterProgressStore(characters.DatabasePath).GetOrCreate(character);
        inventory.EnsureInitial(account, character.Id, "transfer-full", [new(0, 1)], [new(0, 0, 10534, 1)]);
        var store = new NativeQuestStore(characters.DatabasePath, id => definitions.GetValueOrDefault(id), effects,
            validateItemTransfer: catalog.ValidateItemTransfer);
        const uint mission = 1686; // Current original quantity2 receive family.
        Require(store.Execute(account, character.Id, mission, QuestOperation.Accept).Planning.Success, "Quantity2 task acceptance failed.");
        var option = store.GetItemTransfers(account, character.Id, 11317).Single();
        Expect<InventoryOperationException>(() => store.ExecuteItemTransfer(account, character.Id, option.NpcId, option));
        Require(store.ReadObjectives(account, character.Id, mission).Count == 0
            && store.Get(account, character.Id, mission)?.Revision == 1
            && inventory.Get(account, character.Id).Items.Single().TemplateId == 10534, "Full bag committed PMS or partial item receipt.");
        inventory.Discard(account, character.Id, new(0, 0), 1);
        store.ExecuteItemTransfer(account, character.Id, option.NpcId, option);
        Require(inventory.Get(account, character.Id).Items.Single().Quantity == 2, "Quantity2 receive fell back to a sample amount.");
        inventory.Discard(account, character.Id, new(0, 0), 1);
        Require(!store.Execute(account, character.Id, mission, QuestOperation.TurnIn).Planning.Success, "Lost received item still rewarded.");
        Require(store.RefreshActive(account, character.Id).Single().Status == QuestStatus.Active
            && store.GetItemTransfers(account, character.Id, option.NpcId).Count == 0, "Lost received item reset one-shot NPC grant.");
        Expect<InvalidDataException>(() => store.ExecuteItemTransfer(account, character.Id, option.NpcId, option));
        var delivery = characters.Create(account, 2, "接取发物回滚", 4, []);
        new CharacterProgressStore(characters.DatabasePath).GetOrCreate(delivery);
        inventory.EnsureInitial(account, delivery.Id, "transfer-grant-rollback", [new(0, 1)], []);
        Expect<InventoryOperationException>(() => store.Execute(account, delivery.Id, 2110, QuestOperation.Accept));
        Require(store.Get(account, delivery.Id, 2110) is null && inventory.Get(account, delivery.Id).Items.Count == 0,
            "Multi-item delivery acceptance left the first grant or mission after a later capacity failure.");
        Console.WriteLine("VERIFIED current1686 quantity2: full-bag rollback, unchanged revision/PMS, retry, held-item loss demotion and grant replay rejection.");
    }

    private static QuestDefinition ProjectTransfers(QuestDefinition source)
    {
        var scripts = new Dictionary<QuestPhase, QuestScript>
        {
            [QuestPhase.AcceptCondition] = QuestDefinition.ParseScript("#:If_CharLevel 1 1", QuestPhase.AcceptCondition),
            [QuestPhase.AcceptAction] = QuestDefinition.ParseScript("#:", QuestPhase.AcceptAction),
            [QuestPhase.RewardAction] = QuestDefinition.ParseScript("#:", QuestPhase.RewardAction),
            [QuestPhase.Objective] = source.Scripts[QuestPhase.Objective] with
                { Instructions = source.Scripts[QuestPhase.Objective].Instructions.Where(QuestItemTransfers.IsTransfer).ToArray() }
        };
        return source with { Scripts = new ReadOnlyDictionary<QuestPhase, QuestScript>(scripts) };
    }

    public static async Task Session()
    {
        var resources = Resources(); var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources); var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        using var directory = new SqliteTestDirectory("quest-transfer-session");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-transfer-tcp");
        var character = characters.Create(account, 0, "送餐公共任务", 4, new byte[32]);
        var profiles = new CharacterProgressStore(characters.DatabasePath); var initial = profiles.GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "transfer-tcp", [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        using (var db = BusinessDatabase.Open(characters.DatabasePath)) using (var cmd = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(equipment.Rebuild(initial, inventory.Get(account, character.Id)).Profile));
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,3239,1,1);";
            cmd.Parameters.AddWithValue("$c", character.Id);
            cmd.ExecuteNonQuery();
        }
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment);
        var catalog = new ClientQuestCatalog(resources); var native = catalog.Get(3240)!;
        Require(store.Check(native.Id).Count == 0, "Current full3240 still has a backend gap: " + string.Join(';', store.Check(native.Id).Select(d => d.Reason)));
        var services = new QuestSessionServices(catalog, store, source => NativeQuestStore.CreateCurrent(characters.DatabasePath,
            resources, inventory, equipment, activeEquipment: new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem), activeAttributeSource: _ => source));
        var placements = new[] { 10206u, 10209u, 10210u, 10211u }.Select((id, index) => SceneTestData.Placement((uint)index + 1,
            new SceneBiologyDefinition(id, "Current NPC", null, "1", resources.GetByClientId("C_Biology.ini", id).Single().Fields,
                TemplateMaxHp: 10, TemplateLevel: 1), 466.198f, 437.207f)).ToArray();
        var map = new SceneMapData(2, "Current task transfer fixture", "S002", placements, [], []); var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, profiles, inventory, map, world, new(resources), services))
        {
            await transport.Enter(); await transport.Operation(9, 3240); await transport.Drain();
            await transport.Operation(1, 3240); await transport.Drain();
            Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 30294).Quantity == 3, "Current three-NPC delivery did not grant three acceptance items.");
            await Deliver(transport, native.Scripts[QuestPhase.Objective].Instructions[0], rejectRange: true);
        }
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, profiles, inventory, map, world, new(resources), services))
        {
            var entry = await transport.Enter();
            var snapshot = NativeQuestSessionTests.ReadSnapshot(entry.Last(p => U16(p, 0) == QuestPackets.SnapshotMessage));
            Require(snapshot.Goals.GetValueOrDefault((3240UL << 48) | (4UL << 32) | 10209) == 1, "NPC delivery count did not survive TCP reconnect.");
            foreach (var instruction in native.Scripts[QuestPhase.Objective].Instructions.Skip(1)) await Deliver(transport, instruction, rejectRange: false);
            Require(store.Get(account, character.Id, 3240)?.Status == QuestStatus.Ready
                && inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 30294), "Final delivery did not consume exactly three items and become Ready.");
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == native.FinishNpcId);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 3240); var packets = await transport.Drain();
            Require(store.Get(account, character.Id, 3240)?.Status == QuestStatus.Completed
                && packets.Any(p => U16(p, 0) == QuestPackets.ProgressMessage && p[2] == 0 && U32(p, 3) == 3240 && U16(p, 11) == 1)
                && packets.Any(p => U16(p, 0) == QuestPackets.WindowMessage && U16(p, 2) == 1 && U32(p, 4) == 3241),
                "Current full3240 reward/PMS completion failed.");
        }
        await ReceiveSession();
        directory.Complete(); Console.WriteLine("VERIFIED full original3240 TCP: acceptance grants, all three NPC native menu selections, shop option preservation, range refusal, one-use replay, PMS4 reentry, final Ready, recycling and XP/gold delivery. Prerequisite3239 is a fixture completion.");

        async Task Deliver(NativeQuestSessionTests.Transport transport, QuestInstruction instruction, bool rejectRange)
        {
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == uint.Parse(instruction.Arguments[0]));
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); var opened = await transport.Drain();
            var dialogue = opened.Single(p => U16(p, 0) == NpcInteractionPackets.DialogueMessage);
            Require(U16(dialogue, 6) > 1 && U32(dialogue, 8) == uint.Parse(instruction.Arguments[1]), "Dynamic NPC task menu or existing store options were lost.");
            if (rejectRange)
            {
                world.World.MovePlayer(transport.Lease, new(npc.Position.X + 30, npc.Position.Y));
                await transport.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]); await transport.Drain();
                Require(store.ReadObjectives(account, character.Id, 3240).Count == 0, "Out-of-range selection credited a delivery.");
                world.World.MovePlayer(transport.Lease, npc.Position);
                await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            }
            await transport.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]); var packets = await transport.Drain();
            Require(packets.Any(p => U16(p, 0) == QuestPackets.ProgressMessage && p[2] == 1 && U32(p, 3) == npc.BiologyId
                && U32(p, 7) == ((3240u << 16) | 4) && U16(p, 11) == 1), "Native menu selection omitted immediate PMS4 update.");
            var quantities = inventory.Get(account, character.Id).Items.Sum(i => (long)i.Quantity);
            await transport.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]); await transport.Drain();
            Require(inventory.Get(account, character.Id).Items.Sum(i => (long)i.Quantity) == quantities, "Replayed client menu consumed another item.");
        }
    }

    private static async Task ReceiveSession()
    {
        var resources = Resources(); var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources); var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        using var directory = new SqliteTestDirectory("quest-receive-session");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-receive-tcp");
        var character = characters.Create(account, 0, "领取任务物品", 4, new byte[32]);
        var profiles = new CharacterProgressStore(characters.DatabasePath); var initial = profiles.GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "receive-tcp", [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        using (var db = BusinessDatabase.Open(characters.DatabasePath)) using (var cmd = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(equipment.Rebuild(initial, inventory.Get(account, character.Id)).Profile));
            cmd.CommandText = "INSERT INTO character_quests VALUES($c,1078,1,1);";
            cmd.Parameters.AddWithValue("$c", character.Id);
            cmd.ExecuteNonQuery();
        }
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment);
        var catalog = new ClientQuestCatalog(resources); var native = catalog.Get(1079)!;
        Require(store.Check(native.Id).Count == 0, "Current full1079 has a backend gap: " + string.Join(';', store.Check(native.Id).Select(d => d.Reason)));
        var services = new QuestSessionServices(catalog, store, source => NativeQuestStore.CreateCurrent(characters.DatabasePath,
            resources, inventory, equipment, activeEquipment: new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem), activeAttributeSource: _ => source));
        var placements = new[] { 10016u, 10020u }.Select((id, index) => SceneTestData.Placement((uint)index + 1,
            new SceneBiologyDefinition(id, "Current receive NPC", null, "1", resources.GetByClientId("C_Biology.ini", id).Single().Fields,
                TemplateMaxHp: 10, TemplateLevel: 1), 466.198f, 437.207f)).ToArray();
        var map = new SceneMapData(2, "Current receive task fixture", "S002", placements, [], []); var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, profiles, inventory, map, world, new(resources), services))
        {
            await transport.Enter(); await transport.Operation(9, 1079); await transport.Drain();
            await transport.Operation(1, 1079); await transport.Drain();
            Require(inventory.Get(account, character.Id).Items.Count == 0, "NPC receive granted before choosing its action.");
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10020);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            Require(store.Get(account, character.Id, 1079)?.Status == QuestStatus.Active, "Opening NPC receive menu credited PMS prematurely.");
            await transport.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]); var packets = await transport.Drain();
            Require(inventory.Get(account, character.Id).Items.Single().TemplateId == 30044
                && packets.Any(p => U16(p, 0) == 13039 && p[2] == 1 && U32(p, 3) == 10020 && U32(p, 7) == ((1079u << 16) | 3) && U16(p, 11) == 1),
                "Current receive menu omitted grant or native PMS3.");
            var authority = world.World.CaptureNpcInteraction(transport.Lease, npc.ActorId, npc.BiologyId, true)!;
            Expect<InvalidDataException>(() => world.World.CommitNpcInteraction(authority with { Incarnation = Guid.NewGuid() }, true, () => true));
            Expect<InvalidDataException>(() => world.World.CommitNpcInteraction(authority, false, () => true));
        }
        await using (var transport = await NativeQuestSessionTests.Transport.Open(character, profiles, inventory, map, world, new(resources), services))
        {
            var packets = await transport.Enter();
            var restored = NativeQuestSessionTests.ReadSnapshot(packets.Last(p => U16(p, 0) == 18443));
            Require(restored.Goals.GetValueOrDefault((1079UL << 48) | (3UL << 32) | 10020) == 1, "Receive PMS3 vanished on reconnect.");
            var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10016);
            await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
            await transport.Operation(2, 1079); await transport.Drain();
            Require(store.Get(account, character.Id, 1079)?.Status == QuestStatus.Completed
                && inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 30044)
                && inventory.Get(account, character.Id).Items.Any(i => i.TemplateId == 12429), "Current receive did not recycle source item and reward after reconnect.");
        }
        directory.Complete(); Console.WriteLine("VERIFIED full original1079 TCP: select-only grant, native PMS3, exact incarnation/visibility refusal, reentry, held-item recycling and reward. Prerequisite1078 is a fixture completion.");
    }

    private static ushort U16(byte[] p, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
