using Impact.Service.Contracts;

namespace Impact.Server.Persistence;

// Application-local opaque fixed candidate. It is never serialized or sent to
// another authority. Calculating it does not admit/consume IDs or install state.
public sealed class CharacterCommonAssetProposal<T>
{
    internal CharacterCommonAssetProposal(CommonOperationIdentity identity, object state, long bytes, T result)
    { Identity = identity; State = state; RequiredBytes = bytes; Result = result; }
    public CommonOperationIdentity Identity { get; }
    public long RequiredBytes { get; internal set; }
    public long? AdmittedBudgetBytes { get; internal set; }
    public T Result { get; }
    internal object State { get; }
}

public sealed partial class CharacterAssetCoordinator
{
    private sealed class FixedCommonCandidate<T>(CharacterAssetSnapshot before, CharacterAssetMutation<T> mutation,
        AssetIdentityReservation identities, Func<CharacterAssetMutation<T>, (string Hash, long Bytes)> fingerprint)
    {
        internal CharacterAssetSnapshot Before = before;
        internal CharacterAssetMutation<T> Mutation = mutation;
        internal readonly AssetIdentityReservation Identities = identities;
        internal readonly Func<CharacterAssetMutation<T>, (string Hash, long Bytes)> Fingerprint = fingerprint;
        internal string Hash = "";
        internal long ApprovedBudget;
    }

