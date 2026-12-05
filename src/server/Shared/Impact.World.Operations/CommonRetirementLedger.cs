using Impact.Service.Contracts;

namespace Impact.World.Operations;

// A retiring route remains tied to both original authorities. Missing captures
// or confirmed process loss mean RecoveryRequired, not fabricated final HP,
// automatic Abort or authorization for a replacement incarnation.
public sealed class CommonRetirementLedger
{
    private sealed class Entry(CommonRetirementIdentity identity)
    {
        internal readonly CommonRetirementIdentity Identity = identity;
        internal CommonOwnerCapture? Game;
        internal CommonSceneRetirementCapture? Map;
        internal CommonSceneFenceEvidence? SceneFence;
        internal CommonGameFenceEvidence? GameFence;
        internal CommonSavedPrefixReceipt? FinalSaved;
        internal long AcceptedEvents;
    }

    private readonly object gate = new();
    private readonly ServiceInstanceIdentity game;
    private readonly int maximumRetirements;
    private readonly Dictionary<Guid, Entry> entries = [];

    public CommonRetirementLedger(ServiceInstanceIdentity realGame, int maximumRetirements = 512)
    {
        realGame.RequireKind(ServiceKind.Game);
        if (maximumRetirements < 1) throw new ArgumentOutOfRangeException(nameof(maximumRetirements));
        game = realGame; this.maximumRetirements = maximumRetirements;
    }

