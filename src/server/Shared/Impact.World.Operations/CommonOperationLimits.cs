using Impact.Service.Contracts;
using System.Diagnostics.CodeAnalysis;

namespace Impact.World.Operations;

public sealed record CommonOperationLimits(int MaximumOperations = 512,
    int MaximumOperationsPerOwner = 32, long MaximumRetainedBytes = 32 * 1024 * 1024)
{
    public static CommonOperationLimits ForOwners(int maximumOwners, int perOwner = 32,
        long maximumRetainedBytes = 32L * 1024 * 1024)
    {
        if (maximumOwners < 1 || perOwner is < 1 or > 32)
            throw new ArgumentOutOfRangeException(nameof(maximumOwners), "A declared owner population and a one-to-32 operation owner window are required.");
        var result = new CommonOperationLimits(checked(maximumOwners * perOwner), perOwner, maximumRetainedBytes);
        result.Validate(); return result;
    }
    public void Validate()
    {
        if (MaximumOperations < 1 || MaximumOperationsPerOwner < 1
            || MaximumOperationsPerOwner > MaximumOperations || MaximumRetainedBytes < 1024)
            throw new ArgumentOutOfRangeException(nameof(MaximumOperations));
    }
}

// Conservative retained metadata units, not serialized business payload size
// or a claim about exact CLR allocation. The journal stores identities and
// bounded receipt graphs; the actual asset/Map adapter separately reserves its
// complete before-images, mutations and request bodies. Allow independent DTO
// graphs from remote replies instead of assuming serializer reference sharing.
public static class CommonOperationMetadataBudget
{
    // A Map source observation retains identity/hash/sequence and one Task,
    // not the coordinator's phase/proof graph. Its in-flight request is charged
    // separately until that actual task has unwound, including failure.
    public static long EstimateSourceObservation(CommonOperationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return checked(2048L + 2L * (identity.Owner.Token.Length + identity.Actor.Scene.MapKey.Length
            + identity.FixedProposal.Schema.Length + identity.FixedProposal.CanonicalPayloadHash.Length + 64));
    }

    public static long Estimate(CommonOperationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        static long Text(string value) => checked((24L + value.Length * 2L + 7) / 8 * 8);
        static long Owner(CharacterOwnerIdentity value) => checked(176 + Text(value.Token));
        static long Actor(SceneActorIdentity value) => checked(224 + Text(value.Scene.MapKey));
        static long Participant(CommonParticipantIdentity value) => checked(64 + (value.Owner is { } owner ? Owner(owner) : Actor(value.Actor!.Value)));
        var identity = plan.Identity;
        var root = identity.DurableRoot is { } durable
            ? checked(128 + Text(durable.Kind) + Text(durable.StableId) + Text(durable.CanonicalPayloadHash)) : 0;
        var identityBytes = checked(256 + Owner(identity.Owner) + Actor(identity.Actor)
            + Text(identity.FixedProposal.Schema) + Text(identity.FixedProposal.CanonicalPayloadHash) + root);
        var count = plan.Participants.Count;
        var participants = plan.Participants.Select(Participant).ToArray();
        var planBytes = checked(192 + identityBytes + count * 16L + participants.Sum());
        var prepared = checked(192 + identityBytes + participants.Max() + 160);
        var applied = checked(96 + prepared);
        var finalized = checked(64 + applied);
        var decision = checked(192 + planBytes + count * (prepared + 16));
        var finalize = checked(128 + decision + count * (applied + 16));
        var completion = checked(128 + finalize + count * (finalized + 16));
        // The coordinator constructs its decision/finalize/completion from its
        // existing phase objects; their child references do not copy that graph.
        // Incoming confirmations may each carry a separately decoded full proof.
        var coordinator = checked(4096 + planBytes + count * (prepared + applied + finalized + 192)
            + 1024 + count * (completion + participants.Max() + 96));
        // A remote participant can retain separate decoded graphs at each
        // observed phase, while its own Applied/Finalized reuse its preparation.
        var participant = checked(4096 + planBytes + prepared + decision + finalize + completion + 1024);
        return Math.Max(coordinator, participant);
    }
}

public sealed class CommonOperationCapacityException(string diagnostic) : InvalidOperationException(diagnostic);

internal static class CommonInvariant
{
    internal static void Require([DoesNotReturnIf(false)] bool accepted, string diagnostic,
        ServiceContractError error = ServiceContractError.InvalidTransition)
    {
        if (!accepted) throw new ServiceContractException(error, diagnostic);
    }

    internal static ServiceInstanceIdentity Authority(CommonParticipantIdentity participant)
        => participant.Kind == CommonParticipantKind.Character
            ? participant.Owner!.Authority : participant.Actor!.Value.Scene.Authority;

    internal static void Source(ServiceInstanceIdentity actual, ServiceInstanceIdentity expected)
    {
        actual.Validate(); expected.Validate();
        Require(actual == expected, "The original authenticated service incarnation is required.",
            ServiceContractError.IdentityConflict);
    }

    internal static void Plan(CommonOperationPlan original, CommonOperationPlan replay)
    {
        original.Identity.RequireSame(replay.Identity);
        Require(original.CapacityClass == replay.CapacityClass && Enum.IsDefined(replay.CapacityClass)
            && original.Participants.Count == replay.Participants.Count
            && original.Participants.All(replay.Participants.Contains),
            "The declared participant set cannot change on replay.", ServiceContractError.IdentityConflict);
    }

    internal static IReadOnlyList<T> Freeze<T>(IEnumerable<T> values)
        => Array.AsReadOnly(values.ToArray());

    internal static void RejectedOwner(CommonRejectedOwnerRelease release)
    {
        var capture = release.Capture; var owner = capture.Owner;
        Require(release.AssetWriterRelease.Owner == owner
            && release.AssetWriterRelease.Kind == CommonGameFenceEvidenceKind.ReleasedByArchive
            && capture.AdmittedPrefix > 0 && capture.CommonCompletedPrefix == capture.AdmittedPrefix
            && capture.ArchiveSavedPrefix == 0 && capture.Operations.Count == capture.AdmittedPrefix,
            "An unpublished owner closure requires all original negative operations and actual Archive writer release.");
        foreach (var operation in capture.Operations)
            Require(operation.Plan.Identity.Owner == owner && operation.Decision is { Decision: CommonDecisionKind.Abort }
                && operation.Progress.LastCertainPhase == CommonOperationPhase.Aborted && operation.Applied.Count == 0
                && operation.Completion is null && operation.Decision.DurableCommit is null
                && operation.Aborted.Count == operation.Plan.Participants.Count
                && operation.Plan.Participants.All(participant => operation.Aborted.Any(receipt => receipt.Participant == participant
                    && receipt.Identity == operation.Plan.Identity && receipt.DecisionId == operation.Decision.DecisionId)),
                "A committed, applied, unknown or incompletely aborted owner cannot be discarded by rejection closure.");
    }
}
