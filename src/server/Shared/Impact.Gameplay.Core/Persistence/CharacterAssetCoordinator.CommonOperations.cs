using Impact.Service.Contracts;
using Impact.World.Operations;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record CharacterCommonAssetPreparation<T>(CommonPreparedReceipt Prepared,
    T Result, long BeforeAssetSequence);
public sealed class CharacterCommonSaveCandidate
{
    internal CharacterCommonSaveCandidate(CharacterAssetCoordinator coordinator, CharacterOwnerIdentity owner,
        long commonCompletedPrefix, CharacterAssetArchiveSaveEvidence evidence)
    { Coordinator = coordinator; Owner = owner; CommonCompletedPrefix = commonCompletedPrefix; Evidence = evidence; }
    internal CharacterAssetCoordinator Coordinator { get; }
    internal CharacterOwnerIdentity Owner { get; }
    public long CommonCompletedPrefix { get; }
    public CharacterAssetArchiveSaveEvidence Evidence { get; }
}

public sealed partial class CharacterAssetCoordinator
{
    private abstract class CommonAssetPending(CommonOperationPlan plan, CommonParticipantIdentity participant,
        long submitSequence, CharacterAssetSnapshot before, AssetIdentityReservation identities)
    {
        internal readonly CommonOperationPlan Plan = plan;
        internal readonly CommonParticipantIdentity Participant = participant;
        internal readonly long SubmitSequence = submitSequence;
        internal readonly CharacterAssetSnapshot Before = before;
        internal readonly AssetIdentityReservation Identities = identities;
        internal readonly TaskCompletionSource Released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CommonPreparedReceipt? Prepared;
        internal CommonAppliedReceipt? Applied;
        internal CommonCompletionConfirmedReceipt? Confirmed;
        internal long AppliedAssetSequence;
        internal bool Installed;
        internal long ReservedBytes;
        internal abstract bool Changed { get; }
        internal abstract void Install(CharacterAssetCoordinator owner, Entry entry);
    }

    private sealed class CommonAssetPending<T>(CommonOperationPlan plan, CommonParticipantIdentity participant,
        long submitSequence, CharacterAssetSnapshot before, AssetIdentityReservation identities,
        CharacterAssetMutation<T> mutation) : CommonAssetPending(plan, participant, submitSequence, before, identities)
    {
        internal readonly CharacterAssetMutation<T> Mutation = mutation;
        internal override bool Changed => Mutation.Changed;
        internal override void Install(CharacterAssetCoordinator owner, Entry entry)
        {
            var effective = !ReferenceEquals(entry.Quests, Before.Quests) && Mutation.Quests is not null
                ? Mutation with { Quests = Mutation.Quests.ReconcileAcknowledged(Before.Quests, entry.Quests) }
                : Mutation;
            owner.AcceptFixedMutation(entry, effective, Identities);
        }
    }

    private readonly object commonJournalGate = new();
    private CommonParticipantJournal? commonJournal;
    private ServiceInstanceIdentity? commonAuthority;

    // The protocol journal retains small evidence for each owner's bounded
    // window. Complete before/after assets remain charged to their real entry.
    public CommonOperationLimits CommonCapacityLimits => CommonOperationLimits.ForOwners(options.MaximumCharacters,
        Math.Min(32, options.MaximumPendingOperations), options.MaximumRetainedAssetBytes);

    private CommonParticipantJournal CommonJournal(ServiceInstanceIdentity realGame)
    {
        realGame.RequireKind(ServiceKind.Game);
        lock (commonJournalGate)
        {
            if (commonAuthority is { } actual && actual != realGame)
                throw new CharacterAssetVersionConflictException("The asset coordinator cannot impersonate another Game incarnation.");
            commonAuthority ??= realGame;
            return commonJournal ??= new(realGame, CommonCapacityLimits);
        }
    }

    public CharacterOwnerIdentity? CaptureCommonOwner(ServiceInstanceIdentity realGame, long account, long character)
    {
        realGame.RequireKind(ServiceKind.Game);
        if (!entries.TryGetValue(character, out var entry) || entry.Account != account) return null;
        lock (Gate(entry))
        {
            if (!entry.Loaded || entry.Retired || entry.Epoch <= 0) return null;
            RequireAuthority(entry);
            return new(new(account, character), realGame, entry.Epoch, entry.Token);
        }
    }