    public CommonRetirementSnapshot Begin(CommonRetirementIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity); CommonInvariant.Source(identity.Owner.Authority, game);
        lock (gate)
        {
            if (entries.TryGetValue(identity.RetirementId, out var replay))
            {
                CommonInvariant.Require(replay.Identity == identity,
                    "Retirement replay must retain its owner, actor incarnation and route.", ServiceContractError.IdentityConflict);
                return Snapshot(replay);
            }
            if (entries.Values.Any(e => e.Identity.Owner == identity.Owner && e.FinalSaved is null))
                throw new CommonOperationCapacityException("This exact owner already has an unresolved retirement.");
            if (entries.Count >= maximumRetirements)
                throw new CommonOperationCapacityException("Retirement metadata capacity is full; existing recovery entries must not be discarded.");
            var entry = new Entry(identity); entries.Add(identity.RetirementId, entry); return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot RecordGameCapture(ServiceInstanceIdentity authenticatedGame,
        CommonRetirementIdentity identity, CommonOwnerCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture); CommonInvariant.Source(authenticatedGame, identity.Owner.Authority);
        CommonInvariant.Require(capture.Owner == identity.Owner && capture.ArchiveSavedPrefix >= 0
            && capture.ArchiveSavedPrefix <= capture.CommonCompletedPrefix
            && capture.CommonCompletedPrefix <= capture.AdmittedPrefix,
            "Game retirement captures exact admitted/completed/Archive prefixes for the same acquired owner.");
        CommonInvariant.Require(capture.Operations.All(op => op.Plan.Identity.Owner == identity.Owner
            && op.OwnerSubmitSequence > capture.ArchiveSavedPrefix && op.OwnerSubmitSequence <= capture.AdmittedPrefix)
            && capture.Operations.Select(op => op.OwnerSubmitSequence).Distinct().Count() == capture.Operations.Count,
            "Game capture cannot swap owner identities or omit duplicated sequence conflicts.");
        CommonInvariant.Require(capture.Operations.Count == capture.AdmittedPrefix - capture.ArchiveSavedPrefix,
            "Game capture must retain every unconfirmed operation, including unresolved strict roots.");
        lock (gate)
        {
            var entry = Find(identity);
            if (entry.Game is { } previous)
                CommonInvariant.Require(capture.AdmittedPrefix == previous.AdmittedPrefix
                    && capture.CommonCompletedPrefix >= previous.CommonCompletedPrefix
                    && capture.ArchiveSavedPrefix >= previous.ArchiveSavedPrefix,
                    "Retirement cannot admit more commands or regress a captured prefix.");
            entry.Game = capture; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot RecordMapCapture(ServiceInstanceIdentity authenticatedMap,
        CommonSceneRetirementCapture capture, CommonSceneFenceEvidence liveRetirementEvidence)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(liveRetirementEvidence);
        CommonInvariant.Source(authenticatedMap, capture.Identity.Actor.Scene.Authority);
        CommonInvariant.Require(liveRetirementEvidence.Kind == CommonFenceEvidenceKind.ActorRetired
            && liveRetirementEvidence.Actor == capture.Identity.Actor
            && liveRetirementEvidence.Verifier == authenticatedMap,
            "A live capture requires the actual original Map's actor-retirement fence.");
        CommonInvariant.Require(capture.Operations.Operations.All(op => op.Participant == capture.Operations.Participant
            && op.Plan.Identity.Owner == capture.Identity.Owner),
            "Map capture must preserve the original owner and actor participant snapshots.");
        CommonInvariant.Require((capture.Operations.RejectedBeforePrepare ?? Array.Empty<CommonUnpreparedAbortSnapshot>())
            .All(op => op.Participant == capture.Operations.Participant && op.Plan.Identity.Owner == capture.Identity.Owner),
            "Map negative preparations must preserve their exact original owner and actor.");
        lock (gate)
        {
            var entry = Find(capture.Identity);
            if (entry.Map is { } previous)
                CommonInvariant.Require(capture.FixedState == previous.FixedState
                    && capture.AcceptedInputPrefix == previous.AcceptedInputPrefix
                    && capture.NaturalEventPrefix == previous.NaturalEventPrefix,
                    "Retirement cannot recapture another HP/state/input/event result.", ServiceContractError.IdentityConflict);
            if (entry.SceneFence is { } oldFence)
                CommonInvariant.Require(oldFence == liveRetirementEvidence,
                    "The original retirement fence evidence cannot change.", ServiceContractError.IdentityConflict);
            entry.Map = capture; entry.SceneFence = liveRetirementEvidence; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot ConfirmNaturalEventPrefix(ServiceInstanceIdentity authenticatedGame,
        CommonRetirementIdentity identity, long gameAcceptedPrefix)
    {
        CommonInvariant.Source(authenticatedGame, identity.Owner.Authority);
        lock (gate)
        {
            var entry = Find(identity);
            CommonInvariant.Require(entry.Map is not null && gameAcceptedPrefix >= entry.AcceptedEvents
                && gameAcceptedPrefix <= entry.Map.NaturalEventPrefix,
                "Natural-event acknowledgement is the original source's exact Game-accepted prefix.");
            entry.AcceptedEvents = gameAcceptedPrefix; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot ConfirmSceneProcessFence(ServiceInstanceIdentity trustedLifecycleVerifier,
        CommonRetirementIdentity identity, CommonSceneFenceEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        CommonInvariant.Source(trustedLifecycleVerifier, evidence.Verifier);
        CommonInvariant.Require(evidence.Kind == CommonFenceEvidenceKind.ConfirmedProcessExit
            && evidence.Actor == identity.Actor,
            "Process recovery needs actual old Map process-exit and permanent scene-epoch evidence.");
        lock (gate)
        {
            var entry = Find(identity);
            if (entry.SceneFence is { } previous)
                CommonInvariant.Require(previous == evidence, "An existing scene fence cannot be replaced.", ServiceContractError.IdentityConflict);
            entry.SceneFence = evidence; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot ConfirmGameFence(ServiceInstanceIdentity trustedVerifier,
        CommonRetirementIdentity identity, CommonGameFenceEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence); CommonInvariant.Source(trustedVerifier, evidence.Verifier);
        CommonInvariant.Require(evidence.Owner == identity.Owner,
            "The old asset writer fence must preserve its exact acquired owner/epoch.");
        lock (gate)
        {
            var entry = Find(identity);
            if (entry.GameFence is { } previous)
                CommonInvariant.Require(previous == evidence, "An existing Game fence cannot be replaced.", ServiceContractError.IdentityConflict);
            entry.GameFence = evidence; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot ConfirmFinalSave(ServiceInstanceIdentity authenticatedArchive,
        CommonRetirementIdentity identity, CommonSavedPrefixReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt); CommonInvariant.Source(authenticatedArchive, receipt.Archive);
        lock (gate)
        {
            var entry = Find(identity); var snapshot = Snapshot(entry);
            CommonInvariant.Require(snapshot.Phase is CommonRetirementPhase.Captured or CommonRetirementPhase.FinalSaved
                && receipt.Owner == identity.Owner
                && receipt.CommonCompletedPrefix == entry.Game!.AdmittedPrefix,
                "Final save cannot precede exact captures, all common completion and natural-event acceptance.");
            if (entry.FinalSaved is { } previous)
                CommonInvariant.Require(previous.Owner == receipt.Owner
                    && previous.CommonCompletedPrefix == receipt.CommonCompletedPrefix
                    && previous.AssetRevision == receipt.AssetRevision && previous.SaveRoot == receipt.SaveRoot
                    && previous.Archive.DeploymentId == receipt.Archive.DeploymentId,
                    "Final-save recovery must preserve the exact original committed prefix/root.", ServiceContractError.IdentityConflict);
            entry.FinalSaved ??= receipt; return Snapshot(entry);
        }
    }

    public CommonRetirementSnapshot? Resolve(CommonRetirementIdentity identity)
    { lock (gate) return entries.ContainsKey(identity.RetirementId) ? Snapshot(Find(identity)) : null; }

    // Removal requires proof that both the original scene and original asset
    // writer can no longer execute. It never turns an unresolved strict root
    // into Abort or constructs replacement scene state.
    public CommonRetirementSnapshot ConfirmRetired(CommonRetirementIdentity identity)
    {
        lock (gate)
        {
            var entry = Find(identity); var snapshot = Snapshot(entry);
            CommonInvariant.Require(snapshot.Phase == CommonRetirementPhase.FinalSaved
                && entry.SceneFence is not null && entry.GameFence is not null,
                "Both actual authority fences and exact final Archive commitment are required for retirement completion.");
            return snapshot;
        }
    }

    public void ForgetConfirmedRetirement(CommonRetirementIdentity identity)
    {
        lock (gate)
        {
            ConfirmRetired(identity); entries.Remove(identity.RetirementId);
        }
    }

    private Entry Find(CommonRetirementIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        CommonInvariant.Require(entries.TryGetValue(identity.RetirementId, out var entry),
            "The original retirement is unknown; absence is not proof of fencing.");
        CommonInvariant.Require(entry!.Identity == identity,
            "Retirement must retain both exact authorities, actor incarnation and route.", ServiceContractError.IdentityConflict);
        return entry;
    }

    private static CommonRetirementSnapshot Snapshot(Entry entry)
    {
        var phase = CommonRetirementPhase.AwaitingCaptures;
        if (entry.SceneFence is not null || entry.Game is not null || entry.Map is not null)
        {
            var settled = entry.Game is not null && entry.Map is not null && entry.SceneFence is not null
                && entry.Game.AdmittedPrefix == entry.Game.CommonCompletedPrefix
                && entry.Game.Operations.All(op => op.Progress.LastCertainPhase is CommonOperationPhase.Finalized or CommonOperationPhase.Aborted)
                && entry.Map.Operations.Operations.All(op => op.Completion is not null || op.Aborted is not null)
                && entry.AcceptedEvents == entry.Map.NaturalEventPrefix;
            phase = settled ? CommonRetirementPhase.Captured : CommonRetirementPhase.RecoveryRequired;
        }
        if (entry.FinalSaved is not null) phase = CommonRetirementPhase.FinalSaved;
        return new(entry.Identity, phase, entry.Game, entry.Map, entry.SceneFence, entry.FinalSaved,
            entry.AcceptedEvents, entry.GameFence);
    }
}
