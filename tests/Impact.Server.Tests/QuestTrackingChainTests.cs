using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestTrackingChainTests
{
    internal static async Task Run()
    {
        var slots = new QuestTrackingSlot[] { new(49950, 1), new(49951, 2), new(123456, 3), new(789, 4) };
        var packet = Update(slots);
        Require(MapGameBusinessMessages.Contains(QuestTrackingPackets.UpdateMessage)
            && MapBusinessSourcePolicy.IsAssetObservation(packet), "Tracking preferences still freeze or bypass the typed Game route.");
        Require(QuestTrackingPackets.ReadUpdate(new(packet[2..])).SequenceEqual(slots), "C63028 pairing or count width differs.");
        Reject(new PacketWriter(QuestTrackingPackets.UpdateMessage).U32(11).Build());
        Reject(Update([new(1, 1), new(1, 1)]));
        Reject(Update([new(0, 1)]));
        Reject(Update([new(1, 5)]));
        Reject(packet.Concat(new byte[] { 0 }).ToArray());
        VerifyQuickItemOrder();

        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("quest-tracking-chain");
        using var scope = fixture.Enter();
        var target = fixture.Target;
        var account = fixture.CreateAccount("tracking");
        var character = fixture.CreateCharacter(account, 0, "任务追踪");
        new CharacterProgressStore(target).GetOrCreate(character);
        new InventoryStore(target, _ => null).EnsureInitial(account, character.Id, "quest-tracking-repro", [new(0, 8)], []);
        var assets = target.EnableAssets(new(SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 30000));
        var session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        assets.Mutate(account, character.Id, context => new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true)
        { Quests = context.State.Quests with { Progress = new Dictionary<uint, QuestProgress>
            { [49950] = new(49950, QuestStatus.Active, 1) } } });
        var before = await assets.ReadAsync(account, character.Id);
        assets.Mutate(account, character.Id, context => GameQuestTrackingBusiness.Plan(context, new(packet[2..])));
        var accepted = await assets.ReadAsync(account, character.Id);
        Require(accepted.LocalSequence == before.LocalSequence + 1 && accepted.Profile.QuestTrackingSlots!.SequenceEqual(slots)
            && MapAssetProjection.Profile(accepted.Profile).QuestTrackingSlots is null,
            "Tracking did not enter the unique Game asset sequence or leaked to Map combat authority.");
        assets.Mutate(account, character.Id, context => GameQuestTrackingBusiness.Plan(context, new(packet[2..])));
        Require((await assets.ReadAsync(account, character.Id)).LocalSequence == accepted.LocalSequence,
            "Identical preference unnecessarily scheduled another save.");
        await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
        session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        var reloaded = await assets.ReadAsync(account, character.Id);
        Require(reloaded.Profile.QuestTrackingSlots!.SequenceEqual(slots), "Actual PG reload lost tracing choices.");
        var transported = ArchiveDomainJson.Decode<CharacterInitialProfile>(ArchiveDomainJson.Encode(reloaded.Profile));
        Require(transported.QuestTrackingSlots!.SequenceEqual(slots), "Archive domain transport lost tracing choices.");
        var snapshot = new QuestClientSnapshot(reloaded.Quests.Progress.Values.ToArray(), [], [])
            { TrackingSlots = QuestTracking.Project(transported.QuestTrackingSlots, reloaded.Quests.Progress.Values.ToArray(), []) };
        Require(NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(snapshot)).Tracking.SequenceEqual(slots),
            "Reentry S18443 F did not restore the saved tracking slots.");
        var reconciled = QuestTracking.Project(slots, [new(49950, QuestStatus.Completed, 2), new(49951, QuestStatus.Active, 1)], []);
        Require(reconciled.SequenceEqual(new QuestTrackingSlot[] { new(49951, 1), slots[2], slots[3] }),
            "Completion or acceptance erased unrelated slots or retained the completed mission.");

        assets.Mutate(account, character.Id, context => GameQuestTrackingBusiness.Plan(context, new(Update([])[2..])));
        await assets.FlushAsync(character.Id); await assets.DetachAsync(character.Id, session);
        session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        var cleared = await assets.ReadAsync(account, character.Id);
        Require(cleared.Profile.QuestTrackingSlots is { Count: 0 }
            && QuestTracking.Project(cleared.Profile.QuestTrackingSlots, cleared.Quests.Progress.Values.ToArray(), []).Count == 0
            && QuestTracking.Project(null, cleared.Quests.Progress.Values.ToArray(), []).Single() == new QuestTrackingSlot(49950, 1),
            "Explicitly hiding all tasks was confused with a legacy profile without preferences.");
        await assets.DetachAsync(character.Id, session);
    }

    private static void VerifyQuickItemOrder()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientQuestCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore("work/tmp/quest-tracking-chain-20261016/absent.db", items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var business = new GameQuestBusiness(new(catalog, store, _ => store), new(resources), inventory);
        var bag = new InventorySnapshot([new(0, 8), new(1, 32, InventoryContainerKind.Equipment)], []);
        var profile = new CharacterExperienceStore(new(resources), equipment)
            .PreviewSetLevel(CharacterInitialProfile.Create(4), bag, 2).Durable;
        var before = new CharacterAssetSnapshot(bag, profile, 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
            { [3234] = new(3234, QuestStatus.Completed, 3) } } };
        var source = new CharacterAssetMutationContext(before, () => 1, () => throw new InvalidOperationException(), _ => false, _ => false);
        var request = new PacketWriter(QuestPackets.OperationMessage).U16(1).U32(3235).U32(uint.MaxValue).Build();
        var planned = business.Plan(source, new(7201, 1, 0, "Quick tool", 4, new byte[32]), new(new(3235, 1, 0, 0)),
            QuestPackets.OperationMessage, new(request[2..]), new(Guid.NewGuid(), 7201, before.Profile.CurrentHp,
                before.Profile.MaxHp, 2, 0, SceneKnownEnchantState.KnownEmpty, null, null));
        Require(planned.Inventory.Items.Single().TemplateId == 30297, "Canonical task-tool acceptance did not grant its actual definition.");
        var frames = planned.Result.Frames;
        var inventoryIndex = Array.FindIndex(frames, frame => Id(frame) == InventoryPackets.SlotUpdateMessage);
        var questIndex = Array.FindIndex(frames, frame => Id(frame) == QuestPackets.ProgressMessage);
        Require(inventoryIndex >= 0 && inventoryIndex < questIndex && frames.All(frame => Id(frame) != QuestPackets.SnapshotMessage),
            "Accepted trace entry still reads an empty client bag before its quest tool arrives.");
    }

    private static byte[] Update(IReadOnlyList<QuestTrackingSlot> slots)
    {
        var packet = new PacketWriter(QuestTrackingPackets.UpdateMessage).U32((uint)slots.Count);
        foreach (var slot in slots) packet.U32(slot.Id).Byte(slot.Kind);
        return packet.Build();
    }
    private static ushort Id(byte[] frame) => BinaryPrimitives.ReadUInt16LittleEndian(frame);
    private static void Reject(byte[] packet)
    {
        try { _ = QuestTrackingPackets.ReadUpdate(new(packet[2..])); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid tracking request was accepted.");
    }
    private static void Require(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }
}
