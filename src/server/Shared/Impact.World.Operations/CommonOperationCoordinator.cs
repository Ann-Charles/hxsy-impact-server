using Impact.Service.Contracts;

namespace Impact.World.Operations;

// Only short metadata changes occur under gate. Gameplay installation, Archive
// waits and IPC run in their actual owner/executor, never inside this journal.
public sealed class CommonOperationCoordinator
{
    private sealed class Entry(CommonOperationPlan plan, long sequence, long bytes, long chargeBytes, bool rejectionOnly)
    {
        internal readonly CommonOperationPlan Plan = plan;
        internal readonly long Sequence = sequence;
        internal readonly long Bytes = bytes;
        internal readonly long ChargeBytes = chargeBytes;
        internal readonly bool RejectionOnly = rejectionOnly;
        internal CommonOperationProgress Progress = CommonOperationProgress.Admitted(plan.Identity)
            .Advance(CommonOperationPhase.Preparing);
        internal readonly Dictionary<CommonParticipantIdentity, CommonPreparedReceipt> Prepared = [];
        internal readonly Dictionary<CommonParticipantIdentity, CommonAppliedReceipt> Applied = [];
        internal readonly Dictionary<CommonParticipantIdentity, CommonFinalizedReceipt> Finalized = [];
        internal readonly Dictionary<CommonParticipantIdentity, CommonAbortedReceipt> Aborted = [];
        internal readonly Dictionary<CommonParticipantIdentity, CommonCompletionConfirmedReceipt> Confirmed = [];
        internal CommonDecisionReceipt? Decision;
        internal CommonFinalizeDecision? Finalize;
        internal CommonCompletionProof? Completion;
    }

    private sealed class OwnerState
    {
        internal long Admitted;
        internal long Completed;
        internal long Saved;
        internal readonly SortedDictionary<long, Guid> Operations = [];
        internal readonly int[] RetainedCounts = new int[3];
        internal CommonSavedPrefixReceipt? LastSave;
    }

    private readonly object gate = new();
    private readonly ServiceInstanceIdentity authority;
    private readonly CommonOperationLimits limits;
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly Dictionary<CharacterOwnerIdentity, OwnerState> owners = [];
    private readonly Dictionary<CharacterKey, CharacterOwnerIdentity> currentOwners = [];
    private readonly Dictionary<CharacterKey, long> retiredOwnerEpochs = [];
    private readonly int[] retainedCounts = new int[3];
    private long retainedBytes;
    private long retainedControlBytes;
    private long retainedCompletionBytes;

    public CommonOperationCoordinator(ServiceInstanceIdentity realGame, CommonOperationLimits? limits = null)
    {
        realGame.RequireKind(ServiceKind.Game); authority = realGame;
        this.limits = limits ?? new(); this.limits.Validate();
    }

    public int Count { get { lock (gate) return entries.Count; } }
    public long RetainedBytes { get { lock (gate) return retainedBytes + retainedControlBytes + retainedCompletionBytes; } }

    public CommonCoordinatorSnapshot Admit(CommonOperationPlan plan, long ownerSubmitSequence, long reservedBytes)
        => AdmitCore(plan, ownerSubmitSequence, reservedBytes, rejectionOnly: false);

    // An actor may already have a real reserved admission when data admission
    // fills. Independent bounded control capacity records its one negative
    // decision; this entry can never Commit or install gameplay.
    public CommonCoordinatorSnapshot AdmitForRejection(CommonOperationPlan plan, long ownerSubmitSequence, long reservedBytes)
        => AdmitCore(plan, ownerSubmitSequence, reservedBytes, rejectionOnly: true);

