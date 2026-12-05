using Impact.Service.Contracts;

namespace Impact.World.Operations;

// This is reservation metadata, not a gameplay transaction. The caller's
// character/scene turn installs the already fixed result and only then records
// Applied/Finalized. No business delegate, network wait or clock lives here.
public sealed class CommonParticipantJournal
{
    private sealed class Entry(CommonOperationPlan plan, CommonParticipantIdentity participant,
        long sequence, long bytes, long chargeBytes, CommonPreparedReceipt prepared)
    {
        internal readonly CommonOperationPlan Plan = plan;
        internal readonly CommonParticipantIdentity Participant = participant;
        internal readonly long Sequence = sequence;
        internal readonly long Bytes = bytes;
        internal readonly long ChargeBytes = chargeBytes;
        internal readonly CommonPreparedReceipt Prepared = prepared;
        internal CommonDecisionReceipt? Decision;
        internal CommonAppliedReceipt? Applied;
        internal CommonFinalizeDecision? Finalize;
        internal CommonFinalizedReceipt? Finalized;
        internal CommonAbortedReceipt? Aborted;
        internal CommonCompletionProof? Completion;
    }

    // A submission sequence is only owner-local and may name several actual
    // participants. Keep complete operation/participant keys, not sequence keys.
    private sealed class RetainedIndex
    {
        internal readonly HashSet<(Guid Operation, CommonParticipantIdentity Participant)> Prepared = [];
        internal readonly HashSet<(Guid Operation, CommonParticipantIdentity Participant)> Rejected = [];
        internal readonly int[] PreparedCounts = new int[2];
        internal bool IsEmpty => Prepared.Count == 0 && Rejected.Count == 0;
        internal void AddPrepared((Guid Operation, CommonParticipantIdentity Participant) key, int lane)
        { Prepared.Add(key); PreparedCounts[lane]++; }
        internal void RemovePrepared((Guid Operation, CommonParticipantIdentity Participant) key, int lane)
        { Prepared.Remove(key); PreparedCounts[lane]--; }
    }

    private readonly object gate = new();
    private readonly ServiceInstanceIdentity authority;
    private readonly CommonOperationLimits limits;
    private readonly Dictionary<(Guid Operation, CommonParticipantIdentity Participant), Entry> entries = [];
    private readonly Dictionary<CommonParticipantIdentity, Guid> reservations = [];
    private readonly Dictionary<(Guid Operation, CommonParticipantIdentity Participant), (CommonUnpreparedAbortSnapshot Snapshot, long Bytes, long ChargeBytes)> rejected = [];
    private readonly Dictionary<CharacterOwnerIdentity, RetainedIndex> byOwner = [];
    private readonly Dictionary<CommonParticipantIdentity, RetainedIndex> byParticipant = [];
    private readonly int[] preparedCounts = new int[2];
    private readonly Dictionary<CharacterOwnerIdentity, long> savedPrefixes = [];
    private readonly Dictionary<CharacterKey, long> retiredOwnerEpochs = [];
    private long retainedBytes;
    private long retainedControlBytes;
    private long retainedCompletionBytes;

    public CommonParticipantJournal(ServiceInstanceIdentity realAuthority, CommonOperationLimits? limits = null)
    {
        realAuthority.Validate();
        CommonInvariant.Require(realAuthority.Kind is ServiceKind.Game or ServiceKind.Map,
            "Only the actual Game/Map participant owns a journal.");
        authority = realAuthority; this.limits = limits ?? new(); this.limits.Validate();
    }

    public int Count { get { lock (gate) return entries.Count + rejected.Count; } }
    public long RetainedBytes { get { lock (gate) return retainedBytes + retainedControlBytes + retainedCompletionBytes; } }
    public bool HasConflict(CommonParticipantIdentity participant)
    { lock (gate) return reservations.ContainsKey(participant); }