    public long EstimateCommonPreparationBytes(CharacterOwnerIdentity owner)
    {
        owner.Validate(); var entry = RequireExistingCommonEntry(owner);
        lock (Gate(entry))
        {
            RequireCommonOwner(entry, owner, owner.Authority);
            var state = StateSize(entry.Inventory!, entry.Profile!, entry.Recovery) + QuestSize(entry.Quests)
                + AppearanceSize(entry.Appearance);
            return checked(state.Bytes * 2 + 4096);
        }
    }

    public CharacterCommonAssetPreparation<T> PrepareCommonMutation<T>(ServiceInstanceIdentity realGame,
        CommonOperationPlan plan, long ownerSubmitSequence,
        Func<CharacterAssetMutationContext, CharacterAssetMutation<T>> calculate,
        Func<CharacterAssetMutation<T>, string> fixedResultHash, long reservedBytes)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(calculate);
        ArgumentNullException.ThrowIfNull(fixedResultHash);
        var proposal = PlanCommonMutation(realGame, plan.Identity, calculate, mutation => (fixedResultHash(mutation), 0));
        RequireCommonProposalCapacity(realGame, proposal, plan.CapacityClass, reservedBytes);
        return PrepareFixedCommonMutation(realGame, plan, ownerSubmitSequence, proposal, reservedBytes);
    }

    public CommonAppliedReceipt ApplyCommonMutation(ServiceInstanceIdentity realGame, CommonDecisionReceipt commit)
    {
        using var memory = EnterMemoryBoundary();
        var owner = commit.Plan.Identity.Owner; var journal = CommonJournal(realGame);
        var entry = RequireExistingCommonEntry(owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, owner, realGame);
            var pending = RequireCommonPending(entry, commit.Plan.Identity);
            journal.ObserveDecision(realGame, commit, pending.Participant);
            if (commit.Decision != CommonDecisionKind.Commit)
                throw new InvalidOperationException("ApplyCommonMutation requires the unique Commit; use the original Abort entrance for rejection.");
            if (!pending.Installed)
            {
                if (entry.Sequence != pending.Before.LocalSequence)
                    throw new CharacterAssetVersionConflictException("The common proposal's asset revision changed before Commit.");
                if (pending.Changed) commands.RequireMemoryAcceptanceAvailable(entry.Account, entry.Character);
                pending.Install(this, entry); pending.Installed = true; pending.AppliedAssetSequence = entry.Sequence;
            }
            pending.Applied ??= journal.RecordApplied(commit.Plan.Identity, pending.Participant, pending.AppliedAssetSequence);
            return pending.Applied;
        }
    }

    public CommonFinalizedReceipt FinalizeCommonMutation(ServiceInstanceIdentity realGame, CommonFinalizeDecision finalize)
    {
        var owner = finalize.Commit.Plan.Identity.Owner; var journal = CommonJournal(realGame);
        var entry = RequireExistingCommonEntry(owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, owner, realGame);
            var pending = RequireCommonPending(entry, finalize.Commit.Plan.Identity);
            if (!pending.Installed || pending.Applied is null)
                throw new InvalidOperationException("Asset Finalize cannot skip actual installation of its original Commit.");
            journal.ObserveFinalize(realGame, finalize, pending.Participant);
            return journal.RecordFinalized(finalize.Commit.Plan.Identity, pending.Participant);
        }
    }

    public CommonCompletionConfirmedReceipt ConfirmCommonMutation(ServiceInstanceIdentity realGame, CommonCompletionProof proof)
    {
        var identity = proof.Finalize.Commit.Plan.Identity; var journal = CommonJournal(realGame);
        var entry = RequireExistingCommonEntry(identity.Owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, identity.Owner, realGame);
            var pending = RequireCommonPending(entry, identity);
            pending.Confirmed = journal.ConfirmCompletion(realGame, proof, pending.Participant);
            // Retain Core's conflict/save fence until the coordinator has
            // collected every participant's actual completion confirmation.
            return pending.Confirmed;
        }
    }

    public void ReleaseCommonMutation(ServiceInstanceIdentity realGame, CommonCoordinatorSnapshot completed)
    {
        var identity = completed.Plan.Identity; var entry = RequireExistingCommonEntry(identity.Owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, identity.Owner, realGame);
            var pending = RequireCommonPending(entry, identity);
            if (completed.Progress.LastCertainPhase != CommonOperationPhase.Finalized
                || completed.Completion is null || pending.Confirmed is null
                || completed.CompletionConfirmed.Count != completed.Plan.Participants.Count
                || !completed.Plan.Participants.All(p => completed.CompletionConfirmed.Any(r => r.Participant == p)))
                throw new InvalidOperationException("Core cannot release an asset/save fence before every declared participant's actual confirmation.");
            pending.Confirmed.Completion.Finalize.RequireSame(completed.Completion.Finalize);
            if (!pending.Confirmed.Completion.Finalized.All(completed.Completion.Finalized.Contains))
                throw new CharacterAssetVersionConflictException("The final common completion changed its original finalized result set.");
            if (ReferenceEquals(entry.CommonPending, pending))
            {
                entry.CommonPending = null; AfterFixedAcceptance(entry); pending.Released.TrySetResult();
            }
        }
    }

    public CommonAbortedReceipt AbortCommonMutation(ServiceInstanceIdentity realGame, CommonDecisionReceipt abort)
    {
        var identity = abort.Plan.Identity; var journal = CommonJournal(realGame);
        var entry = RequireExistingCommonEntry(identity.Owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, identity.Owner, realGame);
            var pending = RequireCommonPending(entry, identity);
            if (pending.Installed) throw new InvalidOperationException("A fixed installed Commit cannot become Abort.");
            journal.ObserveDecision(realGame, abort, pending.Participant);
            var result = journal.RecordAborted(identity, pending.Participant);
            if (ReferenceEquals(entry.CommonPending, pending))
            { entry.CommonPending = null; pending.Released.TrySetResult(); }
            return result;
        }
    }

    public CommonAbortedReceipt RejectCommonBeforePreparation(ServiceInstanceIdentity realGame,
        CommonDecisionReceipt abort, long ownerSubmitSequence, long reservedBytes)
    {
        var owner = abort.Plan.Identity.Owner; var journal = CommonJournal(realGame);
        var entry = RequireExistingCommonEntry(owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommonCommandAuthority(entry, command); RequireCommonOwner(entry, owner, realGame);
            if (entry.CommonHistory.ContainsKey(abort.Plan.Identity.OperationId))
                throw new InvalidOperationException("The actual prepared asset participant must retire through AbortCommonMutation.");
            return journal.RejectBeforePreparation(realGame, abort, CommonParticipantIdentity.ForCharacter(owner),
                ownerSubmitSequence, reservedBytes);
        }
    }

    public CommonParticipantCapture CaptureCommonOperations(ServiceInstanceIdentity realGame, CharacterOwnerIdentity owner)
        => CommonJournal(realGame).Capture(CommonParticipantIdentity.ForCharacter(owner));

    public CharacterAssetArchiveSaveEvidence? CaptureCommonCommittedSave(CharacterOwnerIdentity owner)
    {
        owner.Validate();
        var evidence = (persistence as IVerifiedCharacterAssetPersistence)?.CaptureCommittedSave(owner.Key.CharacterId);
        if (evidence is null) return null;
        var original = evidence.Receipt.Identity.Owner;
        if (!evidence.Receipt.IsDurablyCommitted || original.AccountId != owner.Key.AccountId
            || original.CharacterId != owner.Key.CharacterId || original.OwnerEpoch != owner.Epoch || original.OwnerToken != owner.Token)
            return null;
        return evidence;
    }

    public CharacterAssetArchiveReleaseEvidence? CaptureCommonReleasedOwner(CharacterOwnerIdentity owner)
    {
        owner.Validate();
        var evidence = (persistence as IVerifiedCharacterAssetPersistence)?.CaptureReleasedOwner(owner.Key.CharacterId);
        if (evidence is null) return null;
        var original = evidence.Receipt.Owner;
        if (evidence.Receipt.Status != Impact.Persistence.Contracts.ArchiveOwnerStatus.Released
            || original.AccountId != owner.Key.AccountId || original.CharacterId != owner.Key.CharacterId
            || original.OwnerEpoch != owner.Epoch || original.OwnerToken != owner.Token)
            return null;
        return evidence;
    }

    internal void ForgetReleasedEntryOwner(CharacterOwnerIdentity owner)
    {
        _ = CaptureCommonReleasedOwner(owner)
            ?? throw new CharacterAssetUnavailableException("An unadmitted entry requires actual Archive Released evidence.");
        (persistence as IVerifiedCharacterAssetPersistence)?.ForgetRetiredEvidence(
            new(owner.Key.AccountId, owner.Key.CharacterId, owner.Token, owner.Epoch));
    }

    public CharacterCommonSaveCandidate? CaptureCommonSaveCandidate(ServiceInstanceIdentity realGame,
        CharacterOwnerIdentity owner, long maximumCompletedPrefix, bool includeSavedPrefix = false)
    {
        var journal = CommonJournal(realGame);
        if (!entries.TryGetValue(owner.Key.CharacterId, out var entry) || entry.Account != owner.Key.AccountId || entry.Retired)
            return null;
        lock (Gate(entry))
        {
            RequireCommonOwner(entry, owner, realGame);
            var evidence = CaptureCommonCommittedSave(owner);
            if (evidence?.Receipt.LastSequence is not { } savedSequence) return null;
            var receipts = journal.Capture(CommonParticipantIdentity.ForCharacter(owner));
            var bySequence = receipts.Operations.ToDictionary(value => value.OwnerSubmitSequence,
                value => value.Plan.Identity.OperationId);
            foreach (var rejected in receipts.RejectedBeforePrepare ?? Array.Empty<CommonUnpreparedAbortSnapshot>())
                bySequence.Add(rejected.OwnerSubmitSequence, rejected.Plan.Identity.OperationId);
            var prefix = entry.CommonSavedPrefix;
            while (prefix < maximumCompletedPrefix && bySequence.TryGetValue(prefix + 1, out var operation))
            {
                if (entry.CommonHistory.TryGetValue(operation, out var pending)
                    && (ReferenceEquals(entry.CommonPending, pending)
                        || (pending.Installed ? pending.AppliedAssetSequence : pending.Before.LocalSequence) > savedSequence))
                    break;
                prefix++;
            }
            return prefix > maximumCompletedPrefix || prefix <= entry.CommonSavedPrefix && !includeSavedPrefix
                ? null : new(this, owner, prefix, evidence);
        }
    }

    public void ConfirmCommonSavedPrefix(ServiceInstanceIdentity realGame, CommonSavedPrefixReceipt receipt,
        CharacterCommonSaveCandidate candidate)
    {
        var journal = CommonJournal(realGame);
        if (!entries.TryGetValue(receipt.Owner.Key.CharacterId, out var entry))
            throw new CharacterAssetUnavailableException("The saved common prefix belongs to a retired owner.");
        lock (Gate(entry))
        {
            RequireCommonOwner(entry, receipt.Owner, realGame);
            // The next ordinary save may commit while Map confirms this exact
            // prefix. Keep the originally verified native evidence; a newer
            // latest receipt does not invalidate its already committed batch.
            if (!ReferenceEquals(candidate.Coordinator, this) || candidate.Owner != receipt.Owner
                || candidate.CommonCompletedPrefix != receipt.CommonCompletedPrefix)
                throw new CharacterAssetVersionConflictException("The common save acknowledgement changed its original verified candidate.");
            var evidence = candidate.Evidence;
            if (evidence.ArchiveInstanceId != receipt.Archive.InstanceId
                || evidence.Receipt.CanonicalPayloadHash != receipt.SaveRoot.CanonicalPayloadHash
                || evidence.Receipt.Identity.BatchId != receipt.SaveRoot.StableId
                || evidence.Receipt.AssetVersion != receipt.AssetRevision)
                throw new CharacterAssetVersionConflictException("The projected common save proof changed the original native committed root/hash/version/issuer.");
            var completedHistory = entry.CommonHistory.Values.Where(p => p.SubmitSequence <= receipt.CommonCompletedPrefix).ToArray();
            var savedSequence = evidence.Receipt.LastSequence
                ?? throw new CharacterAssetVersionConflictException("Archive Committed evidence lacks its exact saved sequence.");
            if (completedHistory.Any(p => ReferenceEquals(entry.CommonPending, p)
                || (p.Installed ? p.AppliedAssetSequence : p.Before.LocalSequence) > savedSequence))
                throw new CharacterAssetUnavailableException("The actual committed batch does not yet cover every common asset result in this prefix.");
            journal.ConfirmSavedPrefix(realGame, receipt);
            entry.CommonSavedPrefix = receipt.CommonCompletedPrefix;
            foreach (var id in entry.CommonHistory.Where(pair => pair.Value.SubmitSequence <= receipt.CommonCompletedPrefix).Select(pair => pair.Key).ToArray())
            {
                if (ReferenceEquals(entry.CommonPending, entry.CommonHistory[id]))
                    throw new InvalidOperationException("Archive cannot trim an active common asset proposal.");
                entry.CommonRetainedBytes -= entry.CommonHistory[id].ReservedBytes;
                entry.CommonHistory.Remove(id);
            }
        }
    }

    public void ForgetCommonRetiredOwner(ServiceInstanceIdentity realGame, CommonRetirementSnapshot retirement)
    {
        CommonJournal(realGame).ForgetRetiredOwner(retirement);
        var owner = retirement.Identity.Owner;
        (persistence as IVerifiedCharacterAssetPersistence)?.ForgetRetiredEvidence(
            new(owner.Key.AccountId, owner.Key.CharacterId, owner.Token, owner.Epoch));
    }

    public void ForgetCommonRejectedOwner(ServiceInstanceIdentity realGame, CommonRejectedOwnerRelease release)
    {
        var owner = release.Capture.Owner;
        if (owner.Authority != realGame) throw new CharacterAssetVersionConflictException("Rejected closure changed its Game owner.");
        var evidence = CaptureCommonReleasedOwner(owner)
            ?? throw new CharacterAssetUnavailableException("Rejected owner has no actual native Archive writer release.");
        var canonicalHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Impact.Persistence.Contracts.ArchiveJson.Canonicalize(Impact.Persistence.Contracts.ArchiveJson.ToElement(evidence.Receipt)))).ToLowerInvariant();
        if (release.AssetWriterRelease.Verifier.InstanceId != evidence.ArchiveInstanceId
            || release.AssetWriterRelease.EvidenceHash != canonicalHash)
            throw new CharacterAssetVersionConflictException("Rejected closure changed the actual native Release response or issuer.");
        CommonJournal(realGame).ForgetRejectedOwner(realGame, release);
        (persistence as IVerifiedCharacterAssetPersistence)?.ForgetRetiredEvidence(
            new(owner.Key.AccountId, owner.Key.CharacterId, owner.Token, owner.Epoch));
    }

    public Task WaitForCommonMutationAsync(long character, CancellationToken observation = default)
    {
        if (!entries.TryGetValue(character, out var entry)) return Task.CompletedTask;
        lock (Gate(entry)) return (entry.CommonPending?.Released.Task ?? Task.CompletedTask).WaitAsync(observation);
    }

    private static CommonAssetPending RequireCommonPending(Entry entry, CommonOperationIdentity identity)
    {
        if (!entry.CommonHistory.TryGetValue(identity.OperationId, out var pending))
            throw new CharacterAssetUnavailableException("The original fixed common asset proposal is unknown; it must not be recalculated.");
        pending.Plan.Identity.RequireSame(identity); return pending;
    }

    private Entry RequireExistingCommonEntry(CharacterOwnerIdentity owner)
        => entries.TryGetValue(owner.Key.CharacterId, out var entry) && entry.Account == owner.Key.AccountId && !entry.Retired
            ? entry : throw new CharacterAssetUnavailableException("The original common owner is absent or retired; no new entry is created by recovery metadata.");

    private static void RequireCommonOwner(Entry entry, CharacterOwnerIdentity owner, ServiceInstanceIdentity realGame)
    {
        owner.Validate(); realGame.RequireKind(ServiceKind.Game); RequireAuthority(entry);
        if (owner.Authority != realGame || owner.Key.AccountId != entry.Account || owner.Key.CharacterId != entry.Character
            || owner.Epoch != entry.Epoch || owner.Token != entry.Token || !entry.Loaded || entry.Retired)
            throw new CharacterAssetVersionConflictException("The common asset participant does not match this actual acquired Game owner/epoch/token.");
    }

    private void RequireCommonCommandAuthority(Entry entry, Impact.Server.Runtime.CharacterMutationLease command)
    {
        command.AssertCurrent();
        if (command.Owner.AccountId != entry.Account || command.Owner.CharacterId != entry.Character
            || (commands.CurrentExecution?.OwnerEpoch is { } epoch && epoch != entry.Epoch))
            throw new CharacterAssetUnavailableException("Common control belongs to another or retired role command authority.");
    }
}
