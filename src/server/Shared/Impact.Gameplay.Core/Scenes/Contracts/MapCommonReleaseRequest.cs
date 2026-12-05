using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// The authenticated coordinator projects each actual confirmation only after
// checking its whole original completion. The single shared proof remains full.
public sealed record MapCommonCompletionConfirmation(CommonOperationIdentity Identity,
    CommonParticipantIdentity Participant, Guid FinalizeId, string CompletionHash);

public sealed record MapCommonReleaseRequest
{
    private readonly record struct VerifiedRelease(CommonCompletionProof Completion,
        IReadOnlyList<MapCommonCompletionConfirmation> Confirmations, CommonParticipantIdentity Participant);
    public CommonCompletionProof Completion { get; init; }
    public IReadOnlyList<MapCommonCompletionConfirmation> Confirmations { get; init; }
    public CommonParticipantIdentity Participant { get; init; }

    [JsonConstructor]
    public MapCommonReleaseRequest(CommonCompletionProof completion,
        IReadOnlyList<MapCommonCompletionConfirmation> confirmations, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(completion); ArgumentNullException.ThrowIfNull(confirmations);
        ArgumentNullException.ThrowIfNull(participant);
        Completion = completion; Confirmations = Array.AsReadOnly(confirmations.ToArray()); Participant = participant;
    }
    public MapCommonReleaseRequest(CommonCoordinatorSnapshot completed, CommonParticipantIdentity participant)
        : this(FromActualCompleted(completed, participant)) { }
    private MapCommonReleaseRequest(VerifiedRelease verified)
        : this(verified.Completion, verified.Confirmations, verified.Participant) { }
    public static MapCommonReleaseRequest FromCompleted(CommonCoordinatorSnapshot completed, CommonParticipantIdentity participant)
        => new(completed, participant);

    private static VerifiedRelease FromActualCompleted(CommonCoordinatorSnapshot completed, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(completed); ArgumentNullException.ThrowIfNull(participant);
        Require(completed.Progress.LastCertainPhase == CommonOperationPhase.Finalized && completed.Completion is not null,
            "Map release requires an actual fully confirmed coordinator operation.");
        var completion = completed.Completion!;
        var plan = completion.Finalize.Commit.Plan;
        Require(completed.Plan.Identity == plan.Identity && completed.Progress.Identity == plan.Identity
            && completed.Plan.CapacityClass == plan.CapacityClass
            && SameSet(completed.Plan.Participants, plan.Participants) && plan.Participants.Contains(participant),
            "Map release projection changed its actual owner, actor, plan or target participant.");
        Require(completed.Decision is not null && completed.Finalize is not null && completed.Aborted.Count == 0,
            "Map release projection lacks its actual Commit/Finalize or contains an Abort.");
        completion.Finalize.Commit.RequireSame(completed.Decision!);
        completion.Finalize.RequireSame(completed.Finalize!);
        Require(SameSet(completed.Prepared, completion.Finalize.Commit.Prepared)
            && SameSet(completed.Applied, completion.Finalize.Applied) && SameSet(completed.Finalized, completion.Finalized),
            "Map release projection changed its actual prepared/applied/finalized receipt set.");
        var durable = completion.Finalize.Commit.DurableCommit;
        Require(durable is null ? completed.Progress.DurableCommit is null
                : completed.Progress.DurableCommit is { } actualDurable && durable.SameDecisionAs(actualDurable),
            "Map release projection changed its verified durable decision.");
        Require(completed.CompletionConfirmed.Count == plan.Participants.Count
            && completed.CompletionConfirmed.Select(value => value.Participant).Distinct().Count() == plan.Participants.Count
            && completed.CompletionConfirmed.All(value => plan.Participants.Contains(value.Participant)),
            "Map release projection requires every actual unique participant confirmation.");
        foreach (var confirmed in completed.CompletionConfirmed) RequireSameCompletion(completion, confirmed.Completion);
        var hash = ProofHash(completion);
        // Declared participant order makes repeat projection deterministic,
        // regardless of the coordinator dictionary's insertion order.
        return new(completion, plan.Participants.Select(value =>
            new MapCommonCompletionConfirmation(plan.Identity, value, completion.Finalize.FinalizeId, hash)).ToArray(), participant);
    }

    // Recheck on the receiving side as with-records and incoming JSON are not
    // authority. Count alone never substitutes for the exact declared set.
    public void Validate()
    {
        Require(Completion is not null && Confirmations is not null && Participant is not null,
            "Map release is missing its closed proof, confirmations or participant.");
        var completion = Completion!; var confirmations = Confirmations!;
        var plan = completion.Finalize.Commit.Plan;
        Require(plan.Participants.Contains(Participant!) && confirmations.Count == plan.Participants.Count
            && confirmations.All(value => value is not null)
            && confirmations.Select(value => value.Participant).Distinct().Count() == plan.Participants.Count,
            "Map release requires every unique original participant confirmation.");
        var hash = ProofHash(completion);
        foreach (var confirmed in confirmations)
            Require(confirmed.Identity == plan.Identity && plan.Participants.Contains(confirmed.Participant)
                && confirmed.FinalizeId == completion.Finalize.FinalizeId && confirmed.CompletionHash == hash,
                "Map release confirmation changed its identity, participant, Finalize or complete proof.");
    }
    public static void RequireSameCompletion(CommonCompletionProof expected, CommonCompletionProof actual)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(actual);
        expected.Finalize.RequireSame(actual.Finalize);
        Require(SameSet(expected.Finalized, actual.Finalized), "Map release changed the exact finalized participant/result set.");
    }
    private static bool SameSet<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
        => left.Count == right.Count && left.Distinct().Count() == left.Count && right.Distinct().Count() == right.Count
            && left.All(right.Contains);
    private static string ProofHash(CommonCompletionProof proof)
        => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(proof)))).ToLowerInvariant();
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidDataException(message); }
}
