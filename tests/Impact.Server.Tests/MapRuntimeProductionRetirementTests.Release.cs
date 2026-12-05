using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static async Task VerifyReleaseRequiresLocalConfirmation(MapCommonParticipantAdapter adapter,
        ServiceInstanceIdentity game, CommonCompletionProof completion, CommonParticipantIdentity participant)
    {
        // A well-formed value from Game is not proof that this Map confirmed.
        var synthetic = CompactRelease(completion, participant);
        await RejectRelease(() => adapter.ReleaseAsync(game, synthetic),
            "Compact release published before the actual Map completion confirmation.");
    }

    private static async Task VerifyCompactRelease(MapCommonParticipantAdapter adapter, MapRuntime runtime,
        ServiceInstanceIdentity game, CommonCoordinatorSnapshot completed, CommonParticipantIdentity participant)
    {
        var original = MapCommonReleaseRequest.FromCompleted(completed, participant);
        var wire = ArchiveJson.ToElement(original);
        var compactBytes = ArchiveJson.Canonicalize(wire).LongLength;
        var expandedBytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(new { Completed = completed, Participant = participant })).LongLength;
        Require(!wire.TryGetProperty("completed", out _) && wire.TryGetProperty("completion", out _)
            && wire.TryGetProperty("confirmations", out _) && compactBytes * 2 < expandedBytes,
            "Compact release retained the coordinator snapshot or failed to remove its repeated proof graphs.");
        var request = ArchiveJson.DeserializeValue<MapCommonReleaseRequest>(wire);
        var identity = request.Completion.Finalize.Commit.Plan.Identity;
        var before = PublicationState();
        var first = request.Confirmations[0];
        var changedIdentity = new CommonOperationIdentity(identity.OperationId, Guid.NewGuid(), identity.Owner,
            identity.Actor, identity.FixedProposal, identity.Consistency, identity.DurableRoot);
        var foreignActor = new SceneActorIdentity(identity.Actor.Scene, identity.Actor.ActorId,
            Guid.NewGuid(), Guid.NewGuid());
        var changedFinalize = new CommonFinalizeDecision(request.Completion.Finalize.Commit,
            Guid.NewGuid(), request.Completion.Finalize.Applied);
        var changedProof = new CommonCompletionProof(changedFinalize, request.Completion.Finalized
            .Select(value => new CommonFinalizedReceipt(value.Applied, changedFinalize.FinalizeId)).ToArray());
        var substitutedProof = CompactRelease(changedProof, participant);
        var badRequests = new[]
        {
            request with { Confirmations = request.Confirmations.Skip(1).ToArray() },
            request with { Confirmations = request.Confirmations.Select(_ => first).ToArray() },
            request with { Confirmations = request.Confirmations.Select((value, index) => index == 0
                ? value with { Identity = changedIdentity } : value).ToArray() },
            request with { Confirmations = request.Confirmations.Select((value, index) => index == 0
                ? value with { FinalizeId = Guid.NewGuid() } : value).ToArray() },
            request with { Confirmations = request.Confirmations.Select((value, index) => index == 0
                ? value with { CompletionHash = ChangedHash(value.CompletionHash) } : value).ToArray() },
            request with { Participant = CommonParticipantIdentity.ForActor(foreignActor) },
            request with { Participant = CommonParticipantIdentity.ForCharacter(identity.Owner) },
            substitutedProof
        };
        foreach (var changed in badRequests)
        {
            await RejectRelease(() => adapter.ReleaseAsync(game, changed),
                "Compact release accepted a missing/duplicate confirmation, changed identity/finalize/hash or foreign participant.");
            Require(PublicationState() == before,
                "A rejected compact release changed actual Map publication or completion state.");
        }
        await RejectRelease(() => adapter.ReleaseAsync(Identity(ServiceKind.Game), request),
            "Compact release accepted a different authenticated Game incarnation.");
        await RejectRelease(() => Task.FromResult(MapCommonReleaseRequest.FromCompleted(completed with
            { CompletionConfirmed = completed.CompletionConfirmed.Skip(1).ToArray() }, participant)),
            "Compact release factory compressed a snapshot with a missing actual participant confirmation.");
        await RejectRelease(() => Task.FromResult(MapCommonReleaseRequest.FromCompleted(completed with
            { CompletionConfirmed = completed.CompletionConfirmed.Select(_ => completed.CompletionConfirmed[0]).ToArray() }, participant)),
            "Compact release factory compressed duplicate confirmations as a complete participant set.");
        await RejectRelease(() => Task.FromResult(MapCommonReleaseRequest.FromCompleted(completed with
            { CompletionConfirmed = completed.CompletionConfirmed.Select((value, index) => index == 0
                ? new CommonCompletionConfirmedReceipt(changedProof, value.Participant) : value).ToArray() }, participant)),
            "Compact release factory discarded a changed original confirmation proof.");
        Require(PublicationState() == before, "Rejected release source/factory validation published Map state.");

        await adapter.ReleaseAsync(game, request);
        var published = PublicationState();
        Require(published.Unresolved == before.Unresolved - 1,
            "Actual confirmed compact release did not retire its original unresolved operation.");
        await adapter.ReleaseAsync(game, ArchiveJson.DeserializeValue<MapCommonReleaseRequest>(wire));
        Require(PublicationState() == published,
            "A same-root compact release replay republished an actor or changed pending/completion state.");
        await RejectRelease(() => adapter.ReleaseAsync(game, substitutedProof),
            "A released root accepted a different internally consistent finalize/proof on replay.");
        Require(PublicationState() == published, "A changed completed release replay altered the already published result.");

        (int Active, int Pending, int Unresolved, int Operations) PublicationState()
            => (runtime.ActiveActorCount, runtime.PendingActorCount, adapter.Unresolved,
                adapter.Capture(identity.Actor).Operations.Count);
    }

    private static MapCommonReleaseRequest CompactRelease(CommonCompletionProof completion, CommonParticipantIdentity participant)
    {
        var identity = completion.Finalize.Commit.Plan.Identity;
        var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(completion)))).ToLowerInvariant();
        return new(completion, completion.Finalize.Commit.Plan.Participants.Select(value =>
            new MapCommonCompletionConfirmation(identity, value, completion.Finalize.FinalizeId, hash)).ToArray(), participant);
    }
    private static string ChangedHash(string value) => (value[0] == 'a' ? "b" : "a") + value[1..];
    private static async Task RejectRelease(Func<Task> execute, string message)
    {
        try { await execute(); }
        catch (Exception error) when (error is InvalidDataException or ServiceContractException) { return; }
        throw new InvalidOperationException(message);
    }
}
