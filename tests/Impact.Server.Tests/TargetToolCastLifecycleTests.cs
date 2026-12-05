using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static class TargetToolCastLifecycleTests
{
    internal static Task Run()
    {
        const string path = "work/tmp/quest-tracking-chain-20261016/no-tool-business.db";
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var use = new ClientItemUseCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256,
            resources.PackageIndexSha256), resources);
        var inventoryStore = new InventoryStore(path, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var experience = new CharacterExperienceStore(new(resources), equipment);
        var quests = NativeQuestStore.CreateCurrent(path, resources, inventoryStore, equipment);
        var itemUse = new ItemUseStore(path, inventoryStore, use.GetByClientId, use.GetBatchByClientId, use.Plan);
        var server = new LocalServer(new("F:/AI/hxsy", ExternalListenersEnabled: false), new(path), inventoryStore,
            itemUseStore: itemUse, questServices: new(new(resources), quests, _ => quests));
        var business = new GameEquipmentItemBusiness(server);
        var tools = use.ReadUseInventory().Where(item => item.Effects.SelectMany(effect => effect.MacroKinds).Any(kind => kind == 6024)
            && item.Effects.SelectMany(effect => effect.MacroKinds).All(kind => kind is 6024 or 1076 or 1092))
            .Select(item => use.LookupTargetTool(item.ItemId)).Where(value => value.Definition is not null)
            .Select(value => value.Definition!).ToArray();
        Require(tools.Any(tool => tool.ItemId == 30297 && tool.Spell is { SkillId: 62068, PreparationTenths: 16 })
            && tools.Any(tool => tool.ItemId == 32692 && tool.Spell is { SkillId: 62053, PreparationTenths: 19 }),
            "Canonical hammer and feather did not share their actual preparation shells.");
        foreach (var definition in tools) Verify(definition);
        Require(use.LookupSelfEventItem(30181).Definition?.Spell is { SkillId: 62053, PreparationTenths: 19 },
            "Extracting common preparation changed the self-item consumer.");
        Console.WriteLine($"Target tool preparation lifecycle: {tools.Length} qualified definitions; all start/end and exact-instance checks passed.");
        Require(!File.Exists(path), "A memory-only tool planner accessed business persistence.");
        return Task.CompletedTask;

        void Verify(TargetToolDefinition definition)
        {
            var bag = new InventorySnapshot([new(0, 8), new(1, 32, InventoryContainerKind.Equipment)],
                [new(101, 1, 0, 0, definition.ItemId, 1)]);
            var profile = experience.PreviewSetLevel(CharacterInitialProfile.Create(4), bag,
                Math.Max((ushort)2, definition.RequiredLevel)).Durable;
            var world = new SharedSceneInstance(new("tool-cast-test"),
                [new(1, definition.Checks[0].Minimum, new(0, 0), InitialMaxHp: 10, InitialLevel: 1,
                    DeathCleanupProfile: new(false))]);
            var lease = world.RegisterPlayer(1, 1, new(0, 0), profile.CurrentHp, profile.MaxHp);
            var player = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Player) with { Level = profile.Level };
            var target = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology);
            var incarnation = Guid.NewGuid();
            var authority = new ToolTargetAuthority(player, target, incarnation,
                definition.Events.FirstOrDefault()?.SceneKey ?? "2");
            var state = new CharacterAssetSnapshot(bag, profile, 1, 0, 0)
            { Quests = CharacterQuestAssetState.Empty with { Progress = definition.ItemId == 30297
                ? new Dictionary<uint, QuestProgress> { [3235] = new(3235, QuestStatus.Active, 1) } : new Dictionary<uint, QuestProgress>() } };
            var context = new CharacterAssetMutationContext(state, () => 900, () => throw new InvalidOperationException(), _ => false, _ => false);
            ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
            var map = Identity(ServiceKind.Map);
            var binding = new MapRouteBinding(new(new(1, 1), Identity(ServiceKind.Game), 1, "tool-cast"),
                new(new("2", 0, 1, map), 1, lease.Token, Guid.NewGuid()),
                new(Identity(ServiceKind.Gateway), 1, Guid.NewGuid(), ClientEndpoint.Zone), 1, map, Guid.NewGuid());
            var packet = new PacketWriter(ItemUseRequests.NormalMessage).U16(0).U16(0).U16(0)
                .U32(target.ActorId).U32(definition.ItemId).String("").U16(0).U16(0).U16(0).Build();
            var facts = new MapGameBusinessFacts(profile.CurrentHp, profile.MaxHp, profile.MaxHp, profile.Level,
                0, 1000, 1, player.Position, SceneKnownEnchantState.KnownEmpty, [])
                { ItemsAllowed = true, ToolTarget = authority };
            var source = new MapGameBusinessRequest(Guid.NewGuid(), binding, 1, packet, facts);
            CharacterAssetMutation<MapAssetView> Plan(MapGameBusinessRequest request, CharacterAssetMutationContext? observed = null)
                => business.Plan(ItemUseRequests.NormalMessage, new(packet[2..]), observed ?? context, request);
            var start = Plan(source);
            var cast = start.Result.SceneChange?.StartItemCast ?? throw new InvalidOperationException("Target tool still skipped preparation.");
            Require(!start.Changed && ReferenceEquals(start.Inventory, bag) && start.Quests is null
                && start.Result.SceneChange?.ToolRemoval is null && cast.ToolTarget == new CombatEffectEntity(target.ActorId, incarnation)
                && cast.SourceInstanceId == 101 && cast.SpellPhase && cast.Spell == definition.Spell,
                "Preparation consumed, credited, removed a target or lost its fixed original identity.");
            var frame = start.Result.BusinessFrames.Single();
            Require(Id(frame) == SkillCastPackets.StartMessage && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(2)) == definition.SkillId
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(4)) == definition.Spell!.PreparationTenths
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(8)) == target.ActorId && frame[13] == 1,
                "Preparation omitted its native bar duration, target context or animation gate.");
            var complete = source with { OperationId = Guid.NewGuid(), Kind = MapGameBusinessSourceKind.ItemCastCompletion,
                Facts = facts with { CompletedItemCast = cast, CapturedUtcMs = cast.CompleteUtcMs } };
            Reject(() => Plan(complete with { Facts = complete.Facts with { CapturedUtcMs = cast.CompleteUtcMs - 1 } }));
            Reject(() => Plan(complete with { Facts = complete.Facts with { Position = new(1, 0) } }));
            Reject(() => Plan(complete with { Facts = complete.Facts with { CurrentHp = facts.CurrentHp - 1 } }));
            Reject(() => Plan(complete with { Facts = complete.Facts with { ToolTarget = authority with { Incarnation = Guid.NewGuid() } } }));
            Reject(() => Plan(complete, context with { State = state with { Inventory = bag with
                { Items = [bag.Items.Single() with { InstanceId = 102 }] } } }));
            var finished = Plan(complete);
            Require(finished.Result.SceneChange?.ToolRemoval?.Authority == authority
                && finished.Result.BusinessFrames.Any(value => Id(value) == SkillCastPackets.CancellationMessage)
                && finished.Result.BusinessFrames.All(value => Id(value) != SkillCastPackets.StartMessage),
                "Completion did not end preparation before applying the original tool result.");
            if (definition.ItemId == 30297)
                Require(finished.Quests?.Progress[3235].Status == QuestStatus.Ready, "Hammer completion lost its actual quest credit.");
            var rejected = business.Rejected(ItemUseRequests.NormalMessage, new PacketReader(packet[2..]), state, complete);
            Require(Id(rejected[0]) == SkillCastPackets.CancellationMessage, "Rejected completion left the native preparation channel open.");
        }
    }
    private static ushort Id(byte[] frame) => BinaryPrimitives.ReadUInt16LittleEndian(frame);
    private static void Reject(Action action)
    {
        try { action(); } catch (ItemUseOperationException) { return; }
        throw new InvalidOperationException("A changed or early tool completion was accepted.");
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
