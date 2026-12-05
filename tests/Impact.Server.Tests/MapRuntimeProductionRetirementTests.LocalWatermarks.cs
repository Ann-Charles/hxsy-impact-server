using System.Security.Cryptography;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class MapRuntimeProductionRetirementTests
{
    internal static async Task GameLocalSourceWatermarkProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the Game local source-watermark evidence directory."));
        Directory.CreateDirectory(evidence);
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        var owner = new CharacterOwnerIdentity(new(1, 1), game, 1, "local-watermark-component");
        var actor = new SceneActorIdentity(new("local-watermark-component", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        var binding = new MapRouteBinding(owner, actor, new(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone), 1, map, Guid.NewGuid());
        var inventory = new InventorySnapshot([new(0, 30)], []);
        const long capturedMapRevision = 8, laterGameBaselineRevision = 10, resultGameRevision = 11, projectionRevision = 4;
        var currentMap = MapAssetProjection.CreateView(CharacterInitialProfile.Create(4), inventory, capturedMapRevision);
        var laterGameBaseline = currentMap with { AssetRevision = laterGameBaselineRevision };
        var resultGame = currentMap with { AssetRevision = resultGameRevision };
        var qualified = new List<string>(); var negativeCount = 0;
        foreach (var kind in new[] { MapGameBusinessSourceKind.NativeInput, MapGameBusinessSourceKind.RecoveryTick })
        {
            var source = new MapGameBusinessRequest(Guid.NewGuid(), binding, kind == MapGameBusinessSourceKind.NativeInput ? 2 : 0,
                kind == MapGameBusinessSourceKind.NativeInput ? new byte[] { 1, 0 } : [],
                new(100, 100, 100, 1, 0, 1, 1, new(1, 1), SceneKnownEnchantState.KnownEmpty, [])
                { BeforeAssetRevision = capturedMapRevision }) { Kind = kind, SourceSequence = 1 };
            var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(source));
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var identity = new CommonOperationIdentity(source.OperationId, Guid.NewGuid(), owner, actor,
                new("map/gamebusiness", 1, 1, hash, bytes.LongLength), CommonConsistency.OrdinaryMemory, null);
            var participant = CommonParticipantIdentity.ForCharacter(owner);
            var plan = new CommonOperationPlan(identity, [participant]);
            var coordinator = new CommonOperationCoordinator(game);
            var journal = new CommonParticipantJournal(game);
            coordinator.Admit(plan, 1, bytes.LongLength);
            coordinator.RecordPrepared(game, journal.Prepare(plan, participant, 1, Guid.NewGuid(),
                laterGameBaselineRevision, hash, bytes.LongLength));
            var decision = coordinator.Decide(identity, Guid.NewGuid(), CommonDecisionKind.Commit);
            journal.ObserveDecision(game, decision, participant);
            coordinator.RecordApplied(game, journal.RecordApplied(identity, participant, resultGameRevision));
            var finalize = coordinator.DecideFinalize(identity, Guid.NewGuid());
            journal.ObserveFinalize(game, finalize, participant);
            var proof = coordinator.RecordFinalized(game, journal.RecordFinalized(identity, participant))!;
            var completed = coordinator.RecordCompletionConfirmed(game, journal.ConfirmCompletion(game, proof, participant));
            var reference = new MapGameBusinessSourceReference(source.OperationId, binding, source.SourceSequence,
                capturedMapRevision, identity.FixedProposal);
            var laterBaselineUpdate = MapAssetProjection.CreateUpdate(identity, laterGameBaseline, resultGame, projectionRevision);
            var frozenBad = new MapGameLocalCompletionRequest(reference, completed, laterBaselineUpdate);
            var frozenBytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(frozenBad));
            Reject(() => frozenBad.Validate(), "later Game baseline cannot become the original captured Map source");
            var bound = MapGameLocalCompletionRequest.BindSourceWatermark(identity, source, laterBaselineUpdate);
            Require(bound.ExpectedAssetRevision == capturedMapRevision && bound.AssetRevision == resultGameRevision
                && bound.ExpectedProjectionRevision == projectionRevision && bound.ProjectionRevision == projectionRevision,
                "Source binding changed the resulting Game watermark or Map facet revision.");
            var request = new MapGameLocalCompletionRequest(reference, completed, bound);
            request.Validate();
            var transported = ArchiveJson.DeserializeValue<MapGameLocalCompletionRequest>(ArchiveJson.ToElement(request));
            transported.Validate();
            var applied = MapAssetProjection.ApplyUpdate(currentMap, projectionRevision, identity, transported.Update);
            Require(applied.AssetRevision == resultGameRevision && MapAssetProjection.CombatInputsEqual(currentMap, applied),
                "A character-only source failed to advance its watermark or changed actual Map combat inputs.");
            Require(frozenBytes.AsSpan().SequenceEqual(ArchiveJson.Canonicalize(ArchiveJson.ToElement(frozenBad))),
                "Binding a new pre-admission candidate rewrote an already frozen completion body.");
            Reject(() => frozenBad.Validate(), "old frozen bad closure remains rejected rather than reinterpreted");
            Reject(() => MapGameLocalCompletionRequest.BindSourceWatermark(identity, source,
                laterBaselineUpdate with { AssetRevision = capturedMapRevision - 1 }), "result watermark behind original Map source");
            Reject(() => MapGameLocalCompletionRequest.BindSourceWatermark(identity, source,
                laterBaselineUpdate with { ExpectedAssetRevision = -1 }), "negative baseline");
            Reject(() => MapGameLocalCompletionRequest.BindSourceWatermark(identity, source,
                laterBaselineUpdate with { OperationId = Guid.NewGuid() }), "foreign root");
            Reject(() => MapGameLocalCompletionRequest.BindSourceWatermark(identity, source,
                laterBaselineUpdate with { Profile = currentMap.Profile }), "Map projection change");
            Reject(() => MapGameLocalCompletionRequest.BindSourceWatermark(identity, source,
                laterBaselineUpdate with { SceneChange = new() { CurrentHp = 1 } }), "Map HP mutation");
            Reject(() => (request with { Completed = completed with { CompletionConfirmed = [] } }).Validate(),
                "missing actual Game completion confirmation");
            qualified.Add(kind.ToString());
        }
        await File.WriteAllTextAsync(Path.Combine(evidence, "game-local-source-watermarks.json"), JsonSerializer.Serialize(new
        {
            SourceKinds = qualified, CapturedMapRevision = capturedMapRevision, LaterGameBaselineRevision = laterGameBaselineRevision,
            ResultGameRevision = resultGameRevision, ProjectionRevision = projectionRevision, NegativeChecks = negativeCount,
            OldFrozenBodyUnchangedAndRejected = true,
            Boundary = "Separated actual coordinator/journal terminal proofs, canonical JSON and Map projection application. No running Game/Map dispatcher, PG, login, pending-root recovery or dungeon completion claim."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS Game-local captured-source watermark binding, native/server prefix distinction, fixed-body preservation and strict terminal/scene gates; no PG/login.");

        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (Exception error) when (error is InvalidDataException or ServiceContractException) { negativeCount++; return; }
            throw new InvalidDataException("Game local source accepted " + reason + ".");
        }
    }
}
