using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestNpcAutoDialogueTests
{
    internal static Task Run()
    {
        const string absent = "work/tmp/quest-npc-auto-dialogue-20261016/absent.db";
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(absent, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var npcs = new ClientNpcInteractionCatalog(resources);
        var business = new GameQuestBusiness(new(catalog, store, _ => store), npcs, inventory);
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var profile = new CharacterExperienceStore(new(resources), equipment)
            .PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 60).Durable;
        var character = new Character(191, 161, 0, "对白复现", 4, new byte[32]);
        long instance = 100;

        // Original full task, with its three actual NPCs and derived delivery item.
        var delivery = catalog.Get(3240)!;
        Require(store.Check(delivery.Id).Count == 0, "Canonical 3240 fixture is unsupported.");
        var state = State([delivery]);
        foreach (var instruction in delivery.Scripts[QuestPhase.Objective].Instructions.Where(QuestItemTransfers.IsTransfer))
        {
            var transfer = QuestItemTransfers.From(delivery, instruction, state.Quests.Progress[delivery.Id].Revision);
            var before = state;
            var result = Interact(state, transfer.NpcId);
            Require(result.Result.NextSession.Menu is null && result.Quests!.Objectives[new(delivery.Id, transfer.Slot)] == 1,
                "Opening a unique task NPC still requires a menu selection.");
            Dialogue(result, transfer);
            Require(Count(before, transfer.ItemId) - Count(Adopt(state, result), transfer.ItemId) == transfer.Quantity
                && before.Quests.Objectives.GetValueOrDefault(new(delivery.Id, transfer.Slot)) == 0,
                "Delivery consumed the wrong quantity or mutated its source before common completion.");
            Require(result.Result.Frames.Any(frame => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 1
                && U32(frame, 3) == transfer.NpcId && U32(frame, 7) == ((delivery.Id << 16) | 4) && U16(frame, 11) == 1),
                "Automatic delivery omitted native tracker PMS4 notification.");
            state = Adopt(state, result);
            var repeat = Interact(state, transfer.NpcId);
            Require(repeat.Inventory.Items.SequenceEqual(state.Inventory.Items)
                && repeat.Quests!.Progress[delivery.Id].Revision == state.Quests.Progress[delivery.Id].Revision,
                "Repeated NPC interaction consumed another item.");
            var ordinary = npcs.GetDialogue(transfer.NpcId)!;
            Require(repeat.Result.NextSession.Menu?.Definition.Options.SequenceEqual(ordinary.Options) == true,
                "Completed task step did not restore the NPC's ordinary options.");
            if (ordinary.Options.Select((option, index) => (option, index)).FirstOrDefault(value => value.option.Kind == NpcDialogueActionKind.Shop)
                is { option: not null } shop)
            {
                var selected = Select(Adopt(state, repeat), repeat.Result.NextSession, transfer.NpcId, (ushort)shop.index);
                Require(selected.Result.Frames.Any(frame => Id(frame) == NpcInteractionPackets.EnterShopMessage),
                    "Task dialogue stole the normal shop capability.");
            }
        }
        Require(state.Quests.Progress[delivery.Id].Status == QuestStatus.Ready && Count(state, 30294) == 0,
            "All three original deliveries did not become Ready with exactly three items consumed.");

        var receive = catalog.Get(1079)!;
        Require(store.Check(receive.Id).Count == 0, "Canonical 1079 fixture is unsupported.");
        var receiveState = State([receive]);
        var receipt = store.GetItemTransfersMemory(receiveState, 10020).Single();
        var received = Interact(receiveState, receipt.NpcId);
        Dialogue(received, receipt);
        Require(Count(Adopt(receiveState, received), receipt.ItemId) - Count(receiveState, receipt.ItemId) == receipt.Quantity
            && received.Quests!.Objectives[new(receipt.MissionId, receipt.Slot)] == 1,
            "The public ItemGot family did not grant and credit together.");
        Require(received.Result.Frames.Any(frame => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 1
            && U32(frame, 3) == receipt.NpcId && U32(frame, 7) == ((receipt.MissionId << 16) | 3) && U16(frame, 11) == 1),
            "Automatic receipt omitted native tracker PMS3 notification.");
        var receivedState = Adopt(receiveState, received);
        var repeatedReceipt = Interact(receivedState, receipt.NpcId);
        Require(repeatedReceipt.Inventory.Items.SequenceEqual(receivedState.Inventory.Items)
            && repeatedReceipt.Quests!.Progress[receipt.MissionId].Revision == receivedState.Quests.Progress[receipt.MissionId].Revision,
            "Repeated NPC interaction granted the receipt again.");
        var full = receiveState with { Inventory = new([new(0, 1), new(1, 32, InventoryContainerKind.Equipment)],
            [new(999, character.Id, 0, 0, 10534, 1)]) };
        Expect<InventoryOperationException>(() => Interact(full, receipt.NpcId));
        Require(full.Quests.Objectives.Count == 0 && full.Inventory.Items.Single().TemplateId == 10534,
            "Full-bag automatic receipt left a partial mutation.");
        Expect<InvalidDataException>(() => Interact(receiveState, receipt.NpcId, valid: false));

        // Two real supported tasks competing at one NPC must remain a labelled choice.
        var competing = catalog.GetAll().Where(definition => definition.Scripts[QuestPhase.Objective].Instructions.Any(QuestItemTransfers.IsTransfer))
            .Where(definition => store.Check(definition.Id).Count == 0)
            .SelectMany(definition => definition.Scripts[QuestPhase.Objective].Instructions.Where(QuestItemTransfers.IsTransfer)
                .Select(instruction => QuestItemTransfers.From(definition, instruction, 1)))
            .GroupBy(transfer => transfer.NpcId).First(group => group.Select(value => value.MissionId).Distinct().Count() > 1
                && npcs.GetDialogue(group.Key) is not null).DistinctBy(value => value.MissionId).Take(2).ToArray();
        var choices = State(competing.Select(transfer => catalog.Get(transfer.MissionId)!).ToArray());
        var offered = Interact(choices, competing[0].NpcId);
        Require(offered.Quests!.Objectives.Count == 0 && offered.Inventory.Items.SequenceEqual(choices.Inventory.Items),
            "Ambiguous NPC interaction arbitrarily executed a task.");
        var menu = offered.Result.NextSession.Menu!;
        var wire = offered.Result.Frames.Single(frame => Id(frame) == NpcInteractionPackets.DialogueMessage);
        var reader = new PacketReader(wire[2..]); _ = reader.U32(); var optionCount = reader.U16();
        Require(optionCount == menu.Definition.Options.Count, "Ambiguous menu count changed.");
        foreach (var option in menu.Definition.Options)
        {
            Require(reader.U32() == option.MenuDialogueId && reader.String() == option.MenuText && reader.U16() == 0,
                "Current native custom-label token/text layout differs.");
            if (option.QuestTransfer is { } task)
                Require(option.MenuDialogueId == uint.MaxValue && option.MenuText == catalog.Get(task.MissionId)!.Name
                    && !option.MenuText.Contains("#br#"), "Rich dialogue markup is still used as a task menu label.");
        }
        _ = reader.Byte(); _ = reader.U32(); reader.End();
        var chosen = menu.Definition.Options[0].QuestTransfer!;
        var committed = Select(Adopt(choices, offered), offered.Result.NextSession, chosen.NpcId, 0);
        Dialogue(committed, chosen);
        Require(committed.Quests!.Objectives[new(chosen.MissionId, chosen.Slot)] == 1
            && committed.Quests.Objectives.Keys.All(key => key.MissionId == chosen.MissionId),
            "An explicit ambiguous choice credited another task.");
        Expect<InvalidDataException>(() => Select(Adopt(Adopt(choices, offered), committed), offered.Result.NextSession, chosen.NpcId, 0));
        Require(!File.Exists(absent), "NPC task routing opened business storage.");
        Console.WriteLine($"COMPETING current NPC={competing[0].NpcId}; missions={string.Join(',', competing.Select(value => value.MissionId))}");
        Console.WriteLine("VERIFIED modern Game C27827: original 3240 three deliveries, 1079 ItemGot, direct rich-body S19722, immediate PMS3/4, ordinary shop recovery, duplicate/authority/full-bag guards and real competing-task labels/selection. No PG or runtime server changes.");
        return Task.CompletedTask;

        CharacterAssetSnapshot State(QuestDefinition[] definitions)
        {
            var grants = definitions.SelectMany(definition => definition.Scripts[QuestPhase.Objective].Instructions
                .Where(instruction => instruction.Name == "ItemGiven").Select(instruction => QuestItemTransfers.From(definition, instruction, 1)))
                .GroupBy(transfer => transfer.ItemId).Select((group, slot) => new InventoryItem(++instance, character.Id, 0,
                    (ushort)slot, group.Key, group.Sum(transfer => transfer.Quantity))).ToArray();
            return new(bag with { Items = grants }, profile, 1, 0, 0)
            { Quests = CharacterQuestAssetState.Empty with { Progress = definitions.ToDictionary(definition => definition.Id,
                definition => new QuestProgress(definition.Id, QuestStatus.Active, 1)) } };
        }
        GameQuestSceneFacts Facts(CharacterAssetSnapshot source, uint npc, bool valid = true)
        {
            var actor = new SharedSceneActor(npc + 100000, SceneActorKind.Biology, 1, npc, new(1, 1), 1, 10, 10, false);
            return new(Guid.NewGuid(), 191, profile.CurrentHp, profile.MaxHp, source.Profile.Level, 0,
                SceneKnownEnchantState.KnownEmpty, actor, valid ? new(new(191, Guid.NewGuid()), new("2"), actor.ActorId, npc, Guid.NewGuid()) : null);
        }
        CharacterAssetMutation<GameQuestBusinessResult> Interact(CharacterAssetSnapshot source, uint npc, bool valid = true)
        {
            var facts = Facts(source, npc, valid);
            return business.Plan(Context(source), character, new(), NpcInteractionPackets.InteractMessage,
                new(new PacketWriter(27827).U32(facts.TalkingTarget!.ActorId).Build()[2..]), facts);
        }
        CharacterAssetMutation<GameQuestBusinessResult> Select(CharacterAssetSnapshot source, GameQuestBusinessSession session, uint npc, ushort index)
            => business.Plan(Context(source), character, session, NpcInteractionPackets.SelectMessage,
                new(new PacketWriter(58997).U16(index).Build()[2..]), Facts(source, npc) with { Npc = session.Menu!.Authority });
    }

    private static void Dialogue(CharacterAssetMutation<GameQuestBusinessResult> result, QuestItemTransfer transfer)
    {
        var frames = result.Result.Frames;
        var dialogue = frames.Single(frame => Id(frame) == NpcInteractionPackets.DialogueMessage);
        Require(U32(dialogue, 2) == transfer.DialogueId && U16(dialogue, 6) == 0 && dialogue[8] == 0 && U32(dialogue, 9) == transfer.NpcId,
            "Task body is still a raw menu label or the native close packet.");
        var inventoryIndex = Array.FindIndex(frames, frame => Id(frame) is InventoryPackets.SlotUpdateMessage or InventoryPackets.RemoveItemMessage);
        Require(inventoryIndex >= 0 && inventoryIndex < Array.FindIndex(frames, frame => Id(frame) == QuestPackets.ProgressMessage)
            && frames.All(frame => Id(frame) != QuestPackets.SnapshotMessage), "Inventory/trace order changed or the whole trace was replaced.");
    }
    private static CharacterAssetSnapshot Adopt(CharacterAssetSnapshot before, CharacterAssetMutation<GameQuestBusinessResult> result)
        => before with { Inventory = result.Inventory, Profile = result.Profile, Quests = result.Quests ?? before.Quests };
    private static CharacterAssetMutationContext Context(CharacterAssetSnapshot state)
        => new(state, () => state.Inventory.Items.Select(item => item.InstanceId).DefaultIfEmpty().Max() + 1,
            () => throw new InvalidOperationException("Unexpected cold storage."), _ => false, _ => false);
    private static long Count(CharacterAssetSnapshot source, uint item) => source.Inventory.Items.Where(value => value.TemplateId == item).Sum(value => (long)value.Quantity);
    private static ushort Id(byte[] frame) => U16(frame, 0);
    private static ushort U16(byte[] frame, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(offset));
    private static uint U32(byte[] frame, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(offset));
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }
}
