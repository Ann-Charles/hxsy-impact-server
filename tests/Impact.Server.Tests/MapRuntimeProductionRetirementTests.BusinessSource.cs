using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static async Task VerifyBusinessSourceRouting(MapRuntime runtime, CommonFixture common,
        MapActorSeed seed, MapActorAdmission admission, SharedSceneInstance world, IGameConnection output, CancellationToken cancellationToken)
    {
        var binding = new MapRouteBinding(admission.Owner, admission.Actor, seed.Connection, 1,
            admission.Actor.Scene.Authority, Guid.NewGuid());
        var observed = 0;
        runtime.BindGameBusiness(binding, async source =>
        {
            var count = ++observed;
            Require(count <= 4 && source.SourceSequence == count && source.Binding == binding,
                "Actual Map business source lost its bound owner or physical source order.");
            var view = new MapAssetView(seed.Profile with { CurrentHp = source.Facts.CurrentHp },
                seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, source.Facts.BeforeAssetRevision + 1)
            { SceneEventProductionAllowance = seed.SceneEventProductionAllowance, RegisteredSkills = seed.RegisteredSkills };
            if (count >= 3)
                return await common.VerifyLocalBusinessSource(source, view, count + 1, count == 4, (MemoryOutput)output);
            common.VerifyBusinessSource(source, view, count + 1, rejectBeforePreparation: count == 2);
            return new MapGameBusinessResult(source.OperationId, true, false,
                "Actual Map source reference fixture completed its unique common Abort.", null);
        });
        await VerifyNativeInitialization(runtime, admission, world, (MemoryOutput)output, cancellationToken);
        PlayerBattleAttributeSnapshot? localBaseline = null;
        var lease = new ScenePlayerLease(admission.Actor.ActorId, admission.Actor.LeaseToken);
        for (var index = 0; index < 4; index++)
        {
            if (index == 2)
            {
                Require(world.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<bool>(true, 17, actor.MaxHp),
                    out _, memoryOnly: true), "The Game-only fixture could not set its actual latest Map HP.");
                localBaseline = world.ReadPlayerAttributes(lease);
            }
            using var prefix = ((MemoryOutput)output).BindInput(index + 1);
            Require(await runtime.ForwardGameBusinessAsync(binding, index + 1,
                new PacketWriter(GmChatPackets.RequestMessage).String("gm hp 77").Build()),
                "Actual Map did not retain its supported native business source.");
            if (index >= 2)
                Require(world.TryReadPlayerState(lease, out var player, out _) && player.CurrentHp == 17
                    && ReferenceEquals(localBaseline, world.ReadPlayerAttributes(lease)),
                    "A Game-only terminal publication replaced latest Map HP or rebuilt unchanged runtime attributes.");
        }
        Require(observed == 4, "Business reference checks did not run against both joint and Game-only terminal sources.");
        VerifyProjectionInsideResourceCallback(runtime, admission.Actor, world);
        await VerifyNativeDependencyIsolation(runtime, binding, world, (MemoryOutput)output, cancellationToken);
    }

    private static void VerifyBusinessSourcePreparation(MapCommonParticipantAdapter adapter, MapRuntime runtime,
        CommonOperationCoordinator coordinator, CommonParticipantJournal local,
        ServiceInstanceIdentity game, ServiceInstanceIdentity map, MapGameBusinessRequest source,
        MapAssetView view, long sequence, bool rejectBeforePreparation)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(source));
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var payload = new ServicePayloadIdentity("map/gamebusiness", 1, 1, hash, bytes.LongLength);
        var identity = new CommonOperationIdentity(source.OperationId, Guid.NewGuid(), source.Binding.Owner,
            source.Binding.Actor, payload, CommonConsistency.OrdinaryMemory, null);
        var character = CommonParticipantIdentity.ForCharacter(identity.Owner);
        var actor = CommonParticipantIdentity.ForActor(identity.Actor);
        var reference = new MapGameBusinessSourceReference(source.OperationId, source.Binding,
            source.SourceSequence, source.Facts.BeforeAssetRevision, payload);
        var transported = ArchiveJson.DeserializeValue<MapGameBusinessSourceReference>(ArchiveJson.ToElement(reference));
        Require(ReferenceEquals(runtime.ResolveGameBusinessSource(identity, transported), source),
            "Compact business reference did not resolve the actual retained Map source.");
        var unknownRoot = Guid.NewGuid();
        var unknownIdentity = new CommonOperationIdentity(unknownRoot, Guid.NewGuid(), identity.Owner,
            identity.Actor, payload, CommonConsistency.OrdinaryMemory, null);
        RejectBusinessSource(() => runtime.ResolveGameBusinessSource(unknownIdentity,
            reference with { OperationId = unknownRoot }), "unknown action root");
        var changedOwner = new CharacterOwnerIdentity(identity.Owner.Key, identity.Owner.Authority,
            identity.Owner.Epoch + 1, identity.Owner.Token);
        var changedActor = new SceneActorIdentity(identity.Actor.Scene, identity.Actor.ActorId,
            Guid.NewGuid(), Guid.NewGuid());
        var changedPayload = new ServicePayloadIdentity(payload.Schema, payload.SchemaVersion,
            payload.CanonicalizationVersion, ChangedHash(hash), payload.SerializedBytes);
        var changedSize = new ServicePayloadIdentity(payload.Schema, payload.SchemaVersion,
            payload.CanonicalizationVersion, hash, payload.SerializedBytes + 1);
        var changedSchema = new ServicePayloadIdentity("map/foreign", payload.SchemaVersion,
            payload.CanonicalizationVersion, hash, payload.SerializedBytes);
        var changes = new[]
        {
            reference with { OperationId = unknownRoot },
            reference with { SourceSequence = source.SourceSequence + 1 },
            reference with { BeforeAssetRevision = source.Facts.BeforeAssetRevision + 1 },
            reference with { FixedProposal = changedPayload },
            reference with { FixedProposal = changedSize },
            reference with { FixedProposal = changedSchema },
            reference with { Binding = Binding(owner: changedOwner) },
            reference with { Binding = Binding(sceneActor: changedActor) },
            reference with { Binding = Binding(connection: source.Binding.Connection with { ConnectionGeneration = Guid.NewGuid() }) },
            reference with { Binding = Binding(route: source.Binding.RouteGeneration + 1) },
            reference with { Binding = Binding(entry: Guid.NewGuid()) }
        };
        foreach (var changed in changes)
            RejectBusinessSource(() => runtime.ResolveGameBusinessSource(identity, changed),
                "changed source identity, binding, source sequence, revision or canonical proposal");
        var badIdentity = new CommonOperationIdentity(identity.OperationId, identity.CommandId, identity.Owner,
            identity.Actor, changedPayload, identity.Consistency, identity.DurableRoot);
        RejectBusinessSource(() => runtime.ResolveGameBusinessSource(badIdentity, reference),
            "changed coordinator proposal hash");
        Require(ReferenceEquals(runtime.ResolveGameBusinessSource(identity, transported), source),
            "Rejected compact source observations replaced or consumed the original Map source.");

        var plan = new CommonOperationPlan(identity, [character, actor]);
        var baseline = MapAssetProjection.Freeze(view with { AssetRevision = source.Facts.BeforeAssetRevision });
        var update = MapAssetProjection.CreateUpdate(identity, baseline, view, 0);
        var preparation = new MapCommonPrepareRequest(plan, sequence, MapCommonKind.GameBusiness,
            BusinessSource: rejectBeforePreparation ? reference with { SourceSequence = source.SourceSequence + 1 } : reference)
            { AssetUpdate = update };
        RejectBusinessSource(() => runtime.PrepareGameBusinessResult(identity, reference,
            update with { ExpectedProjectionRevision = 1 }), "changed current projection baseline");
        coordinator.Admit(plan, sequence, bytes.LongLength);
        if (!rejectBeforePreparation)
        {
            var prepared = local.Prepare(plan, character, sequence, Guid.NewGuid(), source.Facts.BeforeAssetRevision, hash, bytes.LongLength);
            coordinator.RecordPrepared(game, prepared);
            var actual = adapter.Prepare(game, preparation);
            coordinator.RecordPrepared(map, actual);
            Require(adapter.Prepare(game, ArchiveJson.DeserializeValue<MapCommonPrepareRequest>(ArchiveJson.ToElement(preparation))) == actual,
                "Actual Map reference preparation replay changed its fixed reservation/result.");
            foreach (var changed in changes)
                RejectBusinessSource(() => adapter.Prepare(game, preparation with { BusinessSource = changed }),
                    "changed exact prepared source on replay");
        }
        else
            Require(adapter.TryPrepare(game, preparation) is { Prepared: null, RejectedBeforePreparation: true },
                "A changed business source sequence acquired a live prepared capability.");
        var abort = coordinator.Decide(identity, Guid.NewGuid(), CommonDecisionKind.Abort);
        if (!rejectBeforePreparation)
        {
            local.ObserveDecision(game, abort, character);
            coordinator.RecordAborted(game, local.RecordAborted(identity, character));
        }
        else
        {
            coordinator.RecordAborted(game, local.RejectBeforePreparation(game, abort, character, sequence, bytes.LongLength));
            RejectBusinessSource(() => adapter.Decide(game, new(abort, actor) { OwnerSubmitSequence = sequence }),
                "missing original unprepared Abort source");
            RejectBusinessSource(() => adapter.Decide(game, new(abort, actor)
                { OwnerSubmitSequence = sequence, OriginalPreparation = preparation with { BusinessSource = reference } }),
                "changed original unprepared Abort source reference");
        }
        var decision = new MapCommonDecisionRequest(abort, actor)
            { OwnerSubmitSequence = sequence, OriginalPreparation = preparation };
        var result = adapter.Decide(game, decision);
        Require(result.Aborted is not null && result.Applied is null && adapter.Decide(game, decision) == result,
            "Exact original compact business source did not finish its unique idempotent Abort.");
        coordinator.RecordAborted(map, result.Aborted!);
        Require(runtime.ResolveGameBusinessSource(identity, reference) == source,
            "Common Abort changed the retained actual source body or borrowed another action.");

        MapRouteBinding Binding(CharacterOwnerIdentity? owner = null, SceneActorIdentity? sceneActor = null,
            GatewayConnectionIdentity? connection = null, long? route = null, Guid? entry = null)
            => new(owner ?? source.Binding.Owner, sceneActor ?? source.Binding.Actor,
                connection ?? source.Binding.Connection, route ?? source.Binding.RouteGeneration,
                source.Binding.Map, entry ?? source.Binding.EntryOperationId);
    }

    private static void RejectBusinessSource(Action execute, string dimension)
    {
        try { execute(); }
        catch (Exception error) when (error is InvalidDataException or ServiceContractException) { return; }
        throw new InvalidOperationException("Map accepted " + dimension + " instead of its actual retained business source.");
    }
}
