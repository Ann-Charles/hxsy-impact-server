using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestCardCloseRegressionTests
{
    internal static async Task Run()
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("quest-card-close");
        using var scope = fixture.Enter();
        var target = fixture.Target;
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var account = fixture.CreateAccount("quest-card-close");
        var character = fixture.CreateCharacter(account, 0, "quest-card-close");
        var inventory = new InventoryStore(target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "quest-card-close", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var progress = new CharacterProgressStore(target);
        var initial = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = BusinessDatabase.Open(target)) CharacterProfileTestSupport.Write(db, character.Id, initial);
        var assets = target.EnableAssets();
        await assets.PrepareAsync(account, character.Id);
        var read = NativeQuestStore.CreateCurrent(target, resources, inventory, equipment);
        var services = new QuestSessionServices(new(resources), read,
            activity => NativeQuestStore.CreateCurrent(target, resources, inventory, equipment,
                activeEquipment: adapter, activeAttributeSource: _ => activity));
        var map = new SceneMapData(2, "Quest card close regression", "S002", [], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using var wire = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world, new(resources), services);
        await wire.Enter();
        var closeNpc = new PacketWriter(NpcInteractionPackets.InteractMessage).U32(0).Build()[2..];
        await wire.Handle(NpcInteractionPackets.InteractMessage, closeNpc);
        Require((await wire.Drain()).Single().SequenceEqual(NpcInteractionPackets.CloseDialogue()), "Idle NPC context did not reset before task open.");
        await wire.Operation(9);
        var opened = await wire.Drain();
        Require(opened.Single().SequenceEqual(QuestPackets.Window(1, 3227, 0)), "Remote task card did not open state1/context0.");
        // Actual Impact log: the card sends repeated actor0 tails after S14457.
        // S19722 after this point resets NpcTalkWnd mission+768 (UI1002/211).
        await wire.Handle(NpcInteractionPackets.InteractMessage, closeNpc);
        await wire.Handle(NpcInteractionPackets.InteractMessage, closeNpc);
        Require((await wire.Drain()).Count == 0 && read.Get(account, character.Id, 3227) is null,
            "Trailing actor0 emitted a client mission-reset packet or implicitly accepted the task.");
        await wire.Operation(1);
        var accepted = await wire.Drain();
        Require(read.Get(account, character.Id, 3227)?.Status == QuestStatus.Active
            && accepted.Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p) == QuestPackets.ProgressMessage
                && p[2] == 0 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(3)) == 3227
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == (ushort)QuestStatus.Active),
            "Preserved native task context could not confirm acceptance through the memory owner.");
        await wire.Handle(NpcInteractionPackets.InteractMessage, closeNpc);
        Require((await wire.Drain()).Single().SequenceEqual(NpcInteractionPackets.CloseDialogue()), "Consumed task capability suppressed the later idle NPC reset.");
        await wire.Operation(1);
        Require((await wire.Drain()).Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p) == 1978), "Consumed task capability accepted replay.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
