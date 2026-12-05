using System.Collections.Concurrent;
using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Map;

internal sealed partial class MapCommonRpcHandler
{
    private readonly record struct NaturalKey(CharacterOwnerIdentity? Owner, SceneInstanceIdentity Scene);
    private sealed class NaturalOwner
    {
        internal readonly object Gate = new();
        internal readonly Queue<MapNaturalDeath> Pending = new();
        internal readonly Dictionary<Guid, string> Sources = new();
        internal readonly Queue<Guid> SourceOrder = new();
        internal long AcceptedPrefix;
        internal bool Running;
        internal Task? Work;
        internal Exception? Failure;
        internal TaskCompletionSource Changed = NewNaturalSignal();
    }
    private readonly ConcurrentDictionary<NaturalKey, NaturalOwner> naturalOwners = new();
    private static TaskCompletionSource NewNaturalSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private async Task DiscoverNaturalEventsAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        try
        {
            while (await timer.WaitForNextTickAsync(workerLifetime.Token).ConfigureAwait(false))
                await DiscoverNaturalOnceAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (workerLifetime.IsCancellationRequested) { }
    }
    private Task DiscoverNaturalOnceAsync()
    {
        foreach (var scene in runtime.NaturalScenes)
        foreach (var value in runtime.ReadNaturalEvents(scene, 0))
        {
            if (value.Scene != scene || value.SourceId == Guid.Empty || value.Sequence <= 0
                || value.RewardOwner is not null && value.OwnerSequence <= 0)
                throw new InvalidDataException("Map natural source lacks its original scene, owner sequence or stable ID.");
            var owner = naturalOwners.GetOrAdd(new(value.RewardOwner, scene), _ => new());
            var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();
            lock (owner.Gate)
            {
                if (owner.Sources.TryGetValue(value.SourceId, out var previous))
                {
                    if (previous != hash) throw new InvalidDataException("Original Map natural source changed its frozen body.");
                    continue;
                }
                if (value.RewardOwner is not null && value.OwnerSequence <= owner.AcceptedPrefix) continue;
                if (owner.Pending.Count >= 128) continue; // Retain the original bounded scene source for another discovery.
                while (owner.SourceOrder.Count >= 256 && owner.SourceOrder.TryPeek(out var oldest)
                    && !owner.Pending.Any(pending => pending.SourceId == oldest))
                { owner.SourceOrder.Dequeue(); owner.Sources.Remove(oldest); }
                owner.Sources[value.SourceId] = hash; owner.SourceOrder.Enqueue(value.SourceId); owner.Pending.Enqueue(value);
                if (!owner.Running)
                { owner.Running = true; owner.Work = ProcessNaturalOwnerAsync(owner); }
            }
        }
        return Task.CompletedTask;
    }
    private async Task ProcessNaturalOwnerAsync(NaturalOwner owner)
    {
        await Task.Yield();
        try
        {
            while (true)
            {
                MapNaturalDeath value;
                lock (owner.Gate)
                {
                    if (!owner.Pending.TryPeek(out value!)) { owner.Running = false; return; }
                    if (value.RewardOwner is not null && value.OwnerSequence != owner.AcceptedPrefix + 1)
                        throw new InvalidDataException("An owner natural-event FIFO has a missing original prefix.");
                }
                var accepted = await CallGameAsync<GameMapNaturalEventRequest, GameMapNaturalEventResult>(ServiceRpcOperation.GameNaturalEvent,
                    new(value), value.SourceId).ConfigureAwait(false);
                if (!accepted.Accepted || accepted.SourceId != value.SourceId || accepted.Sequence != value.Sequence
                    || accepted.Owner != value.RewardOwner || accepted.OwnerSequence != value.OwnerSequence
                    || value.RewardOwner is not null && accepted.Completion is null)
                    throw new InvalidDataException("Game has not accepted the exact owner natural-event source and common completion.");
                if (accepted.Completion is { } proof)
                {
                    var root = proof.Finalize.Commit.Plan.Identity;
                    MapNaturalCompletionQualification.Require(value, root, runtime.GetActorAdmission(root.Actor));
                }
                runtime.ConfirmNaturalEvent(value.Scene, value.SourceId, value.Sequence);
                lock (owner.Gate)
                {
                    owner.Pending.Dequeue(); owner.AcceptedPrefix = value.RewardOwner is null ? value.Sequence : value.OwnerSequence;
                    owner.Failure = null; var previous = owner.Changed; owner.Changed = NewNaturalSignal(); previous.TrySetResult();
                }
            }
        }
        catch (Exception error)
        {
            lock (owner.Gate)
            {
                owner.Failure = error; owner.Running = false;
                var previous = owner.Changed; owner.Changed = NewNaturalSignal(); previous.TrySetResult();
            }
            // This source remains retained. A's unresolved natural result does
            // not stop another owner's FIFO or the discovery timer.
        }
    }
    private async Task DrainOwnerNaturalAsync(CharacterOwnerIdentity ownerIdentity, SceneInstanceIdentity scene, long target)
    {
        if (target < 0) throw new InvalidDataException("Retirement natural prefix cannot be negative.");
        if (target == 0) return;
        var owner = naturalOwners.GetOrAdd(new(ownerIdentity, scene), _ => new());
        while (true)
        {
            await DiscoverNaturalOnceAsync().ConfigureAwait(false); Task wait;
            lock (owner.Gate)
            {
                if (owner.AcceptedPrefix >= target) return;
                if (owner.Failure is not null) throw new InvalidDataException("Original owner natural result remains unresolved; no final snapshot is published.", owner.Failure);
                wait = owner.Changed.Task;
            }
            await wait.ConfigureAwait(false);
        }
    }
    private void ForgetNaturalOwner(CharacterOwnerIdentity ownerIdentity, SceneInstanceIdentity scene)
    {
        var key = new NaturalKey(ownerIdentity, scene);
        if (!naturalOwners.TryGetValue(key, out var owner)) return;
        lock (owner.Gate)
        {
            if (owner.Pending.Count != 0 || owner.Failure is not null)
                throw new InvalidDataException("Final retirement cannot forget unresolved owner natural sources.");
            ((ICollection<KeyValuePair<NaturalKey, NaturalOwner>>)naturalOwners).Remove(new(key, owner));
        }
    }
}
