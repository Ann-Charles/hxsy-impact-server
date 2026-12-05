using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Persistence.Contracts;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task ClientTriggerProposal()
    {
        var rmi = RmiCatalog.Load("docs/protocols/rmi-semantics.18.0.1.58.json");
        Require(rmi.Find(RmiChannel.Zone, 30079, RmiDirection.C2S)?.Ordinal == 307
            && rmi.Find(RmiChannel.Zone, 37838, RmiDirection.S2C)?.Ordinal == 851,
            "Actual strict RMI catalog rejected or changed native movie registration/completion identity.");
        var catalog = new Impact.Server.Persistence.ClientData.ClientQuestSceneEventCatalog(Resources());
        var graph = catalog.GetForMap(609, 601).Graph ?? throw new InvalidDataException("Canonical movie graph unavailable.");
        var program = graph.Events[601];
        var branch = program.Branches.Single();
        var register = branch.Actions.OfType<SceneClientTriggerRegistration>().Single();
        var movie = branch.Actions.OfType<ScenePlayCutScene>().Single();
        var root = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Runtime, 609, 601, 0, 0)
            { OriginIdentity = Guid.NewGuid() };
        var cursor = new MapSceneEventCursor(601, 0, branch.Actions.ToList().IndexOf(register), true);
        var step = new MapSceneEventStep(root, new(2, 1, [], cursor, false), cursor, true, []);
        ServiceInstanceIdentity Instance(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
        // Detached contract values only. No owner acquisition, account/role
        // creation, login, PG access or gameplay preparation occurs here.
        var map = Instance(ServiceKind.Map);
        var owner = new CharacterOwnerIdentity(new(1, 1), Instance(ServiceKind.Game), 1, "detached-client-trigger-contract");
        var actor = new SceneActorIdentity(new("S609", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        var connection = new GatewayConnectionIdentity(Instance(ServiceKind.Gateway), 1, Guid.NewGuid(), ClientEndpoint.Zone);
        var binding = new MapRouteBinding(owner, actor, connection, 1, map, Guid.NewGuid());
        var slot = new SceneNativeClientTriggerSlot();
        var movieOperation = Guid.NewGuid(); var registrationOperation = Guid.NewGuid(); var completionOperation = Guid.NewGuid();
        ushort next = 0;
        ushort Allocate() => checked(++next);
        Refuse(() => slot.ReserveRegistration(registrationOperation, binding, step, register, Allocate));
        slot.ReserveMovie(movieOperation, binding, root, movie);
        Refuse(() => slot.ReserveRegistration(registrationOperation, binding, step, register, Allocate));
        slot.SettleMovie(movieOperation, false);
        Refuse(() => slot.ReserveRegistration(registrationOperation, binding, step, register, Allocate));
        slot.ReserveMovie(movieOperation, binding, root, movie); slot.SettleMovie(movieOperation, true);
        var source = slot.ReserveRegistration(registrationOperation, binding, step, register, Allocate);
        Require(source.CallbackEvent == 613 && source.Token != 0 && source.MovieName == "Newcutscene_609_01"
            && next == 1 && slot.ReserveRegistration(registrationOperation, binding, step, register, Allocate) == source
            && next == 1, "Canonical movie registration changed its source or allocated again on replay.");
        var frame = SceneClientTriggerPackets.Register(source.Token);
        var wire = new PacketReader(frame);
        Require(wire.U16() == 37838 && wire.U16() == source.Token, "Native S37838 registration width changed."); wire.End();
        Require(slot.ReserveCompletion(completionOperation, binding, source.Token) is null,
            "Registration was usable before common completion.");
        slot.SettleRegistration(registrationOperation, true);
        Refuse(() => slot.ReserveMovie(Guid.NewGuid(), binding, root, movie));
        Refuse(() => slot.ReserveRegistration(Guid.NewGuid(), binding, step, register, Allocate));
        var native = new PacketWriter(30079).U16(source.Token).Build();
        Require(MapGameBusinessMessages.Contains(native) && SceneClientTriggerPackets.ReadCompletion(native) == source.Token,
            "Native completion is not on the shared modern business surface.");
        Refuse(() => SceneClientTriggerPackets.ReadCompletion([.. native, 0]));
        Refuse(() => SceneClientTriggerPackets.ReadCompletion(new PacketWriter(30079).U16(0).Build()));
        Require(slot.ReserveCompletion(completionOperation, binding, checked((ushort)(source.Token + 1))) is null,
            "Unknown token acquired a source.");
        var otherRoute = new MapRouteBinding(owner, actor, connection, 2, map, Guid.NewGuid());
        var otherIncarnation = new MapRouteBinding(owner,
            new(actor.Scene, actor.ActorId, actor.LeaseToken, Guid.NewGuid()), connection, 1, map, Guid.NewGuid());
        Require(slot.ReserveCompletion(completionOperation, otherRoute, source.Token) is null
            && slot.ReserveCompletion(completionOperation, otherIncarnation, source.Token) is null,
            "Route generation or actor incarnation was replaced by native input.");
        Require(slot.ReserveCompletion(completionOperation, binding, source.Token) == source
            && slot.ReserveCompletion(completionOperation, binding, source.Token) == source,
            "Original completion did not retain its exact common root.");
        Refuse(() => slot.ReserveCompletion(Guid.NewGuid(), binding, source.Token));
        slot.SettleCompletion(completionOperation, false);
        Require(slot.ReserveCompletion(completionOperation, binding, source.Token) == source,
            "An aborted common attempt consumed the native source.");
        var after = MapSceneEventProgression.Advance(step, program, 1000, true);
        var tasks = CharacterQuestAssetState.Empty with { SceneEventProgress = [new(root, after)], PendingClientTrigger = source.ToPending() };
        var produced = new MapSceneEventProducedSource(source.RegistrationId, 1, 609, source.CallbackEvent,
            new(actor.ActorId, actor.LeaseToken), actor.Incarnation) { ClientTrigger = source };
        var request = new MapGameBusinessRequest(completionOperation, binding, 2, native,
            new(1, 1, 1, 1, 0, 1000, 1, new(0, 0), new(true, new Dictionary<uint, ushort>()), []))
            { Kind = MapGameBusinessSourceKind.NativeInput, Production = new(completionOperation, [produced]) };
        GameSceneEventBusiness.ValidateClientTriggerProduction(tasks, request, 609, catalog);
        var roundTrip = ArchiveJson.DeserializeValue<MapGameBusinessRequest>(ArchiveJson.ToElement(request));
        GameSceneEventBusiness.ValidateClientTriggerProduction(tasks, roundTrip, 609, catalog);
        Refuse(() => GameSceneEventBusiness.ValidateClientTriggerProduction(tasks, request with
            { Production = new(completionOperation, [produced with { ClientTrigger = source with { CallbackEvent = 661 } }]) }, 609, catalog));
        Refuse(() => GameSceneEventBusiness.ValidateClientTriggerProduction(CharacterQuestAssetState.Empty, request, 609, catalog));
        Refuse(() => GameSceneEventBusiness.ValidateClientTriggerProduction(tasks with { PendingClientTrigger = null }, request, 609, catalog));
        var persisted = CharacterQuestAssetStore.DecodePendingClientTrigger(CharacterQuestAssetStore.EncodePendingClientTrigger(tasks.PendingClientTrigger)!);
        var reloaded = (tasks with { SceneEventProgress = [], PendingClientTrigger = persisted }).Freeze().WithoutPendingAudits();
        Require(reloaded.PendingClientTrigger == source.ToPending(), "Save/reload or saved-history pruning lost the unfinished movie source.");
        var resumeFrames = GameSceneEventBusiness.PendingClientTriggerReadyFrames(persisted);
        Require(new PacketReader(resumeFrames[0]).U16() == 8155 && new PacketReader(resumeFrames[1]).U16() == 37838,
            "Recovery registered the callback before its movie, or replayed a whole event root.");
        var restoredSlot = new SceneNativeClientTriggerSlot(); restoredSlot.Restore(otherRoute, persisted);
        var restoredOperation = Guid.NewGuid();
        var restoredSource = restoredSlot.ReserveCompletion(restoredOperation, otherRoute, persisted.Token)!;
        Require(restoredSource.ToPending() == source.ToPending() && restoredSource.Binding == otherRoute,
            "Authenticated reentry changed the durable callback identity or retained old route authority.");
        var restoredRequest = request with { Binding = otherRoute, Production = new(completionOperation,
            [produced with { ClientTrigger = restoredSource }]) };
        GameSceneEventBusiness.ValidateClientTriggerProduction(reloaded, restoredRequest, 609, catalog);
        restoredSlot.SettleCompletion(restoredOperation, true); restoredSlot.Restore(otherRoute, persisted);
        Require(restoredSlot.ReserveCompletion(Guid.NewGuid(), otherRoute, persisted.Token) is null,
            "Repeated route Open re-armed an already consumed durable movie source.");
        slot.SettleCompletion(completionOperation, true);
        Require(slot.ReserveCompletion(Guid.NewGuid(), binding, source.Token) is null,
            "A duplicate native completion acquired another callback source.");
        var ending = catalog.GetForMap(609, 704).Graph!;
        Require(ending.Events[704].Branches.SelectMany(value => value.Actions)
            .OfType<SceneClientTriggerRegistration>().Single().EventId == 661, "Second movie callback closure changed.");
        var retiring = new SceneNativeClientTriggerSlot();
        retiring.ReserveMovie(movieOperation, binding, root, movie); retiring.SettleMovie(movieOperation, true);
        var retiredSource = retiring.ReserveRegistration(registrationOperation, binding, step, register, Allocate);
        retiring.SettleRegistration(registrationOperation, true); retiring.Retire();
        Require(retiring.ReserveCompletion(Guid.NewGuid(), binding, retiredSource.Token) is null,
            "A retired scene retained its old callback slot.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? "work/logs/20261018/quest-holy-city-completion");
        Directory.CreateDirectory(evidence);
        await File.WriteAllTextAsync(Path.Combine(evidence, "client-trigger-proposal.json"), JsonSerializer.Serialize(new
        {
            Register = 37838, Completion = 30079, Body = "u16 opaque token", CanonicalCallbacks = new[] { 613, 661 },
            BeforeCommitRejected = true, OriginalCommonReplay = true, AbortKeepsSource = true,
            ExactRouteAndIncarnation = true, UnknownAndDuplicateIgnored = true, SceneRetired = true,
            CanonicalGameSourceValidation = true, CrossServiceJsonRoundTrip = true,
            DurableColumnCodec = true, SameMovieOnlyRecovery = true, OriginalTokenAndCallbackPreserved = true,
            Boundary = "Detached production slot/codec/Game validator components; no PG, live owner, native playback or complete609 journey acceptance."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS native client-trigger slot/codec/Game canonical source admission (detached components; no live gameplay claim).");

        void Refuse(Action action)
        { try { action(); } catch (InvalidDataException) { return; } throw new InvalidDataException("Unqualified client-trigger input accepted."); }
    }
}