    public CharacterCommonAssetProposal<T> PlanCommonMutation<T>(ServiceInstanceIdentity realGame,
        CommonOperationIdentity identity, Func<CharacterAssetMutationContext, CharacterAssetMutation<T>> calculate,
        Func<CharacterAssetMutation<T>, (string Hash, long Bytes)> fingerprint)
    {
        using var memory = EnterMemoryBoundary();
        var entry = RequireExistingCommonEntry(identity.Owner);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommandAuthority(entry, command); RequireCommonOwner(entry, identity.Owner, realGame);
            if (entry.CommonHistory.TryGetValue(identity.OperationId, out var previous))
            {
                previous.Plan.Identity.RequireSame(identity);
                if (previous is not CommonAssetPending<T> replay)
                    throw new CharacterAssetVersionConflictException("Original common candidate changed its result type.");
                var retained = new FixedCommonCandidate<T>(replay.Before, replay.Mutation, replay.Identities, fingerprint)
                    { Hash = replay.Prepared!.FixedResultHash, ApprovedBudget = replay.ReservedBytes };
                return new(identity, retained, replay.ReservedBytes, replay.Mutation.Result) { AdmittedBudgetBytes = replay.ReservedBytes };
            }
            RequireAdmission(entry);
            using var ids = new IdentityProposal(this, entry);
            var before = Snapshot(entry);
            var raw = calculate(new(before, ids.AllocateItem, ids.AllocateGround,
                value => entry.SeenDeaths.Contains(value), value => entry.RemovedGround.Contains(value)));
            var mutation = raw.Changed ? FreezeMutation(entry, raw, requireCapacity: false) : raw with
            {
                Inventory = before.Inventory, Profile = before.Profile, Recovery = before.Recovery,
                Quests = before.Quests, Appearance = null, Location = null,
                Deaths = [], GroundAdded = [], GroundRemoved = [], StrengtheningOperations = []
            };
            var candidate = new FixedCommonCandidate<T>(before, mutation,
                raw.Changed ? ids.Capture() : new(Array.Empty<long>(), Array.Empty<long>()), fingerprint);
            var proposal = new CharacterCommonAssetProposal<T>(identity, candidate, 0, mutation.Result);
            RefreshCommonCandidate(entry, proposal, candidate);
            return proposal;
        }
    }

    public long RefreshCommonProposalBudget<T>(ServiceInstanceIdentity realGame, CharacterCommonAssetProposal<T> proposal)
    {
        var entry = RequireExistingCommonEntry(proposal.Identity.Owner);
        lock (Gate(entry))
        {
            RequireCommonOwner(entry, proposal.Identity.Owner, realGame);
            if (proposal.AdmittedBudgetBytes is null) RefreshCommonCandidate(entry, proposal, (FixedCommonCandidate<T>)proposal.State);
            return proposal.RequiredBytes;
        }
    }

    public void RequireCommonProposalCapacity<T>(ServiceInstanceIdentity realGame,
        CharacterCommonAssetProposal<T> proposal, CommonOperationCapacityClass capacityClass, long reservedBytes)
    {
        if (!Enum.IsDefined(capacityClass)) throw new InvalidDataException("Unknown common capacity lane.");
        var entry = RequireExistingCommonEntry(proposal.Identity.Owner);
        lock (Gate(entry))
        {
            RequireCommonOwner(entry, proposal.Identity.Owner, realGame);
            if (entry.CommonHistory.TryGetValue(proposal.Identity.OperationId, out var prior))
            {
                if (prior.ReservedBytes != reservedBytes) throw new CharacterAssetVersionConflictException("Common replay changed its retained budget.");
                return;
            }
            RequireAdmission(entry);
            var fixedValue = (FixedCommonCandidate<T>)proposal.State;
            RefreshCommonCandidate(entry, proposal, fixedValue);
            if (reservedBytes < proposal.RequiredBytes)
                throw new CharacterAssetVersionConflictException("Common admission did not cover its actual fixed before/after candidate.");
            var mutation = fixedValue.Mutation;
            RequireRetainedCapacity(entry, mutation.Inventory, mutation.Profile, mutation.Recovery!, mutation.Deaths,
                mutation.GroundAdded, mutation.GroundRemoved, mutation.Quests, mutation.StrengtheningOperations,
                capacityClass, reservedBytes);
            var retained = entry.CommonHistory.Values.Where(value => value.Plan.CapacityClass == capacityClass).ToArray();
            if (retained.Length >= Math.Min(32, options.MaximumPendingOperations)
                || retained.Sum(value => value.ReservedBytes) + reservedBytes > options.MaximumRetainedAssetBytes)
            {
                if (entry.Saving is null && entry.Sequence > entry.Persisted && !entry.Quarantined)
                    _ = StartSave(entry);
                throw new CharacterAssetCapacityException("This owner's common recovery lane awaits its actual saved-prefix acknowledgement.", true);
            }
            fixedValue.ApprovedBudget = reservedBytes;
        }
    }

    private void RefreshCommonCandidate<T>(Entry entry, CharacterCommonAssetProposal<T> proposal,
        FixedCommonCandidate<T> candidate)
    {
        if (entry.Sequence != candidate.Before.LocalSequence)
            throw new CharacterAssetVersionConflictException("The unadmitted fixed candidate's role revision changed; it cannot be recalculated or installed.");
        var acknowledged = entry.Persisted != candidate.Before.PersistedSequence
            || !ReferenceEquals(entry.Quests, candidate.Before.Quests);
        if (acknowledged)
        {
            // Only acknowledgement bookkeeping may change while a fixed
            // candidate waits. Keep its IDs/RNG/results, and do not reintroduce
            // already saved terminal outboxes into a later asset batch.
            candidate.Mutation = candidate.Mutation with
            {
                Quests = candidate.Mutation.Quests!.ReconcileAcknowledged(candidate.Before.Quests, entry.Quests)
            };
            candidate.Before = Snapshot(entry);
        }
        if (candidate.Hash.Length != 0 && !acknowledged) return;
        var digest = candidate.Fingerprint(candidate.Mutation);
        candidate.Hash = digest.Hash;
        var size = StateSize(candidate.Before.Inventory, candidate.Before.Profile, candidate.Before.Recovery)
            + QuestSize(candidate.Before.Quests) + AppearanceSize(candidate.Before.Appearance)
            + StateSize(candidate.Mutation.Inventory, candidate.Mutation.Profile, candidate.Mutation.Recovery!)
            + QuestSize(candidate.Mutation.Quests!) + AppearanceSize(candidate.Mutation.Appearance ?? entry.Appearance);
        proposal.RequiredBytes = checked(Math.Max(size.Bytes + 4096, digest.Bytes * 2 + 4096));
    }

    public CharacterCommonAssetPreparation<T> PrepareFixedCommonMutation<T>(ServiceInstanceIdentity realGame,
        CommonOperationPlan plan, long ownerSubmitSequence, CharacterCommonAssetProposal<T> proposal, long reservedBytes)
    {
        using var memory = EnterMemoryBoundary();
        var owner = plan.Identity.Owner; var entry = RequireExistingCommonEntry(owner); var journal = CommonJournal(realGame);
        using var command = RequireCommandMutation(entry.Account, entry.Character);
        lock (Gate(entry))
        {
            RequireCommandAuthority(entry, command); RequireCommonOwner(entry, owner, realGame);
            proposal.Identity.RequireSame(plan.Identity);
            if (entry.CommonHistory.TryGetValue(plan.Identity.OperationId, out var previous))
            {
                previous.Plan.Identity.RequireSame(plan.Identity);
                if (previous is not CommonAssetPending<T> replay || replay.SubmitSequence != ownerSubmitSequence
                    || replay.ReservedBytes != reservedBytes || replay.Plan.CapacityClass != plan.CapacityClass
                    || replay.Plan.Participants.Count != plan.Participants.Count || !replay.Plan.Participants.All(plan.Participants.Contains))
                    throw new CharacterAssetVersionConflictException("Fixed common replay changed its original type, lane or reservation.");
                return new(replay.Prepared!, replay.Mutation.Result, replay.Before.LocalSequence);
            }
            RequireAdmission(entry);
            var fixedValue = (FixedCommonCandidate<T>)proposal.State;
            if (entry.Sequence != fixedValue.Before.LocalSequence || fixedValue.ApprovedBudget != reservedBytes)
                throw new CharacterAssetVersionConflictException("The admitted common candidate lost its original role revision or reserved budget.");
            var participant = CommonParticipantIdentity.ForCharacter(owner);
            var pending = new CommonAssetPending<T>(plan, participant, ownerSubmitSequence, fixedValue.Before,
                fixedValue.Identities, fixedValue.Mutation) { ReservedBytes = reservedBytes };
            pending.Prepared = journal.Prepare(plan, participant, ownerSubmitSequence, Guid.NewGuid(),
                fixedValue.Before.LocalSequence, fixedValue.Hash, reservedBytes);
            entry.CommonPending = pending; entry.CommonHistory.Add(plan.Identity.OperationId, pending);
            entry.CommonRetainedBytes += reservedBytes;
            return new(pending.Prepared, fixedValue.Mutation.Result, fixedValue.Before.LocalSequence);
        }
    }
}
