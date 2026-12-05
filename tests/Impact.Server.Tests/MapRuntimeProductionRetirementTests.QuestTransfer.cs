using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    internal static async Task QuestTransferPreparation()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Environment.CurrentDirectory),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var maps = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var worlds = new LocalSceneRegistry(2, maps.GetMap, m => entries.Resolve(m.MapClientId, m.SceneKey).Position, clock: new Clock());
        var scene = worlds.Get(2);
        var missions = new ClientQuestCatalog(resources);
        var npc = scene.Definition.World.Snapshot().Actors.Single(a => a.BiologyId == missions.Get(3243)!.StartNpcId);
        var items = new ClientItemCatalog(data, resources);
        const string absent = "work/tmp/quest-transfer-capture-20261017/absent.db";
        var inventory = new InventoryStore(absent, items.GetItem);
        var equipment = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var profile = new CharacterExperienceStore(new(resources), attributes).PreviewSetLevel(CharacterInitialProfile.Create(4), equipment, 6).Durable;
        var quests = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, attributes);
        var business = new GameQuestBusiness(new(missions, quests, _ => quests), new(resources), inventory);
        var state = new CharacterAssetSnapshot(equipment, profile, 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress> { [3242] = new(3242, QuestStatus.Completed, 1) } } };
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        await using var runtime = new MapRuntime(map, game, worlds, resources.GameSha256, resources.PackageIndexSha256, new NoAssetCosts());
        runtime.ConfigureGameplay(new(resources, data));
        var common = new CommonFixture(game, map, new(map, runtime), runtime);
        await using var output = new MemoryOutput();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var projection = MapAssetProjection.CreateView(profile, equipment, 0, new Dictionary<ushort, ushort>(), 0);
        var seed = new MapActorSeed(new(new(161, 2807), game, 1, "quest-transfer-capture"),
            new(Identity(ServiceKind.Gateway), 1, Guid.NewGuid(), ClientEndpoint.Zone), 2, 0, 2807, 0, projection.Profile,
            new(0, 0, 0, 0), projection.EquipmentView, projection.AttributeSources, projection.EquipmentEvents,
            projection.RegisteredSkills!, npc.Position, profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256)
        {
            SceneEventProductionAllowance = 0,
            InitializationFrames = ZoneInitializationPackets.RequestSequence.ToDictionary(message => message,
                message => new[] { new PacketWriter(ZoneInitializationPackets.ResponseMessage(message)).Build() }),
            ReadyFrames = [new PacketWriter(55735).Build()]
        };
        var root = Guid.NewGuid(); var admitted = runtime.PrepareActor(root, seed);
        try
        {
            await common.Complete(admitted, root, 1, MapCommonKind.Admission,
                new(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
                { RegisteredSkills = seed.RegisteredSkills, SceneEventProductionAllowance = 0,
                    SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } } }, null);
        }
        catch (Exception error) { Console.Error.WriteLine("Transfer fixture admission: " + error); throw; }
        var binding = new MapRouteBinding(admitted.Owner, admitted.Actor, seed.Connection, 1, map, root);
        var observed = 0;
        string? refused = null;
        runtime.BindGameBusiness(binding, source =>
        {
            observed++;
            Require(source.Kind == MapGameBusinessSourceKind.NativeInput, "Unexpected synthetic source in transfer fixture.");
            var authority = source.Facts.Npcs.Single(value => value.Actor.ActorId == npc.ActorId);
            var facts = GameQuestSceneFacts.Capture(source, authority, seed.RegisteredSkills);
            var context = new CharacterAssetMutationContext(state, () => 1, () => throw new InvalidOperationException("No cold storage."), _ => false, _ => false);
            var character = new Character(2807, 161, 0, "传送采集复现", 4, new byte[32]);
            var opened = business.Plan(context, character, new(), NpcInteractionPackets.InteractMessage,
                new(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(npc.ActorId).Build()[2..]), facts);
            Require(opened.Result.NextSession.Window is { MissionId: 3243, State: 1 }, "Actual NPC did not offer canonical dungeon task.");
            var planned = business.Plan(context, character, opened.Result.NextSession, QuestPackets.OperationMessage,
                new(source.Plaintext[2..]), facts);
            var transfer = planned.Quests!.SceneTransfers.Single();
            var view = new MapAssetView(planned.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents,
                source.Facts.BeforeAssetRevision + 1)
            {
                RegisteredSkills = seed.RegisteredSkills, SceneEventProductionAllowance = 0,
                SceneChange = new() { NpcAuthority = authority.Authority,
                    Transfer = new(transfer.Identity, transfer.MapId, transfer.AreaId, transfer.EntryEventId, transfer.InstanceId, true)
                    { Destination = transfer.Destination } }
            };
            var body = ArchiveJson.Canonicalize(ArchiveJson.ToElement(source));
            var payload = new ServicePayloadIdentity("map/gamebusiness", 1, 1,
                Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant(), body.LongLength);
            var identity = new CommonOperationIdentity(source.OperationId, Guid.NewGuid(), source.Binding.Owner,
                source.Binding.Actor, payload, CommonConsistency.OrdinaryMemory, null);
            var reference = new MapGameBusinessSourceReference(source.OperationId, source.Binding,
                source.SourceSequence, source.Facts.BeforeAssetRevision, payload);
            foreach (var changed in new[]
            {
                transfer.Destination! with { UpdatedUtcMs = source.Facts.CapturedUtcMs + 1 },
                transfer.Destination! with { InstanceId = transfer.InstanceId + 1 },
                transfer.Destination! with { Position = new(transfer.Destination!.Position.X + 1, transfer.Destination.Position.Y) }
            })
                RejectBusinessSource(() => runtime.PrepareGameBusinessResult(identity, reference, view with
                { SceneChange = view.SceneChange! with { Transfer = view.SceneChange!.Transfer! with { Destination = changed } } }),
                    "changed fixed task transfer time, instance or landing");
            if (transfer.Destination!.UpdatedUtcMs != source.Facts.CapturedUtcMs)
            {
                try { runtime.PrepareGameBusinessResult(identity, reference, view); }
                catch (InvalidDataException error) { refused = error.Message; }
            }
            common.VerifyBusinessSource(source, view, 2, rejectBeforePreparation: refused is not null);
            if (refused is null)
                Require(transfer.Destination!.UpdatedUtcMs == source.Facts.CapturedUtcMs && transfer.Identity == source.OperationId,
                    "Task transport did not retain its actual Map capture time/root.");
            return Task.FromResult(new MapGameBusinessResult(source.OperationId, true, false,
                "Actual transfer preparation verified, then common Abort; no live transfer or role mutation.", null));
        });
        try
        {
            await VerifyNativeInitialization(runtime, admitted, scene.Definition.World, output, stop.Token);
            using var prefix = output.BindInput(1);
            Require(await runtime.ForwardGameBusinessAsync(binding, 1,
                new PacketWriter(QuestPackets.OperationMessage).U16(1).U32(3243).U32(uint.MaxValue).Build()), "Actual Map input was not forwarded.");
            Require(observed == 1 && !File.Exists(absent), "Transfer fixture lost its source or accessed storage.");
            Require(refused is null, "Actual Map preparation rejected canonical task acceptance: " + refused);
            Console.WriteLine("TRANSFER CAPTURE PASS: actual Map native capture -> canonical3243 acceptance -> actual Map common preparation; fixed time/root and canonical landing, no DB/service writes.");
        }
        catch (Exception error) { Console.Error.WriteLine("Transfer fixture original: " + error); throw; }
        finally
        {
            try
            {
                var retired = await runtime.RetireActorAsync(admitted.Actor, 1, output.Frames.Count, stop.Token);
                await common.Complete(admitted, Guid.NewGuid(), 3, MapCommonKind.Retirement, null, retired);
                runtime.ConfirmRetirement(admitted.Actor);
            }
            catch (Exception error) { Console.Error.WriteLine("Transfer fixture retirement: " + error); throw; }
        }
    }
}