    private CommonCoordinatorSnapshot AdmitCore(CommonOperationPlan plan, long ownerSubmitSequence, long reservedBytes, bool rejectionOnly)
    {
        ArgumentNullException.ThrowIfNull(plan);
        CommonInvariant.Require(Enum.IsDefined(plan.CapacityClass), "Unknown common operation capacity class.");
        CommonInvariant.Source(plan.Identity.Owner.Authority, authority);
        CommonInvariant.Require(ownerSubmitSequence > 0 && reservedBytes > 0,
            "Admission requires its positive source sequence and original caller reservation identity.");
        var chargeBytes = CommonOperationMetadataBudget.Estimate(plan);
        lock (gate)
        {
            if (entries.TryGetValue(plan.Identity.OperationId, out var replay))
            {
                CommonInvariant.Plan(replay.Plan, plan);
                CommonInvariant.Require(replay.Sequence == ownerSubmitSequence && replay.Bytes == reservedBytes
                    && replay.RejectionOnly == rejectionOnly,
                    "A replay cannot alter its original sequence or reserved budget.", ServiceContractError.IdentityConflict);
                return Snapshot(replay);
            }
            var owner = owners.GetValueOrDefault(plan.Identity.Owner);
            CommonInvariant.Require(plan.Identity.Owner.Epoch > retiredOwnerEpochs.GetValueOrDefault(plan.Identity.Owner.Key)
                && (!currentOwners.TryGetValue(plan.Identity.Owner.Key, out var current) || current == plan.Identity.Owner),
                "The original role must be fully retired before another owner/epoch is admitted.", ServiceContractError.IdentityConflict);
            CommonInvariant.Require(ownerSubmitSequence == (owner?.Admitted ?? 0) + 1,
                "Admission must preserve this acquired owner's contiguous submission sequence.");
            var lane = CapacityLane(plan, rejectionOnly);
            if (retainedCounts[lane] >= limits.MaximumOperations)
                throw new CommonOperationCapacityException($"Common metadata capacity: lane={lane}, reason=global-count, current={retainedCounts[lane]}, limit={limits.MaximumOperations}.");
            if ((owner?.RetainedCounts[lane] ?? 0) >= limits.MaximumOperationsPerOwner)
                throw new CommonOperationCapacityException($"Common metadata capacity: lane={lane}, reason=owner-count, current={owner!.RetainedCounts[lane]}, limit={limits.MaximumOperationsPerOwner}.");
            if (owner is null && owners.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException($"Common metadata capacity: lane={lane}, reason=owner-registry, current={owners.Count}, limit={limits.MaximumOperations}.");
            if (chargeBytes > limits.MaximumRetainedBytes - LaneBytes(lane))
                throw new CommonOperationCapacityException($"Common metadata capacity: lane={lane}, reason=metadata-bytes, current={LaneBytes(lane)}, requested={chargeBytes}, limit={limits.MaximumRetainedBytes}.");
            owner ??= new(); owners[plan.Identity.Owner] = owner;
            currentOwners[plan.Identity.Owner.Key] = plan.Identity.Owner;
            var entry = new Entry(plan, ownerSubmitSequence, reservedBytes, chargeBytes, rejectionOnly);
            entries.Add(plan.Identity.OperationId, entry); owner.Operations.Add(ownerSubmitSequence, plan.Identity.OperationId);
            owner.Admitted = ownerSubmitSequence;
            AddRetained(owner, entry, 1);
            return Snapshot(entry);
        }
    }

    public CommonCoordinatorSnapshot RecordPrepared(ServiceInstanceIdentity authenticatedSource, CommonPreparedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        lock (gate)
        {
            var entry = Find(receipt.Identity); RequireParticipant(entry, authenticatedSource, receipt.Participant);
            if (entry.Prepared.TryGetValue(receipt.Participant, out var replay))
            {
                CommonInvariant.Require(replay == receipt, "A preparation's reservation/revision/fixed result cannot change.", ServiceContractError.IdentityConflict);
                return Snapshot(entry);
            }
            // A delayed Prepared after Abort remains observed metadata; it does
            // not undo Abort and still requires the original participant's ack.
            CommonInvariant.Require(entry.Decision is null || entry.Decision.Decision == CommonDecisionKind.Abort,
                "Commit cannot gain a participant preparation after its exact prepared set was fixed.");
            CommonInvariant.Require(entry.Progress.LastCertainPhase != CommonOperationPhase.Aborted,
                "A fully acknowledged Abort cannot accept a later new preparation.");
            entry.Prepared.Add(receipt.Participant, receipt);
            if (entry.Decision is null && entry.Prepared.Count == entry.Plan.Participants.Count)
                entry.Progress = entry.Progress.Advance(CommonOperationPhase.Prepared);
            return Snapshot(entry);
        }
    }

    public void ForgetRetiredOwner(CommonRetirementSnapshot retirement)
    {
        ArgumentNullException.ThrowIfNull(retirement);
        var owner = retirement.Identity.Owner; CommonInvariant.Source(owner.Authority, authority);
        CommonInvariant.Require(retirement.Phase == CommonRetirementPhase.FinalSaved
            && retirement.FinalSaved?.Owner == owner && retirement.SceneFence?.Actor == retirement.Identity.Actor
            && retirement.GameFence?.Owner == owner,
            "Owner cleanup requires the original both-authority fences and exact committed final save.");
        lock (gate)
        {
            if (owners.TryGetValue(owner, out var state))
                CommonInvariant.Require(state.Operations.Count == 0 && state.Saved == state.Admitted,
                    "Owner cleanup cannot erase any unresolved operation or unsaved strict root.");
            if (!retiredOwnerEpochs.ContainsKey(owner.Key) && retiredOwnerEpochs.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException("The retired character-epoch budget is full; admission must remain bounded.");
            retiredOwnerEpochs[owner.Key] = Math.Max(retiredOwnerEpochs.GetValueOrDefault(owner.Key), owner.Epoch);
            owners.Remove(owner);
            if (currentOwners.GetValueOrDefault(owner.Key) == owner) currentOwners.Remove(owner.Key);
        }
    }

    public void ForgetRejectedOwner(CommonRejectedOwnerRelease release)
    {
        CommonInvariant.RejectedOwner(release); var owner = release.Capture.Owner;
        CommonInvariant.Source(owner.Authority, authority);
        lock (gate)
        {
            CommonInvariant.Require(owners.TryGetValue(owner, out var state) && state.Admitted == release.Capture.AdmittedPrefix
                && state.Completed == state.Admitted && state.Saved == 0,
                "Rejected owner cleanup must match its actual local completed prefix.");
            foreach (var value in release.Capture.Operations)
            {
                var original = Find(value.Plan.Identity);
                CommonInvariant.Require(original.Progress.LastCertainPhase == CommonOperationPhase.Aborted
                    && original.Applied.Count == 0 && original.Aborted.Values.All(value.Aborted.Contains),
                    "Rejected cleanup must preserve the actual local negative receipt set.");
            }
            if (!retiredOwnerEpochs.ContainsKey(owner.Key) && retiredOwnerEpochs.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException("The retired character-epoch budget is full.");
            foreach (var id in state.Operations.Values.ToArray()) RemoveRetainedEntry(state, id);
            retiredOwnerEpochs[owner.Key] = Math.Max(retiredOwnerEpochs.GetValueOrDefault(owner.Key), owner.Epoch);
            owners.Remove(owner); currentOwners.Remove(owner.Key);
        }
    }

    public CommonDecisionReceipt Decide(CommonOperationIdentity identity, Guid decisionId,
        CommonDecisionKind decision, DurableCommitReference? verifiedArchiveCommit = null)
    {
        lock (gate)
        {
            var entry = Find(identity);
            CommonInvariant.Require(!entry.RejectionOnly || decision == CommonDecisionKind.Abort,
                "A before-preparation control reservation can only decide its unique Abort.");
            if (entry.Decision is { } replay)
            {
                var candidate = new CommonDecisionReceipt(entry.Plan, decisionId, decision, replay.Prepared, verifiedArchiveCommit);
                replay.RequireSame(candidate); return replay;
            }
            var result = new CommonDecisionReceipt(entry.Plan, decisionId, decision,
                CommonInvariant.Freeze(entry.Prepared.Values), verifiedArchiveCommit);
            entry.Progress = entry.Progress.Advance(decision == CommonDecisionKind.Commit
                ? CommonOperationPhase.CommitDecided : CommonOperationPhase.AbortDecided, verifiedArchiveCommit);
            entry.Decision = result; return result;
        }
    }

    public CommonCoordinatorSnapshot RecordApplied(ServiceInstanceIdentity authenticatedSource, CommonAppliedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        lock (gate)
        {
            var entry = Find(receipt.Prepared.Identity); RequireParticipant(entry, authenticatedSource, receipt.Prepared.Participant);
            CommonInvariant.Require(entry.Decision is { Decision: CommonDecisionKind.Commit }
                && entry.Decision.DecisionId == receipt.DecisionId
                && entry.Decision.Prepared.Contains(receipt.Prepared), "Applied requires the unique original Commit and exact reservation.");
            if (entry.Applied.TryGetValue(receipt.Prepared.Participant, out var replay))
                CommonInvariant.Require(replay == receipt, "Applied revision cannot change on replay.", ServiceContractError.IdentityConflict);
            else entry.Applied.Add(receipt.Prepared.Participant, receipt);
            if (entry.Applied.Count == entry.Plan.Participants.Count
                && entry.Progress.LastCertainPhase == CommonOperationPhase.CommitDecided)
                entry.Progress = entry.Progress.Advance(CommonOperationPhase.AppliedBoth);
            return Snapshot(entry);
        }
    }

    public CommonFinalizeDecision DecideFinalize(CommonOperationIdentity identity, Guid finalizeId)
    {
        lock (gate)
        {
            var entry = Find(identity);
            if (entry.Finalize is { } replay)
            {
                var candidate = new CommonFinalizeDecision(replay.Commit, finalizeId, replay.Applied);
                replay.RequireSame(candidate); return replay;
            }
            CommonInvariant.Require(entry.Decision is not null, "Finalize requires the original Commit.");
            var result = new CommonFinalizeDecision(entry.Decision!, finalizeId, CommonInvariant.Freeze(entry.Applied.Values));
            entry.Progress = entry.Progress.Advance(CommonOperationPhase.FinalizeDecided);
            entry.Finalize = result; return result;
        }
    }

    public CommonCompletionProof? RecordFinalized(ServiceInstanceIdentity authenticatedSource, CommonFinalizedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        lock (gate)
        {
            var entry = Find(receipt.Applied.Prepared.Identity);
            RequireParticipant(entry, authenticatedSource, receipt.Applied.Prepared.Participant);
            CommonInvariant.Require(entry.Finalize is not null && entry.Finalize.FinalizeId == receipt.FinalizeId
                && entry.Finalize.Applied.Contains(receipt.Applied), "Finalized requires the exact unique Finalize decision and applied result.");
            if (entry.Finalized.TryGetValue(receipt.Applied.Prepared.Participant, out var replay))
                CommonInvariant.Require(replay == receipt, "Finalized cannot change on replay.", ServiceContractError.IdentityConflict);
            else entry.Finalized.Add(receipt.Applied.Prepared.Participant, receipt);
            if (entry.Finalized.Count == entry.Plan.Participants.Count && entry.Completion is null)
            {
                entry.Completion = new(entry.Finalize!, CommonInvariant.Freeze(entry.Finalized.Values));
            }
            return entry.Completion;
        }
    }

    public CommonCoordinatorSnapshot RecordCompletionConfirmed(ServiceInstanceIdentity authenticatedSource,
        CommonCompletionConfirmedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        lock (gate)
        {
            var entry = Find(receipt.Completion.Finalize.Commit.Plan.Identity);
            RequireParticipant(entry, authenticatedSource, receipt.Participant);
            CommonInvariant.Require(entry.Completion is not null,
                "Completion confirmation requires every exact original Finalized receipt.");
            entry.Completion!.Finalize.RequireSame(receipt.Completion.Finalize);
            CommonInvariant.Require(entry.Completion.Finalized.Count == receipt.Completion.Finalized.Count
                && entry.Completion.Finalized.All(receipt.Completion.Finalized.Contains),
                "Completion confirmation changed the original finalized participant set.", ServiceContractError.IdentityConflict);
            entry.Confirmed[receipt.Participant] = receipt;
            if (entry.Confirmed.Count == entry.Plan.Participants.Count
                && entry.Progress.LastCertainPhase != CommonOperationPhase.Finalized)
            {
                entry.Progress = entry.Progress.Advance(CommonOperationPhase.Finalized);
                AdvanceCompleted(entry.Plan.Identity.Owner);
            }
            return Snapshot(entry);
        }
    }

    public CommonCoordinatorSnapshot RecordAborted(ServiceInstanceIdentity authenticatedSource, CommonAbortedReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        lock (gate)
        {
            var entry = Find(receipt.Identity); RequireParticipant(entry, authenticatedSource, receipt.Participant);
            CommonInvariant.Require(entry.Decision is { Decision: CommonDecisionKind.Abort }
                && entry.Decision.DecisionId == receipt.DecisionId, "Abort ack cannot cancel a Commit/unknown decision.");
            if (entry.Aborted.TryGetValue(receipt.Participant, out var replay))
                CommonInvariant.Require(replay == receipt, "Abort ack cannot change on replay.", ServiceContractError.IdentityConflict);
            else entry.Aborted.Add(receipt.Participant, receipt);
            if (entry.Aborted.Count == entry.Plan.Participants.Count
                && entry.Progress.LastCertainPhase != CommonOperationPhase.Aborted)
            {
                entry.Progress = entry.Progress.Advance(CommonOperationPhase.Aborted);
                AdvanceCompleted(entry.Plan.Identity.Owner);
            }
            return Snapshot(entry);
        }
    }

    public CommonCoordinatorSnapshot MarkResolving(CommonOperationIdentity identity)
    {
        lock (gate)
        {
            var entry = Find(identity);
            if (entry.Progress.LastCertainPhase is not (CommonOperationPhase.Finalized or CommonOperationPhase.Aborted))
                entry.Progress = entry.Progress.Advance(CommonOperationPhase.Resolving);
            return Snapshot(entry);
        }
    }

    // null is Unknown/possibly prefix-retired, never proof of non-execution.
    public CommonCoordinatorSnapshot? Resolve(CommonOperationIdentity identity)
    {
        lock (gate) return entries.ContainsKey(identity.OperationId) ? Snapshot(Find(identity)) : null;
    }

    public CommonOwnerCapture CaptureOwner(CharacterOwnerIdentity owner)
    {
        owner.Validate(); CommonInvariant.Source(owner.Authority, authority);
        lock (gate)
        {
            if (!owners.TryGetValue(owner, out var state)) return new(owner, 0, 0, 0, Array.Empty<CommonCoordinatorSnapshot>());
            return new(owner, state.Admitted, state.Completed, state.Saved,
                CommonInvariant.Freeze(state.Operations.Values.Select(id => Snapshot(entries[id]))));
        }
    }

    // Hot callers that only need the exact owner prefixes must not copy every
    // retained proposal and participant receipt merely to obtain three numbers.
    public (long AdmittedPrefix, long CommonCompletedPrefix, long ArchiveSavedPrefix) ReadOwnerPrefixes(CharacterOwnerIdentity owner)
    {
        owner.Validate(); CommonInvariant.Source(owner.Authority, authority);
        lock (gate) return owners.TryGetValue(owner, out var state)
            ? (state.Admitted, state.Completed, state.Saved) : (0, 0, 0);
    }

    public void ConfirmSavedPrefix(ServiceInstanceIdentity authenticatedArchive, CommonSavedPrefixReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt); authenticatedArchive.RequireKind(ServiceKind.Archive);
        CommonInvariant.Source(authenticatedArchive, receipt.Archive); CommonInvariant.Source(receipt.Owner.Authority, authority);
        lock (gate)
        {
            CommonInvariant.Require(owners.TryGetValue(receipt.Owner, out var state), "A save cannot confirm an unknown owner.");
            CommonInvariant.Require(receipt.CommonCompletedPrefix >= state!.Saved
                && receipt.CommonCompletedPrefix <= state.Completed,
                "Archive confirmation cannot skip a half-applied or unresolved common operation.");
            if (state.LastSave is { } last)
                CommonInvariant.Require(receipt.AssetRevision >= last.AssetRevision
                    && (receipt.CommonCompletedPrefix != last.CommonCompletedPrefix
                        || receipt.AssetRevision != last.AssetRevision || receipt.SaveRoot == last.SaveRoot),
                    "A matching saved prefix/revision cannot change its fixed save root.", ServiceContractError.IdentityConflict);
            foreach (var sequence in state.Operations.Keys.TakeWhile(seq => seq <= receipt.CommonCompletedPrefix).ToArray())
            {
                var id = state.Operations[sequence];
                RemoveRetainedEntry(state, id);
            }
            state.Saved = receipt.CommonCompletedPrefix; state.LastSave = receipt;
        }
    }

    // Positive completion and negative recovery each retain an independent
    // bounded lane. New data cannot consume the capacity that retires owners.
    private static int CapacityLane(CommonOperationPlan plan, bool rejectionOnly)
        => rejectionOnly ? 2 : plan.CapacityClass == CommonOperationCapacityClass.Completion ? 1 : 0;
    private long LaneBytes(int lane) => lane switch { 2 => retainedControlBytes, 1 => retainedCompletionBytes, _ => retainedBytes };
    private void AddRetained(OwnerState owner, Entry entry, int direction)
    {
        var lane = CapacityLane(entry.Plan, entry.RejectionOnly);
        retainedCounts[lane] += direction; owner.RetainedCounts[lane] += direction;
        AddLaneBytes(lane, direction * entry.ChargeBytes);
    }
    private void RemoveRetainedEntry(OwnerState owner, Guid operation)
    {
        var entry = entries[operation]; AddRetained(owner, entry, -1);
        entries.Remove(operation); owner.Operations.Remove(entry.Sequence);
    }
    private void AddLaneBytes(int lane, long value)
    {
        if (lane == 2) retainedControlBytes += value;
        else if (lane == 1) retainedCompletionBytes += value;
        else retainedBytes += value;
    }

    private Entry Find(CommonOperationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        CommonInvariant.Require(entries.TryGetValue(identity.OperationId, out var entry),
            "The original operation is unknown; do not infer Abort or resubmit a new ID.");
        entry!.Plan.Identity.RequireSame(identity); return entry;
    }

    private static void RequireParticipant(Entry entry, ServiceInstanceIdentity source, CommonParticipantIdentity participant)
    {
        CommonInvariant.Require(entry.Plan.Participants.Contains(participant), "A receipt names an undeclared participant.", ServiceContractError.IdentityConflict);
        CommonInvariant.Source(source, CommonInvariant.Authority(participant));
    }

    private void AdvanceCompleted(CharacterOwnerIdentity owner)
    {
        var state = owners[owner];
        while (state.Operations.TryGetValue(state.Completed + 1, out var id)
            && entries[id].Progress.LastCertainPhase is CommonOperationPhase.Finalized or CommonOperationPhase.Aborted)
            state.Completed++;
    }

    private static CommonCoordinatorSnapshot Snapshot(Entry entry) => new(entry.Plan, entry.Sequence, entry.Progress,
        CommonInvariant.Freeze(entry.Prepared.Values), entry.Decision, CommonInvariant.Freeze(entry.Applied.Values),
        entry.Finalize, CommonInvariant.Freeze(entry.Finalized.Values), CommonInvariant.Freeze(entry.Aborted.Values), entry.Completion,
        CommonInvariant.Freeze(entry.Confirmed.Values));
}
