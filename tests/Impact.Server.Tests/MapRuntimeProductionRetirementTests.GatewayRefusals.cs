using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    internal static async Task NativeGatewayRefusalProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the native gateway refusal evidence directory."));
        Directory.CreateDirectory(evidence);
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var events = new ClientQuestSceneEventCatalog(resources);
        var doorway = events.Gateways.Get(2).Gateways.Single(value => value.Id == 11);
        var maps = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var clock = new Clock();
        var worlds = new LocalSceneRegistry(2, maps.GetMap, _ => doorway.Center, clock: clock);
        var world = worlds.Get(2).Definition.World;
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var items = new ClientItemCatalog(data, resources);
        var profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
            .Rebuild(CharacterInitialProfile.Create(4), inventory).Profile;
        var projection = MapAssetProjection.CreateView(profile, inventory, 0, new Dictionary<ushort, ushort>());
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        var diagnostics = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await using var runtime = new MapRuntime(map, game, worlds, resources.GameSha256, resources.PackageIndexSha256,
            new NoAssetCosts(), log: diagnostics.Enqueue);
        runtime.ConfigureGameplay(new(resources, data));
        var participant = new MapCommonParticipantAdapter(map, runtime);
        var common = new CommonFixture(game, map, participant, runtime);
        var root = Guid.NewGuid();
        var seed = new MapActorSeed(new(new(1, 1), game, 1, "native-gateway-refusal-component"),
            new(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone), 2, 0, 1, 0, projection.Profile,
            new(0, 0, 0, 0), projection.EquipmentView, projection.AttributeSources, projection.EquipmentEvents,
            projection.RegisteredSkills!, doorway.Center, profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256)
        {
            SceneEventProductionAllowance = projection.SceneEventProductionAllowance,
            InitializationFrames = ZoneInitializationPackets.RequestSequence.ToDictionary(message => message,
                message => new[] { new PacketWriter(ZoneInitializationPackets.ResponseMessage(message)).Build() }),
            ReadyFrames = [new PacketWriter(55735).Build()]
        };
        var admission = runtime.PrepareActor(root, seed);
        await common.Complete(admission, root, 1, MapCommonKind.Admission,
            new(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
            {
                RegisteredSkills = seed.RegisteredSkills, SceneEventProductionAllowance = seed.SceneEventProductionAllowance,
                SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } }
            }, null);
        var binding = new MapRouteBinding(admission.Owner, admission.Actor, seed.Connection, 1, map, root);
        var submissions = new System.Collections.Concurrent.ConcurrentQueue<MapGameBusinessRequest>();
        runtime.BindGameBusiness(binding, request =>
        {
            submissions.Enqueue(request);
            return Task.FromResult(new MapGameBusinessResult(request.OperationId, true, false,
                "Explicit component Game refusal before common admission; no transfer authorized.", null)
                { RejectedBeforeAdmission = true });
        });
        var output = new MemoryOutput();
        // The actual loading FIFO must drain this complete unsupported mode
        // as an ordinary refusal without terminating native initialization.
        Require(await runtime.ForwardGameBusinessAsync(binding, 2, Frame(107, 11074, 1)), "Loading gateway frame was not retained.");
        Require(NativeSubmissions() == 0, "Loading input started a business root before ready.");
        await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(43672).Build(), output, CancellationToken.None);
        foreach (var message in ZoneInitializationPackets.RequestSequence)
            await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(message).Build(), output, CancellationToken.None);
        await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(15433).Build(), output, CancellationToken.None);
        Require(runtime.CanPipelineNativeInput(admission.Actor) && NativeSubmissions() == 0 && !output.IsClosed,
            "An expected deferred gateway refusal aborted ready or submitted a false business root.");
        var beforeFrames = output.Frames.Count;
        var prefix = 3L;
        foreach (var frame in new[] { Frame(0, 11074, 0), Frame(107, 0, 0), Frame(107, 2, 0), Frame(108, 11074, 0) })
            Require(await runtime.ForwardGameBusinessAsync(binding, prefix++, frame), "A complete unqualified request escaped its ordinary business handler.");
        Require(NativeSubmissions() == 0 && output.Frames.Count == beforeFrames && !output.IsClosed,
            "Unqualified request published success, a native response, or a new asset/common operation.");
        var valid = Frame(107, 11074, 0);
        Require(await runtime.ForwardGameBusinessAsync(binding, prefix++, valid) && NativeSubmissions() == 1,
            "A legitimate canonical geometry/selected-node input stopped reaching Game qualification.");
        Require(!runtime.HasCompletedTransfer(admission.Actor) && runtime.ActiveActorCount == 1,
            "The component's explicit Game refusal became a transfer or destroyed the original actor.");
        var lease = new ScenePlayerLease(admission.Actor.ActorId, admission.Actor.LeaseToken);
        var automatic = events.Gateways.Get(2).Gateways.Single(value => value.Id == 1);
        Require(!automatic.RequiresNativeActivation && automatic.SourceKindRaw == 0
            && world.MovePlayer(lease, automatic.Center), "Canonical automatic gateway was not available in the detached Map.");
        var observedBefore = diagnostics.Count(line => line.Contains("Map automatic gateway observed"));
        Require(await runtime.ForwardGameBusinessAsync(binding, prefix++, Frame(101, 0, 0))
            && await runtime.ForwardGameBusinessAsync(binding, prefix++, Frame(101, 0, 0))
            && diagnostics.Count(line => line.Contains("Map automatic gateway observed")) == observedBefore + 2
            && NativeSubmissions() == 1,
            "A canonical automatic node0 report or its duplicate created a second native business root instead of observing the original producer.");
        Require(await runtime.ForwardGameBusinessAsync(binding, prefix++, Frame(101, 0, 2)) && NativeSubmissions() == 1 && !output.IsClosed,
            "An unsupported automatic kind executed a new root or disconnected the native route.");
        var malformed = 0;
        foreach (var frame in new[] { valid[..^1], valid.Concat(new byte[] { 0 }).ToArray() })
        {
            try { await runtime.ForwardGameBusinessAsync(binding, prefix++, frame); }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
            { malformed++; continue; }
            throw new InvalidDataException("Truncated/trailing native gateway structure became a soft business refusal.");
        }
        Require(runtime.SceneFaults.Count == 0 && NativeSubmissions() == 1,
            "Expected input refusals submitted another root or faulted the scene.");
        var captured = await runtime.RetireActorAsync(admission.Actor, prefix - 1, output.Frames.Count, CancellationToken.None);
        await common.Complete(admission, Guid.NewGuid(), 2, MapCommonKind.Retirement, null, captured);
        runtime.ConfirmRetirement(admission.Actor);
        Require(!world.IsMapActionReserved(lease), "Normal retirement retained a Map action reservation.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "native-gateway-refusal.json"), JsonSerializer.Serialize(new
        {
            DeferredModeRefusedWithoutDisconnect = true, RejectedBeforeNativeSubmission = 6, CanonicalNativeGameSubmissions = NativeSubmissions(),
            AutomaticNode0ObservedWithoutNewNativeRoot = true,
            StrictMalformedFrames = malformed, Diagnostics = diagnostics.Where(line => line.Contains("Map native gateway refused")).ToArray(),
            NormalRetirement = true,
            Boundary = "Canonical gateway plus actual in-memory Map initialization/FIFO/business/common retirement. No PG, persistent account fixture, network login, client UI, or successful transfer claim."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS actual Map loading/ready native gateway refusals, legitimate canonical admission, strict malformed frames and normal retirement; no PG/login.");

        static byte[] Frame(ushort eventId, ushort node, uint kind)
            => new PacketWriter(SceneGatewayActivationPackets.RequestMessage).U16(eventId).U16(node).U32(kind).Build();
        int NativeSubmissions() => submissions.Count(value => value.Kind == MapGameBusinessSourceKind.NativeInput);
    }
}
