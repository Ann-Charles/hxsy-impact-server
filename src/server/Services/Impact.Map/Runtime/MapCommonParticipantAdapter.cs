using System.Collections.Concurrent;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.World.Operations;

namespace Impact.Map.Runtime;

// Per-operation gates own real execution. Shared admission protects metadata
// only; another actor never waits underneath a catalog or scene callback.
public sealed partial class MapCommonParticipantAdapter(ServiceInstanceIdentity authority, MapRuntime runtime)
{
    private readonly CommonParticipantJournal journal = new(authority, CommonOperationLimits.ForOwners(runtime.MaximumActors));
    private readonly ConcurrentDictionary<Guid, Entry> entries = new();
    private readonly ConcurrentDictionary<Guid, string> releasedReceipts = new();
    private readonly ConcurrentQueue<Guid> releasedOrder = new();
    private readonly ConcurrentDictionary<CommonSavedPrefixReceipt, bool> savedReceipts = new();
    private readonly ConcurrentQueue<CommonSavedPrefixReceipt> savedOrder = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, object> ownerSaveGates = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, string> rejectedOwnerReceipts = new();
    private readonly ConcurrentQueue<CharacterOwnerIdentity> rejectedOwnerOrder = new();
    private readonly object admission = new();
    private readonly CommonOperationLimits metadataLimits = CommonOperationLimits.ForOwners(runtime.MaximumActors);
    private int dataCount, controlCount, completionCount;
    private long dataBytes, controlBytes, completionBytes;
    private sealed class Entry(MapCommonPrepareRequest request, CommonParticipantIdentity participant, string hash, long bytes, bool controlOnly)
    {
        internal readonly object Gate = new();
        internal MapCommonPrepareRequest Request { get; } = request;
        internal CommonParticipantIdentity Participant { get; } = participant;
        internal Guid Reservation { get; } = Guid.NewGuid();
        internal string Hash { get; } = hash;
        internal long Bytes { get; } = bytes;
        internal bool ControlOnly { get; } = controlOnly;
        internal bool CompletionOnly => !ControlOnly && Request.Plan.CapacityClass == CommonOperationCapacityClass.Completion;
        internal bool Prepared, Applied, Finalized, Released, Aborted, Rejected, Retryable;
        internal bool CompilationAttempted, NaturalReservationCreated;
        internal string Diagnostic = "Actual Map participant prepared its fixed result.";
        internal CommonAbortedReceipt? NegativeAbort;
        internal Task? Releasing;
        internal string? ReleasingHash;
        internal int ReleaseFailureLogged;
    }
    public int Unresolved => entries.Values.Count(entry => !entry.Released && !entry.Aborted)
        + localCompletions.Values.Count(entry => !entry.Completed);
    public MapCommonPrepareResult TryPrepare(ServiceInstanceIdentity source, MapCommonPrepareRequest request)
    {
        RequireSource(source, request.Plan.Identity);
        lock (ownerSaveGates.GetOrAdd(request.Plan.Identity.Owner, _ => new()))
        {
        // Saved/retired requests cannot create fresh executor metadata or take
        // a live actor reservation after the corresponding snapshot was trimmed.
        if (!entries.ContainsKey(request.Plan.Identity.OperationId))
            journal.RequirePreparationWindow(request.Plan, CommonParticipantIdentity.ForActor(request.Plan.Identity.Actor), request.OwnerSubmitSequence);
        Entry entry;
        try { entry = Admit(request); }
        catch (CommonOperationCapacityException error) when (request.Plan.CapacityClass == CommonOperationCapacityClass.Completion)
        { return new(null, true, error.Message) { Retryable = true, CapacityNotAdmitted = true }; }
        lock (entry.Gate)
        {
            if (entry.Aborted) throw new InvalidDataException("Original Map operation already acknowledged its unique Abort.");
            if (entry.Rejected) return new(null, true, entry.Diagnostic) { Retryable = entry.Retryable };
            if (entry.Prepared) return new(journal.Resolve(request.Plan.Identity, entry.Participant)?.Prepared
                ?? throw new InvalidDataException("Actual prepared Map receipt is unavailable; never create another executor."), false, entry.Diagnostic);
            journal.RequirePreparationWindow(request.Plan, entry.Participant, request.OwnerSubmitSequence);
            try
            {
                entry.CompilationAttempted = true; Compile(request);
                if (request.Kind == MapCommonKind.NaturalReward) entry.NaturalReservationCreated = true;
                var prepared = journal.Prepare(request.Plan, entry.Participant, request.OwnerSubmitSequence, entry.Reservation,
                    BeforeRevision(request), entry.Hash, entry.Bytes);
                entry.Prepared = true; return new(prepared, false, entry.Diagnostic);
            }
            catch (CommonOperationCapacityException error) when (request.Plan.CapacityClass == CommonOperationCapacityClass.Completion
                && journal.Resolve(request.Plan.Identity, entry.Participant) is null)
            {
                // Retain this original positive completion metadata. Actual
                // retirement qualification has no new gameplay side effect;
                // retry its exact participant preparation after capacity frees.
                return new(null, true, error.Message) { Retryable = true, CapacityNotAdmitted = true };
            }
            catch (Exception error) when (error is InvalidDataException
                or IOException and not Impact.Service.Transport.ServiceRpcException or CommonOperationCapacityException)
            {
                if (journal.Resolve(request.Plan.Identity, entry.Participant) is not null) throw;
                // A pending real reservation is retained until unique Abort.
                if (error is MapNaturalPreparationRejectedException natural)
                {
                    if (natural.OperationId != request.Plan.Identity.OperationId)
                        throw new InvalidDataException("Natural rejection changed its actual attempted action.");
                    entry.NaturalReservationCreated = natural.ReservationCreated;
                }
                entry.Rejected = true; entry.Retryable = error is MapNaturalPreparationRejectedException rejected
                    ? rejected.InnerException is IOException : error is not InvalidDataException;
                entry.Diagnostic = "Rejected before participant preparation: " + error.Message;
                return new(null, true, entry.Diagnostic) { Retryable = entry.Retryable };
            }
        }
        }
    }
    public CommonPreparedReceipt Prepare(ServiceInstanceIdentity source, MapCommonPrepareRequest request)
    {
        var result = TryPrepare(source, request); return result.Prepared ?? throw new InvalidDataException(result.Diagnostic);
    }
    private Entry Admit(MapCommonPrepareRequest request, bool negativeAbort = false)
    {
        if (!Enum.IsDefined(request.Plan.CapacityClass)
            || request.Plan.CapacityClass == CommonOperationCapacityClass.Completion
                && (request.Kind != MapCommonKind.Retirement || request.Retirement is not { Detached: true }
                    || request.Retirement.Actor != request.Plan.Identity.Actor || request.Retirement.Owner != request.Plan.Identity.Owner))
            throw new InvalidDataException("Positive completion capacity requires its actual existing owner retirement capture.");
        var participant = CommonParticipantIdentity.ForActor(request.Plan.Identity.Actor);
        if (request.OwnerSubmitSequence <= 0 || !request.Plan.Participants.Contains(participant))
            throw new InvalidDataException("Map preparation requires its actual participant and owner sequence.");
        var serialized = ArchiveJson.Canonicalize(ArchiveJson.ToElement(request));
        var hash = Convert.ToHexString(SHA256.HashData(serialized)).ToLowerInvariant();
        var bytes = Math.Max(serialized.LongLength, request.Plan.Identity.FixedProposal.SerializedBytes);
        lock (admission)
        {
            if (entries.TryGetValue(request.Plan.Identity.OperationId, out var prior))
            {
                if (prior.Hash != hash || prior.Participant != participant) throw new InvalidDataException("Original preparation changed its fixed body.");
                return prior;
            }
            var positiveCompletion = !negativeAbort && request.Plan.CapacityClass == CommonOperationCapacityClass.Completion;
            if (localCompletions.ContainsKey(request.Plan.Identity.OperationId))
                throw new InvalidDataException("A character-only observation cannot acquire a new joint Map participant.");
            var dataFull = !positiveCompletion && (dataCount >= metadataLimits.MaximumOperations
                || bytes > metadataLimits.MaximumRetainedBytes - dataBytes
                || localCompletions.Values.Count(entry => entry.Identity.Owner == request.Plan.Identity.Owner)
                    + entries.Values.Count(entry => !entry.ControlOnly && !entry.CompletionOnly && entry.Request.Plan.Identity.Owner == request.Plan.Identity.Owner)
                    >= metadataLimits.MaximumOperationsPerOwner);
            if (positiveCompletion && (completionCount >= metadataLimits.MaximumOperations
                || bytes > metadataLimits.MaximumRetainedBytes - completionBytes
                || entries.Values.Count(entry => entry.CompletionOnly && entry.Request.Plan.Identity.Owner == request.Plan.Identity.Owner)
                    >= metadataLimits.MaximumOperationsPerOwner))
                throw new CommonOperationCapacityException("Positive Map completion awaits its independent bounded completion lane.");
            var controlOnly = negativeAbort || dataFull;
            if (controlOnly && (controlCount >= metadataLimits.MaximumOperations
                || bytes > metadataLimits.MaximumRetainedBytes - controlBytes
                || entries.Values.Count(entry => entry.ControlOnly && entry.Request.Plan.Identity.Owner == request.Plan.Identity.Owner)
                    >= metadataLimits.MaximumOperationsPerOwner))
                throw new CommonOperationCapacityException("Map negative recovery metadata reserve is full; retain this original unknown root.");
            var entry = new Entry(request, participant, hash, bytes, controlOnly);
            if (dataFull && !negativeAbort)
            {
                entry.Rejected = true; entry.Retryable = true;
                entry.Diagnostic = "Map data metadata rejected before gameplay preparation; unique Abort retains independent control capacity.";
            }
            if (positiveCompletion) { completionCount++; completionBytes += bytes; }
            else if (controlOnly) { controlCount++; controlBytes += bytes; }
            else { dataCount++; dataBytes += bytes; }
            entries[request.Plan.Identity.OperationId] = entry; return entry;
        }
    }
    private void Compile(MapCommonPrepareRequest request)
    {
        switch (request.Kind)
        {
            case MapCommonKind.Admission:
                if (request.Admission is null || request.Admission.Actor != request.Plan.Identity.Actor || request.Admission.Owner != request.Plan.Identity.Owner)
                    throw new InvalidDataException("Admission changed its original reserved actor.");
                if (request.ProposedAssets is null) throw new InvalidDataException("Admission lacks its actual final asset view/revision.");
                runtime.PrepareAdmissionResult(request.Admission, request.ProposedAssets); break;
            case MapCommonKind.AssetCost:
                if (request.Cost is null || request.AssetUpdate is null || request.ProposedAssets is not null)
                    throw new InvalidDataException("Cost lacks its fixed baseline-relative increment.");
                runtime.PrepareCostResult(request.Plan.Identity, request.Cost, request.AssetUpdate); break;
            case MapCommonKind.NaturalReward:
                if (request.NaturalDeath is null || request.AssetUpdate is null || request.ProposedAssets is not null)
                    throw new InvalidDataException("Reward lacks its fixed source and baseline-relative increment.");
                runtime.PrepareNaturalResult(request.Plan.Identity, request.NaturalDeath, request.AssetUpdate); break;
            case MapCommonKind.GameBusiness:
                if (request.BusinessSource is null || request.AssetUpdate is null || request.ProposedAssets is not null)
                    throw new InvalidDataException("Game business lacks its original fixed source and result.");
                runtime.PrepareGameBusinessResult(request.Plan.Identity, request.BusinessSource, request.AssetUpdate); break;
            case MapCommonKind.Retirement:
                if (request.Retirement is null || request.Retirement.Actor != request.Plan.Identity.Actor || request.Retirement.Owner != request.Plan.Identity.Owner || !request.Retirement.Detached)
                    throw new InvalidDataException("Retirement lacks its actual detached capture.");
                runtime.ValidateRetiredActor(request.Retirement); break;
            default: throw new InvalidDataException("Unknown common kind.");
        }
    }
    public MapCommonDecisionResult Decide(ServiceInstanceIdentity source, MapCommonDecisionRequest request)
    {
        RequireSource(source, request.Decision.Plan.Identity);
        if (!entries.TryGetValue(request.Decision.Plan.Identity.OperationId, out var entry))
        {
            if (request.Decision.Decision != CommonDecisionKind.Abort || request.OriginalPreparation is not { } original
                || request.OwnerSubmitSequence <= 0 || original.OwnerSubmitSequence != request.OwnerSubmitSequence)
                throw new InvalidDataException("Absent preparation is unknown without its original unique Abort.");
            request.Decision.Plan.Identity.RequireSame(original.Plan.Identity); entry = Admit(original, negativeAbort: true);
        }
        lock (entry.Gate)
        {
            RequireEntry(entry, request.Decision.Plan.Identity, request.Participant);
            if (!entry.Prepared)
            {
                if (request.Decision.Decision != CommonDecisionKind.Abort || request.OwnerSubmitSequence != entry.Request.OwnerSubmitSequence
                    || request.OriginalPreparation is not { } original || Hash(original) != entry.Hash)
                    throw new InvalidDataException("Unprepared Abort must retain original fixed source and sequence.");
                if (entry.NegativeAbort is { } prior)
                {
                    if (prior.DecisionId != request.Decision.DecisionId) throw new InvalidDataException("Negative Abort changed decision.");
                    return new(null, prior);
                }
                var aborted = journal.RejectBeforePreparation(source, request.Decision, request.Participant,
                    entry.Request.OwnerSubmitSequence, entry.Bytes);
                AbortRuntime(entry, beforePreparation: true); entry.NegativeAbort = aborted; entry.Aborted = true; return new(null, aborted);
            }
            journal.ObserveDecision(source, request.Decision, request.Participant);
            if (request.Decision.Decision == CommonDecisionKind.Abort)
            {
                if (!entry.Aborted) { AbortRuntime(entry, beforePreparation: false); entry.Aborted = true; }
                return new(null, journal.RecordAborted(request.Decision.Plan.Identity, request.Participant));
            }
            if (!entry.Applied)
            {
                if (entry.Request.Kind == MapCommonKind.Admission) runtime.ApplyPreparedActor(entry.Request.Admission!);
                entry.Applied = true;
            }
            return new(journal.RecordApplied(request.Decision.Plan.Identity, request.Participant, checked(BeforeRevision(entry.Request) + 1)), null);
        }
    }
    private void AbortRuntime(Entry entry, bool beforePreparation)
    {
        var request = entry.Request;
        if (request.Kind == MapCommonKind.Admission) runtime.AbortPreparedActor(request.Admission!);
        else if (request.Kind == MapCommonKind.AssetCost) runtime.AbortCost(request.Cost!.OperationId);
        else if (request.Kind == MapCommonKind.NaturalReward) runtime.AbortNaturalResult(request.Plan.Identity.OperationId,
            allowMissingBeforePreparation: beforePreparation && (!entry.CompilationAttempted || entry.Rejected && !entry.NaturalReservationCreated));
        else if (request.Kind == MapCommonKind.GameBusiness) runtime.AbortGameBusiness(request.Plan.Identity.OperationId);
        else if (request.Kind == MapCommonKind.Retirement)
        {
            // Preparing a retirement only validates an already detached fixed
            // capture. Abort retires this proposal's metadata, never the actor
            // fence or its sources. No irreversible capture is rolled back.
            if (!beforePreparation) runtime.ValidateRetiredActor(request.Retirement!);
        }
        else throw new InvalidDataException("Detached retirement cannot become Abort.");
    }
    public CommonFinalizedReceipt Finalize(ServiceInstanceIdentity source, MapCommonFinalizeRequest request)
    {
        RequireSource(source, request.Finalize.Commit.Plan.Identity); var entry = Find(request.Finalize.Commit.Plan.Identity, request.Participant);
        lock (entry.Gate)
        {
            journal.ObserveFinalize(source, request.Finalize, request.Participant);
            if (!entry.Finalized)
            {
                if (entry.Request.Kind == MapCommonKind.AssetCost) runtime.FinalizeCost(entry.Request.Cost!.OperationId);
                else if (entry.Request.Kind == MapCommonKind.NaturalReward) runtime.FinalizeNaturalResult(entry.Request.Plan.Identity.OperationId);
                else if (entry.Request.Kind == MapCommonKind.GameBusiness) runtime.FinalizeGameBusiness(entry.Request.Plan.Identity.OperationId);
                entry.Finalized = true;
            }
            return journal.RecordFinalized(request.Finalize.Commit.Plan.Identity, request.Participant);
        }
    }
    public CommonCompletionConfirmedReceipt Confirm(ServiceInstanceIdentity source, MapCommonConfirmRequest request)
    {
        RequireSource(source, request.Completion.Finalize.Commit.Plan.Identity); var entry = Find(request.Completion.Finalize.Commit.Plan.Identity, request.Participant);
        lock (entry.Gate) return journal.ConfirmCompletion(source, request.Completion, request.Participant);
    }
    public Task ReleaseAsync(ServiceInstanceIdentity source, MapCommonReleaseRequest request)
    {
        request.Validate();
        var completion = request.Completion; var plan = completion.Finalize.Commit.Plan;
        RequireSource(source, plan.Identity);
        var releaseHash = Hash(request);
        if (releasedReceipts.TryGetValue(plan.Identity.OperationId, out var confirmedHash))
        {
            if (confirmedHash != releaseHash) throw new InvalidDataException("Completed Map release observation changed its fixed proof.");
            return Task.CompletedTask;
        }
        var entry = Find(plan.Identity, request.Participant);
        lock (entry.Gate)
        {
            var local = journal.Resolve(plan.Identity, request.Participant);
            if (local?.Completion is null) throw new InvalidDataException("Release skipped local confirmation.");
            MapCommonReleaseRequest.RequireSameCompletion(local.Completion, completion);
            if (entry.ReleasingHash is { } originalHash && originalHash != releaseHash)
                throw new InvalidDataException("In-flight Map release changed its original fixed proof.");
            if (entry.Released) return Task.CompletedTask;
            entry.ReleasingHash = releaseHash;
            if (entry.Releasing is null || entry.Releasing.IsFaulted || entry.Releasing.IsCanceled)
                entry.Releasing = ReleaseCoreAsync(entry, completion, releaseHash);
            return entry.Releasing;
        }
    }
    private async Task ReleaseCoreAsync(Entry entry, CommonCompletionProof completion, string releaseHash)
    {
        // The original root owns one completion flight. No metadata monitor or
        // physical RPC reader thread is retained while its view gate waits.
        await Task.Yield();
        var identity = completion.Finalize.Commit.Plan.Identity;
        try
        {
            runtime.RecordCommonCompletion(identity.Actor, completion, entry.Request.Cost?.OperationId);
            if (entry.Request.Kind == MapCommonKind.Admission) runtime.ActivateActor(entry.Request.Admission!, completion);
            else if (entry.Request.Kind == MapCommonKind.AssetCost) await runtime.ReleaseCostAsync(entry.Request.Cost!.OperationId).ConfigureAwait(false);
            else if (entry.Request.Kind == MapCommonKind.NaturalReward) await runtime.ReleaseNaturalResultAsync(entry.Request.Plan.Identity.OperationId).ConfigureAwait(false);
            else if (entry.Request.Kind == MapCommonKind.GameBusiness) await runtime.ReleaseGameBusinessAsync(entry.Request.Plan.Identity.OperationId).ConfigureAwait(false);
            lock (entry.Gate)
            {
                releasedReceipts[identity.OperationId] = releaseHash; releasedOrder.Enqueue(identity.OperationId);
                while (releasedReceipts.Count > 8192 && releasedOrder.TryDequeue(out var oldest)) releasedReceipts.TryRemove(oldest, out _);
                entry.Released = true;
            }
        }
        catch (Exception error)
        {
            // This root keeps its exact finalized proof for retry. Log once,
            // without request values, exception text or arbitrary inner data.
            if (Interlocked.Exchange(ref entry.ReleaseFailureLogged, 1) == 0)
                Console.Error.WriteLine($"Map common release retained: character={identity.Owner.Key.CharacterId}; "
                    + $"root={identity.OperationId:N}; kind={entry.Request.Kind}; type={error.GetType().Name}; "
                    + $"diagnostic={ReleaseFailureCode(error)}.");
            throw;
        }
    }
    private static string ReleaseFailureCode(Exception error) => error switch
    {
        InvalidDataException when error.Message == "An expired buff needs a committed removal, not an active view."
            => "expired-active-buff-display",
        ObjectDisposedException => "publication-disposed",
        OperationCanceledException => "publication-cancelled",
        IOException => "publication-io-failure",
        ServiceContractException => "completion-contract-rejected",
        ArgumentException => "publication-value-rejected",
        InvalidOperationException => "publication-state-rejected",
        _ => "release-state-rejected"
    };
    public CommonParticipantSnapshot? Resolve(ServiceInstanceIdentity source, MapCommonResolveRequest request)
    { RequireSource(source, request.Identity); return journal.Resolve(request.Identity, request.Participant); }
    public CommonParticipantCapture Capture(SceneActorIdentity actor) => journal.Capture(CommonParticipantIdentity.ForActor(actor));
    public void ConfirmSavedPrefix(ServiceInstanceIdentity source, CommonSavedPrefixReceipt receipt)
    {
        if (source != receipt.Owner.Authority) throw new InvalidDataException("Only original Game relays verified Archive commitment.");
        if (savedReceipts.ContainsKey(receipt)) return;
        lock (ownerSaveGates.GetOrAdd(receipt.Owner, _ => new()))
        {
        if (savedReceipts.ContainsKey(receipt)) return;
        var candidates = entries.Where(pair => pair.Value.Request.Plan.Identity.Owner == receipt.Owner
            && pair.Value.Request.OwnerSubmitSequence <= receipt.CommonCompletedPrefix).ToArray();
        foreach (var pair in candidates)
            lock (pair.Value.Gate)
                if (!pair.Value.Released && !pair.Value.Aborted) throw new InvalidDataException("Saved prefix cannot discard unresolved Map work.");
        var localCandidates = CaptureSavedLocal(receipt.Owner, receipt.CommonCompletedPrefix);
        journal.ConfirmSavedPrefix(source, receipt);
        runtime.TrimSavedOperations(receipt.Owner, candidates.Select(pair => pair.Value.Request.Cost?.OperationId ?? pair.Key)
            .Concat(localCandidates.Select(pair => pair.Key)).Distinct().ToArray());
        lock (admission)
        {
        RemoveSavedLocal(localCandidates);
        foreach (var pair in candidates)
            if (entries.TryRemove(pair.Key, out var removed))
            {
                if (removed.CompletionOnly) { completionCount--; completionBytes -= removed.Bytes; }
                else if (removed.ControlOnly) { controlCount--; controlBytes -= removed.Bytes; }
                else { dataCount--; dataBytes -= removed.Bytes; }
            }
        }
        savedReceipts[receipt] = true; savedOrder.Enqueue(receipt);
        while (savedReceipts.Count > 8192 && savedOrder.TryDequeue(out var oldest)) savedReceipts.TryRemove(oldest, out _);
        }
    }
    public void ForgetRetiredOwner(ServiceInstanceIdentity source, CommonRetirementSnapshot retirement)
    {
        if (source != retirement.Identity.Owner.Authority) throw new InvalidDataException("Only original Game may relay exact authority-fence cleanup.");
        lock (ownerSaveGates.GetOrAdd(retirement.Identity.Owner, _ => new()))
        {
            if (localCompletions.Values.Any(entry => entry.Identity.Owner == retirement.Identity.Owner))
                throw new InvalidDataException("Retirement must first commit and trim every original Game-only source observation.");
            journal.ForgetRetiredOwner(retirement);
        }
        ownerSaveGates.TryRemove(retirement.Identity.Owner, out _);
    }
    public void ForgetRejectedOwner(ServiceInstanceIdentity source, CommonRejectedOwnerRelease release)
    {
        var owner = release.Capture.Owner;
        if (source != owner.Authority) throw new InvalidDataException("Rejected owner cleanup must come from its original Game.");
        var hash = Hash(release);
        if (rejectedOwnerReceipts.TryGetValue(owner, out var completed))
        {
            if (completed != hash) throw new InvalidDataException("Original rejected owner closure changed its fixed proof.");
            return;
        }
        lock (ownerSaveGates.GetOrAdd(owner, _ => new()))
        {
            if (rejectedOwnerReceipts.TryGetValue(owner, out completed))
            {
                if (completed != hash) throw new InvalidDataException("Original rejected owner closure changed its fixed proof.");
                return;
            }
            var candidates = entries.Where(pair => pair.Value.Request.Plan.Identity.Owner == owner).ToArray();
            if (localCompletions.Values.Any(entry => entry.Identity.Owner == owner))
                throw new InvalidDataException("A live Game-only source observation cannot be erased as rejected admission.");
            foreach (var pair in candidates)
                lock (pair.Value.Gate)
                    if (!pair.Value.Aborted || pair.Value.Applied || pair.Value.Released)
                        throw new InvalidDataException("Rejected cleanup cannot discard committed or unresolved Map evidence.");
            // The common journal verifies all original both-Abort receipts and
            // the actual Archive writer-release relay before metadata purge.
            journal.ForgetRejectedOwner(source, release);
            runtime.TrimSavedOperations(owner, candidates.Select(pair => pair.Value.Request.Cost?.OperationId ?? pair.Key).Distinct().ToArray());
            lock (admission)
            foreach (var pair in candidates)
                if (entries.TryRemove(pair.Key, out var removed))
                {
                    if (removed.CompletionOnly) { completionCount--; completionBytes -= removed.Bytes; }
                    else if (removed.ControlOnly) { controlCount--; controlBytes -= removed.Bytes; }
                    else { dataCount--; dataBytes -= removed.Bytes; }
                }
            rejectedOwnerReceipts[owner] = hash; rejectedOwnerOrder.Enqueue(owner);
            while (rejectedOwnerReceipts.Count > 8192 && rejectedOwnerOrder.TryDequeue(out var oldest)) rejectedOwnerReceipts.TryRemove(oldest, out _);
        }
        ownerSaveGates.TryRemove(owner, out _);
    }
    private Entry Find(CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        if (!entries.TryGetValue(identity.OperationId, out var entry)) throw new InvalidDataException("Original Map operation is unknown.");
        RequireEntry(entry, identity, participant); return entry;
    }
    private static void RequireEntry(Entry entry, CommonOperationIdentity identity, CommonParticipantIdentity participant)
    {
        if (entry.Participant != participant) throw new InvalidDataException("Original participant changed.");
        entry.Request.Plan.Identity.RequireSame(identity);
    }
    private void RequireSource(ServiceInstanceIdentity source, CommonOperationIdentity identity)
    {
        source.RequireKind(ServiceKind.Game);
        if (source != identity.Owner.Authority || identity.Actor.Scene.Authority != authority)
            throw new InvalidDataException("Common source differs from real Game owner or Map incarnation.");
    }
    private static long BeforeRevision(MapCommonPrepareRequest request) => request.Kind switch
    {
        MapCommonKind.Admission => 0,
        // A Game business reaches journal.Prepare/RecordApplied only after
        // Compile checked this immutable reference against Map's real source.
        MapCommonKind.GameBusiness => request.BusinessSource?.BeforeAssetRevision
            ?? throw new InvalidDataException("Prepared Game business lost its exact source revision."),
        _ => request.Cost?.BeforeAssetRevision ?? request.AssetUpdate?.ExpectedAssetRevision ?? request.ProposedAssets?.AssetRevision ?? 0
    };
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();
}