    // The adapter holds its owner trim gate across this check, actual fixed
    // gameplay preparation and Prepare. A replay outside the saved/negative
    // window must never create a new real executor reservation first.
    public void RequirePreparationWindow(CommonOperationPlan plan, CommonParticipantIdentity participant, long ownerSubmitSequence)
    {
        CommonInvariant.Source(CommonInvariant.Authority(participant), authority);
        CommonInvariant.Require(plan.Participants.Contains(participant) && ownerSubmitSequence > 0,
            "Preparation window requires its original participant and positive owner sequence.");
        lock (gate)
        {
            var key = (plan.Identity.OperationId, participant);
            entries.TryGetValue(key, out var original);
            CommonInvariant.Require(!rejected.ContainsKey(key) && original?.Aborted is null,
                "An actual original Abort forbids another gameplay preparation.", ServiceContractError.IdentityConflict);
            if (original is not null)
            { CommonInvariant.Plan(original.Plan, plan); return; }
            CommonInvariant.Require(ownerSubmitSequence > savedPrefixes.GetValueOrDefault(plan.Identity.Owner)
                && plan.Identity.Owner.Epoch > retiredOwnerEpochs.GetValueOrDefault(plan.Identity.Owner.Key),
                "A saved or retired original operation cannot reserve a new gameplay executor.", ServiceContractError.IdentityConflict);
        }
    }

    // A Game-only terminal observation closes an actual source reservation;
    // Map does not become a participant or manufacture preparation receipts.
    // Reuse the same saved/retired fences before admitting observation work.
    public void RequireCharacterOnlyObservationWindow(CommonOperationPlan plan, long ownerSubmitSequence)
    {
        CommonInvariant.Source(plan.Identity.Actor.Scene.Authority, authority);
        CommonInvariant.Require(plan.IsCharacterOnly && plan.Participants[0] == CommonParticipantIdentity.ForCharacter(plan.Identity.Owner)
            && plan.Identity.Consistency == CommonConsistency.OrdinaryMemory
            && plan.CapacityClass == CommonOperationCapacityClass.Data && ownerSubmitSequence > 0,
            "A local observation preserves the original single Game participant and positive owner sequence.");
        lock (gate)
            CommonInvariant.Require(ownerSubmitSequence > savedPrefixes.GetValueOrDefault(plan.Identity.Owner)
                && plan.Identity.Owner.Epoch > retiredOwnerEpochs.GetValueOrDefault(plan.Identity.Owner.Key),
                "Saved or retired Game-only work cannot recreate a scene source executor.", ServiceContractError.IdentityConflict);
    }

