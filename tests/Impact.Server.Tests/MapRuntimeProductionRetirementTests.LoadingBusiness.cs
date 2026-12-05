using System.Collections.Concurrent;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    // Minimal real Map admission/initialization/retirement reproduction. Only
    // the external Game business port and connection are in-memory endpoints.
    internal static async Task LoadingBusinessDeferral()
    {
        var database = ClientResourceIdentity.DatabasePath(Environment.CurrentDirectory);
        var resources = new ClientResourceCatalog(database, ClientResourceIdentity.GameSha256,
            ClientResourceIdentity.PackageIndexSha256);
        var data = new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var maps = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var worlds = new LocalSceneRegistry(1, maps.GetMap,
            map => entries.Resolve(map.MapClientId, map.SceneKey).Position, clock: new Clock());
        var point = worlds.Get(1).LandingPoint ?? throw new InvalidDataException("Loading fixture has no canonical landing.");
        var equipment = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var items = new ClientItemCatalog(data, resources);
        var profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
            .Rebuild(CharacterInitialProfile.Create(4), equipment).Profile;
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        await using var runtime = new MapRuntime(map, game, worlds, resources.GameSha256,
            resources.PackageIndexSha256, new NoAssetCosts());
        runtime.ConfigureGameplay(new(resources, data));
        var common = new CommonFixture(game, map, new(map, runtime), runtime);
        await using var output = new LoadingBusinessOutput();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = stop.Token;

        async Task<(MapActorSeed Seed, MapActorAdmission Admission, MapRouteBinding Binding)> Admit(uint id)
        {
            var projection = MapAssetProjection.CreateView(profile, equipment, 0, new Dictionary<ushort, ushort>(), 1);
            var seed = new MapActorSeed(new(new(1, id), game, 1, "loading-business-" + id),
                new(gateway, id, Guid.NewGuid(), ClientEndpoint.Zone), 1, 0, id, 0, projection.Profile,
                new(0, 0, 0, 0), projection.EquipmentView, projection.AttributeSources, projection.EquipmentEvents,
                projection.RegisteredSkills!, point, profile.MaxHp, resources.GameSha256, resources.PackageIndexSha256)
            {
                SceneEventProductionAllowance = projection.SceneEventProductionAllowance,
                InitializationFrames = ZoneInitializationPackets.RequestSequence.ToDictionary(message => message,
                    message => new[] { new PacketWriter(ZoneInitializationPackets.ResponseMessage(message)).Build() }),
                ReadyFrames = [new PacketWriter(55735).Build()]
            };
            var root = Guid.NewGuid(); var admission = runtime.PrepareActor(root, seed);
            var view = new MapAssetView(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
            {
                SceneEventProductionAllowance = seed.SceneEventProductionAllowance, RegisteredSkills = seed.RegisteredSkills,
                SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } }
            };
            await common.Complete(admission, root, 1, MapCommonKind.Admission, view, null);
            return (seed, admission, new(admission.Owner, admission.Actor, seed.Connection, 1, map, root));
        }

        async Task Native(MapActorAdmission admission, ushort message, long prefix)
        {
            using var scope = output.BindInputPrefix(prefix);
            Require(await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(message).Build(), output, token),
                "The actual ordered loading request was not handled.");
        }

        var role = await Admit(51001);
        var hotbar = new PacketWriter(HotbarPackets.UpdateMessage).U16(0).U16(0).Raw(new byte[8]).Build();
        var benefit = new ClientNewbieBenefitCatalog(resources).Definitions.Values
            .First(row => row.Rewards.All(reward => reward.Kind == "RewardItem"));
        var inner = new PacketWriter(0).U32(NewbieBenefitPackets.ClaimOperation).U16(1).U32(benefit.Id).Build()[2..];
        var claim = new PacketWriter(SharedWindowCommandPackets.RequestMessage).U32(checked((uint)inner.Length)).Raw(inner).Build();
        var originals = new[] { hotbar.ToArray(), claim.ToArray() };
        var prefixes = new long[] { 15, 19 };
        var reject = new PacketWriter(50003).U16(1).Build();
        var observed = 0;
        runtime.BindGameBusiness(role.Binding, async source =>
        {
            var index = observed++;
            Require(index < 2 && source.SourceSequence == index + 1 && source.ReceiveSequence == prefixes[index]
                && source.Binding == role.Binding && source.Kind == MapGameBusinessSourceKind.NativeInput
                && source.Plaintext.AsSpan().SequenceEqual(originals[index])
                && output.CurrentInputPrefix == prefixes[index] && runtime.CanPipelineNativeInput(role.Admission.Actor),
                "Deferred business changed FIFO, copied payload, source sequence, original prefix or Ready qualification.");
            if (index == 1)
                return new MapGameBusinessResult(source.OperationId, true, false, "Certain fixture rejection before admission.", null)
                    { RejectedBeforeAdmission = true, RejectionFrames = [reject] };
            var view = new MapAssetView(role.Seed.Profile, role.Seed.EquipmentView, role.Seed.AttributeSources,
                role.Seed.EquipmentEvents, source.Facts.BeforeAssetRevision + 1)
                { SceneEventProductionAllowance = role.Seed.SceneEventProductionAllowance, RegisteredSkills = role.Seed.RegisteredSkills };
            return await common.VerifyLocalBusinessSource(source, view, 2, false, output.Inner);
        });
        await Native(role.Admission, 43672, 1);
        foreach (var (frame, prefix) in new[] { (hotbar, 15L), (claim, 19L) })
        {
            using var scope = output.BindInputPrefix(prefix);
            Require(!await runtime.HandleNativeInputAsync(role.Admission.Actor, frame, output, token)
                && await runtime.ForwardGameBusinessAsync(role.Binding, prefix, frame),
                "Supported Game loading input was not retained outside Map gameplay dispatch.");
            Array.Fill(frame, (byte)0);
        }
        var unknownInner = new PacketWriter(0).U32(15).Raw(new byte[8]).Build()[2..];
        var unknownWindow = new PacketWriter(SharedWindowCommandPackets.RequestMessage)
            .U32(checked((uint)unknownInner.Length)).Raw(unknownInner).Build();
        Require(!await runtime.HandleNativeInputAsync(role.Admission.Actor, unknownWindow, output, token)
            && !await runtime.ForwardGameBusinessAsync(role.Binding, 20, unknownWindow)
            && observed == 0 && runtime.UnresolvedCostCount == 0 && output.Inner.CommonPublications.IsEmpty,
            "Loading input started business early or an unsupported shared-window operation acquired a source.");
        long initializationPrefix = 100;
        foreach (var message in ZoneInitializationPackets.RequestSequence)
            await Native(role.Admission, message, initializationPrefix++);
        Require(observed == 0 && !runtime.CanPipelineNativeInput(role.Admission.Actor),
            "Construction completion executed pending business before native Ready.");
        await Native(role.Admission, 15433, initializationPrefix);
        Require(observed == 2 && runtime.UnresolvedCostCount == 0
            && output.Inner.CommonPublications.Single().Prefix == 15
            && output.Sent.Single(frame => frame.Payload.AsSpan().SequenceEqual(reject)).Prefix == 19,
            "Ready did not drain both retained inputs or success/rejection published under the Ready prefix.");

        var canceled = await Admit(51002);
        var canceledSubmits = 0;
        runtime.BindGameBusiness(canceled.Binding, _ =>
        {
            Interlocked.Increment(ref canceledSubmits);
            throw new InvalidOperationException("A retired loading input reached Game.");
        });
        Require(await runtime.ForwardGameBusinessAsync(canceled.Binding, 3, originals[0])
            && await runtime.ForwardGameBusinessAsync(canceled.Binding, 4, originals[1]) && canceledSubmits == 0,
            "The loading retirement fixture submitted work before Ready.");
        await runtime.StopObserverAsync(canceled.Admission.Actor, token);
        var finalCanceled = await runtime.RetireActorAsync(canceled.Admission.Actor, 4, 0, token);
        await common.Complete(canceled.Admission, Guid.NewGuid(), 2, MapCommonKind.Retirement, null, finalCanceled);
        runtime.ConfirmRetirement(canceled.Admission.Actor);
        Require(canceledSubmits == 0 && runtime.ActiveActorCount == 1 && runtime.UnresolvedCostCount == 0
            && runtime.CanPipelineNativeInput(role.Admission.Actor),
            "Retiring an unready actor executed its retained business or interfered with the ready actor.");
        await runtime.StopObserverAsync(role.Admission.Actor, token);
        var final = await runtime.RetireActorAsync(role.Admission.Actor, initializationPrefix, output.Inner.Frames.Count, token);
        await common.Complete(role.Admission, Guid.NewGuid(), 3, MapCommonKind.Retirement, null, final);
        runtime.ConfirmRetirement(role.Admission.Actor);
        Require(runtime.CurrentAdmissions.Count == 0 && runtime.SceneFaults.Count == 0,
            "Loading business reproduction retained an actor, unresolved source or scene fault.");
        Console.WriteLine("VERIFIED real loading Hotbar/shared-window FIFO, copied payload, original success/rejection prefixes and unready retirement cancellation.");
    }

    private sealed class LoadingBusinessOutput : IGameConnection, IMapPublicationContext
    {
        internal MemoryOutput Inner { get; } = new();
        internal ConcurrentQueue<(long Prefix, byte[] Payload)> Sent { get; } = new();
        public long CurrentInputPrefix => Inner.CurrentInputPrefix;
        public IDisposable BindInputPrefix(long prefix) => Inner.BindInputPrefix(prefix);
        public IDisposable BindPublication(long prefix, CommonCompletionProof proof) => Inner.BindPublication(prefix, proof);
        public IDisposable BindCommonCompletion(CommonCompletionProof proof) => Inner.BindCommonCompletion(proof);
        public void EnqueueCommonResult(long prefix, CommonCompletionProof proof, IReadOnlyList<byte[]> frames)
        {
            foreach (var frame in frames) Sent.Enqueue((prefix, frame.ToArray()));
            Inner.EnqueueCommonResult(prefix, proof, frames);
        }
        public bool IsClosed => Inner.IsClosed;
        public Guid Generation => Inner.Generation;
        public ConnectionOutputSnapshot? OutputSnapshot => Inner.OutputSnapshot;
        public ConnectionInputSnapshot? InputSnapshot => Inner.InputSnapshot;
        public Task HandshakeAsync(CancellationToken token) => Inner.HandshakeAsync(token);
        public void EnableReceiveQueue(ConnectionInputOptions? options = null) => Inner.EnableReceiveQueue(options);
        public Task<byte[]?> ReceiveAsync(CancellationToken token) => Inner.ReceiveAsync(token);
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken token)
        {
            Sent.Enqueue((CurrentInputPrefix, payload.ToArray()));
            return Inner.SendAsync(payload, token);
        }
        public async Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken token)
        { foreach (var frame in frames) await SendAsync(frame, token); }
        public Task FlushAsync(CancellationToken token = default) => Inner.FlushAsync(token);
        public async Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken token)
        { if (!eligible()) return false; await SendAsync(payload, token); return true; }
        public void Abort(Exception? reason = null) => Inner.Abort(reason);
        public ValueTask DisposeAsync() => Inner.DisposeAsync();
    }
}
