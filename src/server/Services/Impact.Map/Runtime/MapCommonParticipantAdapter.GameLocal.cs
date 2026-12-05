using System.Collections.Concurrent;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.World.Operations;

namespace Impact.Map.Runtime;

public sealed partial class MapCommonParticipantAdapter
{
    // This is a terminal source-publication observation, not a Map common
    // participant. The actual Game journal still owns every asset receipt.
    private sealed class LocalCompletionEntry(CommonOperationIdentity identity, long sequence, string hash, long bytes, long metadataBytes)
    {
        internal readonly object Gate = new();
        internal CommonOperationIdentity Identity { get; } = identity;
        internal long Sequence { get; } = sequence;
        internal string Hash { get; } = hash;
        internal long Bytes { get; set; } = bytes;
        internal long MetadataBytes { get; } = metadataBytes;
        internal long FlightBytes { get; } = bytes;
        internal Task? Completing;
        internal bool Completed;
    }
    private readonly ConcurrentDictionary<Guid, LocalCompletionEntry> localCompletions = new();

    public Task CompleteGameLocalAsync(ServiceInstanceIdentity source, MapGameLocalCompletionRequest request)
    {
        var state = request.Completed
            ?? throw new InvalidDataException("Game local completion lacks its original common identity.");
        var identity = state.Plan?.Identity
            ?? throw new InvalidDataException("Game local completion lacks its original common plan.");
        // Only the actual authenticated owner authority may consume the
        // retained Action's one-shot diagnostic marker on a malformed result.
        RequireSource(source, identity);
        try { request.Validate(); }
        catch (InvalidDataException error)
        {
            runtime.ReportGameLocalCompletionFailure(request, error);
            throw;
        }
        // Hashing and validation never run under shared admission metadata.
        var serialized = ArchiveJson.Canonicalize(ArchiveJson.ToElement(request));
        var hash = Convert.ToHexString(SHA256.HashData(serialized)).ToLowerInvariant();
        var metadataBytes = CommonOperationMetadataBudget.EstimateSourceObservation(identity);
        var bytes = checked(metadataBytes + serialized.LongLength * 2L + CommonOperationMetadataBudget.Estimate(state.Plan));
        lock (ownerSaveGates.GetOrAdd(identity.Owner, _ => new()))
        {
            if (!localCompletions.ContainsKey(identity.OperationId))
            {
                journal.RequireCharacterOnlyObservationWindow(state.Plan, state.OwnerSubmitSequence);
                // Invalid sources/baselines cannot claim this root's immutable
                // completion hash before its actual source has been qualified.
                // Catalog/runtime work remains outside shared admission.
                runtime.ValidateGameLocalCompletion(request);
            }
            LocalCompletionEntry entry;
            lock (admission)
            {
                if (entries.ContainsKey(identity.OperationId))
                    throw new InvalidDataException("A real joint Map operation cannot become a character-only observation.");
                if (localCompletions.TryGetValue(identity.OperationId, out var previous))
                {
                    previous.Identity.RequireSame(identity);
                    if (previous.Sequence != state.OwnerSubmitSequence || previous.Hash != hash)
                        throw new InvalidDataException("Original character-only completion changed its fixed proof or source.");
                    entry = previous;
                }
                else
                {
                    var ownerCount = localCompletions.Values.Count(value => value.Identity.Owner == identity.Owner)
                        + entries.Values.Count(value => !value.ControlOnly && !value.CompletionOnly
                            && value.Request.Plan.Identity.Owner == identity.Owner);
                    if (dataCount >= metadataLimits.MaximumOperations || ownerCount >= metadataLimits.MaximumOperationsPerOwner
                        || bytes > metadataLimits.MaximumRetainedBytes - dataBytes)
                        throw new CommonOperationCapacityException("Character-only completion retains its original Game result until bounded Map source capacity is available.");
                    entry = new(identity, state.OwnerSubmitSequence, hash, bytes, metadataBytes);
                    localCompletions[identity.OperationId] = entry;
                    dataCount++; dataBytes += bytes;
                }
            }
            lock (entry.Gate)
            {
                if (entry.Completed) return Task.CompletedTask;
                if (entry.Completing is null || entry.Completing.IsFaulted || entry.Completing.IsCanceled)
                {
                    lock (admission)
                    {
                        var extra = entry.FlightBytes - entry.Bytes;
                        if (extra > metadataLimits.MaximumRetainedBytes - dataBytes)
                            throw new CommonOperationCapacityException("Original source closure awaits bounded in-flight capacity; its terminal identity remains retained.");
                        dataBytes += extra; entry.Bytes = entry.FlightBytes;
                    }
                    entry.Completing = CompleteGameLocalCoreAsync(entry, request);
                }
                return entry.Completing;
            }
        }
    }

    private async Task CompleteGameLocalCoreAsync(LocalCompletionEntry entry, MapGameLocalCompletionRequest request)
    {
        // Preserve one flight per original root without retaining either the
        // shared metadata monitor or owner trim gate over runtime publication.
        await Task.Yield();
        var completed = false;
        try
        {
            await runtime.CompleteGameLocalAsync(request).ConfigureAwait(false);
            completed = true;
        }
        finally
        {
            lock (entry.Gate)
            {
                lock (admission)
                {
                    // The actual request/proof leaves this flight. Preserve
                    // the fixed root/hash even on failure, but never charge a
                    // completed source as a permanent full coordinator graph.
                    dataBytes -= entry.Bytes - entry.MetadataBytes;
                    entry.Bytes = entry.MetadataBytes;
                }
                entry.Completed = completed;
            }
        }
    }

    // Caller holds the same per-owner trim gate as admission and the common
    // participant journal. A save cannot erase an in-flight source closure.
    private KeyValuePair<Guid, LocalCompletionEntry>[] CaptureSavedLocal(CharacterOwnerIdentity owner, long prefix)
    {
        var result = localCompletions.Where(pair => pair.Value.Identity.Owner == owner && pair.Value.Sequence <= prefix).ToArray();
        foreach (var pair in result)
            lock (pair.Value.Gate)
                if (!pair.Value.Completed)
                    throw new InvalidDataException("Saved prefix cannot discard unresolved character-only source publication.");
        return result;
    }

    private void RemoveSavedLocal(IEnumerable<KeyValuePair<Guid, LocalCompletionEntry>> candidates)
    {
        // Caller holds admission; both joint and local observations charge the
        // same owner/data budgets, rather than doubling the admitted window.
        foreach (var pair in candidates)
            if (localCompletions.TryRemove(pair.Key, out var removed))
            { dataCount--; dataBytes -= removed.Bytes; }
    }
}