    public CommonPreparedReceipt Prepare(CommonOperationPlan plan, CommonParticipantIdentity participant,
        long ownerSubmitSequence, Guid reservationId, long beforeRevision, string fixedResultHash, long reservedBytes)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(participant);
        CommonInvariant.Require(Enum.IsDefined(plan.CapacityClass), "Unknown common operation capacity class.");
        CommonInvariant.Source(CommonInvariant.Authority(participant), authority);
        CommonInvariant.Require(plan.Participants.Contains(participant), "Prepare requires an actual declared participant.");
        CommonInvariant.Require(ownerSubmitSequence > 0 && reservedBytes > 0,
            "Prepare requires the original positive caller reservation; metadata capacity is charged independently.");
        var prepared = new CommonPreparedReceipt(plan.Identity, participant, reservationId, beforeRevision, fixedResultHash);
        var chargeBytes = CommonOperationMetadataBudget.Estimate(plan);
        lock (gate)
        {
            var key = (plan.Identity.OperationId, participant);
            CommonInvariant.Require(!rejected.ContainsKey(key),
                "An original unprepared Abort tombstone prevents a delayed Prepare from taking a reservation.");
            if (entries.TryGetValue(key, out var replay))
            {
                CommonInvariant.Plan(replay.Plan, plan);
                CommonInvariant.Require(replay.Prepared == prepared && replay.Sequence == ownerSubmitSequence
                    && replay.Bytes == reservedBytes, "Replay cannot change the fixed preparation/reservation/sequence.",
                    ServiceContractError.IdentityConflict);
                return replay.Prepared;
            }
            CommonInvariant.Require(ownerSubmitSequence > savedPrefixes.GetValueOrDefault(plan.Identity.Owner),
                "A saved/retired operation cannot be prepared again with its old sequence.", ServiceContractError.IdentityConflict);
            CommonInvariant.Require(plan.Identity.Owner.Epoch > retiredOwnerEpochs.GetValueOrDefault(plan.Identity.Owner.Key),
                "A fenced old owner epoch cannot prepare on a retired scene.", ServiceContractError.IdentityConflict);
            if (reservations.ContainsKey(participant))
                throw new CommonOperationCapacityException("This participant has a conflicting unresolved reservation; unrelated participants remain admitted.");
            var completion = plan.CapacityClass == CommonOperationCapacityClass.Completion;
            var lane = completion ? 1 : 0;
            RequireLaneCapacity(lane, preparedCounts[lane], byOwner.GetValueOrDefault(plan.Identity.Owner)?.PreparedCounts[lane] ?? 0,
                completion ? retainedCompletionBytes : retainedBytes, chargeBytes);
            AddPreparedEntry(key, new(plan, participant, ownerSubmitSequence, reservedBytes, chargeBytes, prepared));
            reservations.Add(participant, plan.Identity.OperationId);
            return prepared;
        }
    }

    // Used only when the executor has proved this participant was not prepared.
    // It retains an Abort tombstone so a delayed admitted Prepare cannot arrive
    // after the coordinator has collected the participant's negative ack.
    public CommonAbortedReceipt RejectBeforePreparation(ServiceInstanceIdentity authenticatedGame,
        CommonDecisionReceipt abort, CommonParticipantIdentity participant, long ownerSubmitSequence, long reservedBytes)
    {
        ArgumentNullException.ThrowIfNull(abort); CommonInvariant.Source(authenticatedGame, abort.Plan.Identity.Owner.Authority);
        CommonInvariant.Source(CommonInvariant.Authority(participant), authority);
        CommonInvariant.Require(abort.Decision == CommonDecisionKind.Abort && abort.Plan.Participants.Contains(participant)
            && ownerSubmitSequence > 0 && reservedBytes > 0,
            "Unprepared rejection retains the unique Abort and exact original participant/sequence/budget.");
        var chargeBytes = CommonOperationMetadataBudget.Estimate(abort.Plan);
        lock (gate)
        {
            var key = (abort.Plan.Identity.OperationId, participant);
            CommonInvariant.Require(!entries.ContainsKey(key), "A prepared participant must execute its actual Abort retirement.");
            var receipt = new CommonAbortedReceipt(abort.Plan.Identity, participant, abort.DecisionId);
            if (rejected.TryGetValue(key, out var previous))
            {
                CommonInvariant.Plan(previous.Snapshot.Plan, abort.Plan);
                CommonInvariant.Require(previous.Snapshot.Aborted == receipt
                    && previous.Snapshot.OwnerSubmitSequence == ownerSubmitSequence && previous.Bytes == reservedBytes,
                    "Unprepared Abort cannot change on replay.", ServiceContractError.IdentityConflict);
                return previous.Snapshot.Aborted;
            }
            CommonInvariant.Require(ownerSubmitSequence > savedPrefixes.GetValueOrDefault(abort.Plan.Identity.Owner)
                && abort.Plan.Identity.Owner.Epoch > retiredOwnerEpochs.GetValueOrDefault(abort.Plan.Identity.Owner.Key),
                "A saved/fenced original operation must not be reconstructed as new work.");
            // Control tombstones use their own bounded reserve. A full data
            // journal cannot prevent Abort completion from retiring existing
            // work; the negative decision retains at most one fixed entry per
            // coordinator-admitted operation/participant.
            RequireLaneCapacity(2, rejected.Count, byOwner.GetValueOrDefault(abort.Plan.Identity.Owner)?.Rejected.Count ?? 0,
                retainedControlBytes, chargeBytes);
            AddRejectedEntry(key, new(abort.Plan, participant, ownerSubmitSequence, receipt), reservedBytes, chargeBytes);
            return receipt;
        }
    }

    public CommonParticipantSnapshot ObserveDecision(ServiceInstanceIdentity authenticatedGame,
        CommonDecisionReceipt decision, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(decision);
        CommonInvariant.Source(authenticatedGame, decision.Plan.Identity.Owner.Authority);
        lock (gate)
        {
            var entry = Find(decision.Plan.Identity, participant); CommonInvariant.Plan(entry.Plan, decision.Plan);
            if (entry.Decision is { } replay) replay.RequireSame(decision);
            else
            {
                CommonInvariant.Require(decision.Decision != CommonDecisionKind.Commit || decision.Prepared.Contains(entry.Prepared),
                    "Commit must name this exact original reservation/result/revision.");
                entry.Decision = decision;
            }
            return Snapshot(entry);
        }
    }

    public CommonAppliedReceipt RecordApplied(CommonOperationIdentity identity, CommonParticipantIdentity participant, long appliedRevision)
    {
        lock (gate)
        {
            var entry = Find(identity, participant);
            CommonInvariant.Require(entry.Decision is { Decision: CommonDecisionKind.Commit },
                "Only installation of the unique original Commit can be Applied.");
            var applied = new CommonAppliedReceipt(entry.Prepared, entry.Decision!.DecisionId, appliedRevision);
            if (entry.Applied is { } replay)
                CommonInvariant.Require(replay == applied, "Applied installation/revision cannot be repeated differently.", ServiceContractError.IdentityConflict);
            else entry.Applied = applied;
            return entry.Applied;
        }
    }

    public CommonParticipantSnapshot ObserveFinalize(ServiceInstanceIdentity authenticatedGame,
        CommonFinalizeDecision finalize, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(finalize);
        CommonInvariant.Source(authenticatedGame, finalize.Commit.Plan.Identity.Owner.Authority);
        lock (gate)
        {
            var entry = Find(finalize.Commit.Plan.Identity, participant);
            CommonInvariant.Require(entry.Decision is not null && entry.Applied is not null,
                "Finalize cannot skip the actual local Commit installation.");
            entry.Decision!.RequireSame(finalize.Commit);
            CommonInvariant.Require(finalize.Applied.Contains(entry.Applied!),
                "Finalize must include the exact local Applied receipt.");
            if (entry.Finalize is { } replay) replay.RequireSame(finalize);
            else entry.Finalize = finalize;
            return Snapshot(entry);
        }
    }

    public CommonFinalizedReceipt RecordFinalized(CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        lock (gate)
        {
            var entry = Find(identity, participant);
            CommonInvariant.Require(entry.Finalize is not null && entry.Applied is not null,
                "Finalized requires actual Applied and the unique Finalize decision.");
            entry.Finalized ??= new(entry.Applied!, entry.Finalize!.FinalizeId);
            // Keep the reservation. The peer may not have installed Finalize;
            // no dependent result/snapshot can consume this half completion.
            return entry.Finalized;
        }
    }

    public CommonCompletionConfirmedReceipt ConfirmCompletion(ServiceInstanceIdentity authenticatedGame,
        CommonCompletionProof completion, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(completion);
        CommonInvariant.Source(authenticatedGame, completion.Finalize.Commit.Plan.Identity.Owner.Authority);
        lock (gate)
        {
            var entry = Find(completion.Finalize.Commit.Plan.Identity, participant);
            CommonInvariant.Require(entry.Finalize is not null && entry.Finalized is not null,
                "Completion confirmation requires this participant's actual Finalized result.");
            entry.Finalize!.RequireSame(completion.Finalize);
            CommonInvariant.Require(completion.Finalized.Contains(entry.Finalized!),
                "Both-finalized proof must include the exact local receipt.");
            if (entry.Completion is { } replay)
                CommonInvariant.Require(replay.Finalized.Count == completion.Finalized.Count
                    && replay.Finalized.All(completion.Finalized.Contains),
                    "Completion replay cannot change the finalized set.", ServiceContractError.IdentityConflict);
            else
            {
                entry.Completion = completion;
                Release(entry);
            }
            return new(entry.Completion, participant);
        }
    }

    public CommonAbortedReceipt RecordAborted(CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        lock (gate)
        {
            var entry = Find(identity, participant);
            CommonInvariant.Require(entry.Decision is { Decision: CommonDecisionKind.Abort }
                && entry.Applied is null && entry.Completion is null,
                "Unknown or Commit cannot be released by timeout/Abort.");
            if (entry.Aborted is null)
            {
                entry.Aborted = new(identity, participant, entry.Decision!.DecisionId);
                Release(entry);
            }
            return entry.Aborted;
        }
    }

    public CommonParticipantSnapshot? Resolve(CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        lock (gate) return entries.ContainsKey((identity.OperationId, participant)) ? Snapshot(Find(identity, participant)) : null;
    }

    public CommonParticipantCapture Capture(CommonParticipantIdentity participant)
    {
        CommonInvariant.Source(CommonInvariant.Authority(participant), authority);
        lock (gate)
        {
            if (!byParticipant.TryGetValue(participant, out var index)) return new(participant, [], []);
            return new(participant, CommonInvariant.Freeze(index.Prepared.Select(key => entries[key])
                .OrderBy(e => e.Sequence).Select(Snapshot)),
                CommonInvariant.Freeze(index.Rejected.Select(key => rejected[key].Snapshot)
                    .OrderBy(value => value.OwnerSubmitSequence)));
        }
    }

    // Game sends this only after verifying the actual Archive Committed fixed
    // save. Not an RPC Queued/Received acknowledgement or lease-expiry signal.
    public void ConfirmSavedPrefix(ServiceInstanceIdentity authenticatedGame, CommonSavedPrefixReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt); CommonInvariant.Source(authenticatedGame, receipt.Owner.Authority);
        lock (gate)
        {
            CommonInvariant.Require(receipt.CommonCompletedPrefix >= savedPrefixes.GetValueOrDefault(receipt.Owner),
                "A saved common prefix cannot move backward.");
            var index = byOwner.GetValueOrDefault(receipt.Owner);
            var completed = index?.Prepared.Where(key => entries[key].Sequence <= receipt.CommonCompletedPrefix).ToArray() ?? [];
            CommonInvariant.Require(completed.All(key => entries[key].Completion is not null || entries[key].Aborted is not null),
                "A fixed save must not discard the only unresolved reservation/decision/strict root.");
            if (!savedPrefixes.ContainsKey(receipt.Owner) && savedPrefixes.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException("The retired owner-prefix budget is full; explicit owner fencing is required before cleanup.");
            foreach (var key in completed) RemovePreparedEntry(key);
            foreach (var key in index?.Rejected.Where(key => rejected[key].Snapshot.OwnerSubmitSequence
                <= receipt.CommonCompletedPrefix).ToArray() ?? []) RemoveRejectedEntry(key);
            savedPrefixes[receipt.Owner] = receipt.CommonCompletedPrefix;
        }
    }

    public void ForgetRetiredOwner(CommonRetirementSnapshot retirement)
    {
        ArgumentNullException.ThrowIfNull(retirement); var owner = retirement.Identity.Owner;
        CommonInvariant.Require(retirement.Phase == CommonRetirementPhase.FinalSaved
            && retirement.FinalSaved?.Owner == owner && retirement.SceneFence?.Actor == retirement.Identity.Actor
            && retirement.GameFence?.Owner == owner, "Participant cleanup requires both exact authority fences and final commitment.");
        lock (gate)
        {
            CommonInvariant.Require(!byOwner.TryGetValue(owner, out var index) || index.IsEmpty,
                "Participant cleanup cannot erase unresolved reservations or strict roots.");
            if (!retiredOwnerEpochs.ContainsKey(owner.Key) && retiredOwnerEpochs.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException("The retired character-epoch budget is full.");
            retiredOwnerEpochs[owner.Key] = Math.Max(retiredOwnerEpochs.GetValueOrDefault(owner.Key), owner.Epoch);
            savedPrefixes.Remove(owner);
        }
    }

    private void Release(Entry entry)
    {
        CommonInvariant.Require(reservations.TryGetValue(entry.Participant, out var operation)
            && operation == entry.Plan.Identity.OperationId, "The original reservation must still own its participant.");
        reservations.Remove(entry.Participant);
    }

    public void ForgetRejectedOwner(ServiceInstanceIdentity authenticatedGame, CommonRejectedOwnerRelease release)
    {
        CommonInvariant.RejectedOwner(release); var owner = release.Capture.Owner;
        CommonInvariant.Source(authenticatedGame, owner.Authority);
        lock (gate)
        {
            var index = byOwner.GetValueOrDefault(owner);
            var prepared = index?.Prepared.ToArray() ?? [];
            var negative = index?.Rejected.ToArray() ?? [];
            foreach (var key in prepared)
            {
                var entry = entries[key];
                CommonInvariant.Require(entry.Applied is null && entry.Aborted is { } receipt
                    && release.Capture.Operations.Any(operation => operation.Plan.Identity == entry.Plan.Identity
                        && operation.Aborted.Contains(receipt)), "A local unresolved reservation cannot be erased by rejected-owner cleanup.");
            }
            foreach (var key in negative)
            {
                var value = rejected[key];
                CommonInvariant.Require(release.Capture.Operations.Any(operation => operation.Plan.Identity == value.Snapshot.Plan.Identity
                    && operation.Aborted.Contains(value.Snapshot.Aborted)), "Rejected cleanup omitted a local negative decision.");
            }
            if (!retiredOwnerEpochs.ContainsKey(owner.Key) && retiredOwnerEpochs.Count >= limits.MaximumOperations)
                throw new CommonOperationCapacityException("The retired character-epoch budget is full.");
            CommonInvariant.Require(!reservations.ContainsKey(CommonParticipantIdentity.ForCharacter(owner))
                && !release.Capture.Operations.Any(operation => reservations.ContainsKey(CommonParticipantIdentity.ForActor(operation.Plan.Identity.Actor))),
                "The actual aborted participant must already have released its reservation.");
            foreach (var key in prepared) RemovePreparedEntry(key);
            foreach (var key in negative) RemoveRejectedEntry(key);
            retiredOwnerEpochs[owner.Key] = Math.Max(retiredOwnerEpochs.GetValueOrDefault(owner.Key), owner.Epoch);
            savedPrefixes.Remove(owner);
        }
    }

    // All additions/removals run under the same journal gate as the original
    // entries. Releasing an executor reservation deliberately retains these
    // indexes, counts and receipts until Archive confirmation or fenced cleanup.
    private void AddPreparedEntry((Guid Operation, CommonParticipantIdentity Participant) key, Entry entry)
    {
        var lane = PreparedLane(entry.Plan);
        entries.Add(key, entry);
        Index(byOwner, entry.Plan.Identity.Owner).AddPrepared(key, lane);
        Index(byParticipant, entry.Participant).AddPrepared(key, lane);
        preparedCounts[lane]++; AddPreparedBytes(entry.Plan, entry.ChargeBytes);
    }
    private void RemovePreparedEntry((Guid Operation, CommonParticipantIdentity Participant) key)
    {
        var entry = entries[key]; var lane = PreparedLane(entry.Plan);
        byOwner[entry.Plan.Identity.Owner].RemovePrepared(key, lane);
        byParticipant[entry.Participant].RemovePrepared(key, lane);
        entries.Remove(key); preparedCounts[lane]--; AddPreparedBytes(entry.Plan, -entry.ChargeBytes);
        RemoveEmptyIndexes(entry.Plan.Identity.Owner, entry.Participant);
    }
    private void AddRejectedEntry((Guid Operation, CommonParticipantIdentity Participant) key,
        CommonUnpreparedAbortSnapshot snapshot, long bytes, long chargeBytes)
    {
        rejected.Add(key, (snapshot, bytes, chargeBytes));
        Index(byOwner, snapshot.Plan.Identity.Owner).Rejected.Add(key);
        Index(byParticipant, snapshot.Participant).Rejected.Add(key);
        retainedControlBytes += chargeBytes;
    }
    private void RemoveRejectedEntry((Guid Operation, CommonParticipantIdentity Participant) key)
    {
        var value = rejected[key];
        byOwner[value.Snapshot.Plan.Identity.Owner].Rejected.Remove(key);
        byParticipant[value.Snapshot.Participant].Rejected.Remove(key);
        rejected.Remove(key); retainedControlBytes -= value.ChargeBytes;
        RemoveEmptyIndexes(value.Snapshot.Plan.Identity.Owner, value.Snapshot.Participant);
    }
    private void RemoveEmptyIndexes(CharacterOwnerIdentity owner, CommonParticipantIdentity participant)
    {
        if (byOwner[owner].IsEmpty) byOwner.Remove(owner);
        if (byParticipant[participant].IsEmpty) byParticipant.Remove(participant);
    }
    private static RetainedIndex Index<TKey>(Dictionary<TKey, RetainedIndex> values, TKey key) where TKey : notnull
    {
        if (!values.TryGetValue(key, out var index)) values.Add(key, index = new());
        return index;
    }
    private static int PreparedLane(CommonOperationPlan plan)
        => plan.CapacityClass == CommonOperationCapacityClass.Completion ? 1 : 0;

    private void AddPreparedBytes(CommonOperationPlan plan, long value)
    {
        if (plan.CapacityClass == CommonOperationCapacityClass.Completion) retainedCompletionBytes += value;
        else retainedBytes += value;
    }

    private void RequireLaneCapacity(int lane, int count, int ownerCount, long bytes, long chargeBytes)
    {
        if (count >= limits.MaximumOperations)
            throw new CommonOperationCapacityException($"Common participant metadata capacity: lane={lane}, reason=global-count, current={count}, limit={limits.MaximumOperations}.");
        if (ownerCount >= limits.MaximumOperationsPerOwner)
            throw new CommonOperationCapacityException($"Common participant metadata capacity: lane={lane}, reason=owner-count, current={ownerCount}, limit={limits.MaximumOperationsPerOwner}.");
        if (chargeBytes > limits.MaximumRetainedBytes - bytes)
            throw new CommonOperationCapacityException($"Common participant metadata capacity: lane={lane}, reason=metadata-bytes, current={bytes}, requested={chargeBytes}, limit={limits.MaximumRetainedBytes}.");
    }

    private Entry Find(CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        ArgumentNullException.ThrowIfNull(identity); ArgumentNullException.ThrowIfNull(participant);
        CommonInvariant.Source(CommonInvariant.Authority(participant), authority);
        CommonInvariant.Require(entries.TryGetValue((identity.OperationId, participant), out var entry),
            "The original participant reservation is unknown; retain recovery instead of assuming no execution.");
        entry!.Plan.Identity.RequireSame(identity); return entry;
    }

    private static CommonParticipantSnapshot Snapshot(Entry entry) => new(entry.Plan, entry.Participant,
        entry.Sequence, entry.Prepared, entry.Decision, entry.Applied, entry.Finalize,
        entry.Finalized, entry.Aborted, entry.Completion);
}
