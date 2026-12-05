using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// Ground identity, visibility and pickup claims belong to this Map epoch. A
// claim has no timeout release; only the original joint decision retires it.
public sealed class MapGroundAuthority
{
    private sealed record Entry(GroundTreasure Treasure, Guid Incarnation);
    private sealed class Partition(SceneInstanceIdentity identity)
    {
        internal SceneInstanceIdentity Identity { get; } = identity;
        internal readonly object Gate = new();
        internal readonly Dictionary<uint, Entry> Values = new();
        internal readonly Dictionary<uint, Guid> Claims = new();
        internal readonly Dictionary<Guid, Entry> Roots = new();
        internal readonly HashSet<Guid> Installed = new();
        internal readonly Dictionary<Guid, MapAssetView> Prepared = new();
        internal readonly HashSet<uint> PendingActorIds = new();
        internal int PendingAdded;
        internal long NextExpiryUtcMs = long.MaxValue;
    }
    private readonly ConcurrentDictionary<SceneInstanceIdentity, Partition> partitions = new();
    // This index owns only actual in-flight claims/projections. Release and
    // Abort locate one original scene without enumerating or locking others.
    private readonly ConcurrentDictionary<Guid, Partition> operationScenes = new();
    private readonly SemaphoreSlim operationCapacity = new(MaximumIndexedOperations, MaximumIndexedOperations);
    private const int MaximumGroundPerScene = 2048;
    private const int MaximumIndexedOperations = 65536;

    public void PrepareProjection(Guid operation, SceneInstanceIdentity scene, MapAssetView view)
    {
        var partition = partitions.GetOrAdd(scene, identity => new(identity));
        lock (partition.Gate)
        {
            RequireOriginalScene(operation, partition);
            if (partition.Prepared.ContainsKey(operation)) return;
            if (partition.Values.Count + partition.PendingAdded + view.GroundAdded.Count > MaximumGroundPerScene)
                throw new IOException("Map ground capacity is full before joint acceptance.");
            if (view.GroundAdded.Select(value => value.ActorId).Distinct().Count() != view.GroundAdded.Count
                || view.GroundAdded.Any(treasure => treasure.Scene.MapId != scene.MapKey || treasure.Scene.InstanceId != scene.InstanceId
                    || treasure.ActorId == 0 || treasure.OwnerCharacterId <= 0 || partition.Values.ContainsKey(treasure.ActorId)
                    || partition.PendingActorIds.Contains(treasure.ActorId)))
                throw new InvalidDataException("Map ground proposal has duplicate or invalid identity before joint decision.");
            foreach (var treasure in view.GroundRemoved)
                if (partition.Claims.GetValueOrDefault(treasure.ActorId) != operation
                    || !partition.Values.TryGetValue(treasure.ActorId, out var existing) || existing.Treasure != treasure)
                    throw new InvalidDataException("Ground result has no exact pickup reservation.");
            BindOperation(operation, partition);
            partition.Prepared.Add(operation, view); partition.PendingAdded += view.GroundAdded.Count;
            foreach (var treasure in view.GroundAdded) partition.PendingActorIds.Add(treasure.ActorId);
        }
    }

    public void Install(Guid operation, SceneInstanceIdentity scene, MapAssetView view)
    {
        var partition = FindOperation(operation);
        if (partition.Identity != scene) throw new InvalidDataException("Ground installation changed its original scene.");
        lock (partition.Gate)
        {
            if (partition.Installed.Contains(operation)) return;
            if (!partition.Prepared.ContainsKey(operation))
                throw new InvalidDataException("Map ground was not reserved before joint decision.");
            if (partition.Values.Count + view.GroundAdded.Count > MaximumGroundPerScene
                || view.GroundAdded.Any(treasure => treasure.Scene.MapId != scene.MapKey || treasure.Scene.InstanceId != scene.InstanceId
                    || treasure.ActorId == 0 || treasure.OwnerCharacterId <= 0)
                || view.GroundAdded.Any(treasure => partition.Values.ContainsKey(treasure.ActorId)))
                throw new InvalidDataException("Map ground fixed result has invalid identity or exceeds its scene budget.");
            foreach (var treasure in view.GroundRemoved)
            {
                if (!partition.Values.TryGetValue(treasure.ActorId, out var existing) || existing.Treasure != treasure
                    || partition.Claims.GetValueOrDefault(treasure.ActorId) != operation)
                    throw new InvalidDataException("Map ground removal lacks its exact original pickup claim.");
            }
            foreach (var treasure in view.GroundAdded)
            {
                partition.Values.Add(treasure.ActorId, new(treasure, Guid.NewGuid()));
                partition.NextExpiryUtcMs = Math.Min(partition.NextExpiryUtcMs, treasure.ExpiresUtcMs);
            }
            foreach (var treasure in view.GroundRemoved) partition.Values.Remove(treasure.ActorId);
            partition.Installed.Add(operation);
        }
    }
    public void ReleaseProjection(Guid operation)
    {
        if (!operationScenes.TryGetValue(operation, out var partition)) return;
        lock (partition.Gate)
        {
            RemovePrepared(partition, operation); partition.Installed.Remove(operation);
            ReleaseOperationIfUnused(operation, partition);
        }
    }
    public void AbortProjection(Guid operation)
    {
        if (!operationScenes.TryGetValue(operation, out var partition)) return;
        lock (partition.Gate)
        {
            if (partition.Prepared.ContainsKey(operation) && partition.Installed.Contains(operation))
                throw new InvalidDataException("An installed ground result cannot Abort.");
            RemovePrepared(partition, operation); ReleaseOperationIfUnused(operation, partition);
        }
    }
    public (GroundTreasure Treasure, Guid Incarnation)? PrepareClaim(Guid operation, SceneActorIdentity actor,
        CharacterOwnerIdentity owner, ScenePoint position, uint treasureActor, long now)
    {
        if (operationScenes.TryGetValue(operation, out var original) && original.Identity != actor.Scene)
            throw new InvalidDataException("Pickup replay changed its owner or scene.");
        if (!partitions.TryGetValue(actor.Scene, out var partition)) return null;
        lock (partition.Gate)
        {
            RequireOriginalScene(operation, partition);
            if (partition.Roots.TryGetValue(operation, out var replay))
                return replay.Treasure.OwnerCharacterId == owner.Key.CharacterId
                    ? (replay.Treasure, replay.Incarnation) : throw new InvalidDataException("Pickup replay changed its owner or scene.");
            if (!partition.Values.TryGetValue(treasureActor, out var value) || partition.Claims.ContainsKey(treasureActor)
                || value.Treasure.OwnerCharacterId != owner.Key.CharacterId || value.Treasure.ExpiresUtcMs <= now
                || LocalScenePatrolPosition.DistanceSquared(position, value.Treasure.Position) > 3.6 * 3.6) return null;
            BindOperation(operation, partition);
            partition.Claims.Add(treasureActor, operation); partition.Roots.Add(operation, value);
            return (value.Treasure, value.Incarnation);
        }
    }
    public void ValidateClaim(MapAssetCostRequest request)
    {
        var partition = FindOperation(request.OperationId);
        lock (partition.Gate)
            if (!partition.Roots.TryGetValue(request.OperationId, out var root) || partition.Identity != request.Actor.Scene
                || root.Incarnation != request.GroundIncarnation || root.Treasure != request.Treasure)
                throw new InvalidDataException("Map cost request changed its exact ground claim.");
    }
    public void ReleaseClaim(Guid operation, bool committed)
    {
        if (!operationScenes.TryGetValue(operation, out var partition)) return;
        lock (partition.Gate)
        {
            if (!partition.Roots.TryGetValue(operation, out var root)) return;
            var key = root.Treasure.ActorId;
            if (committed && partition.Values.ContainsKey(key)) throw new InvalidDataException("Pickup completion did not install the exact removal.");
            if (partition.Claims.GetValueOrDefault(key) != operation) throw new InvalidDataException("Pickup claim changed its original operation.");
            partition.Claims.Remove(key); partition.Roots.Remove(operation);
            if (!committed) partition.NextExpiryUtcMs = Math.Min(partition.NextExpiryUtcMs, root.Treasure.ExpiresUtcMs);
            ReleaseOperationIfUnused(operation, partition);
        }
    }
    public IReadOnlyList<GroundTreasure> Visible(SceneInstanceIdentity scene, ScenePoint position, long now, float radius)
    {
        if (!partitions.TryGetValue(scene, out var partition)) return [];
        GroundTreasure[] values, removed; HashSet<uint> hidden;
        lock (partition.Gate)
        {
            var pending = partition.Installed.Select(operation => partition.Prepared[operation]).ToArray();
            hidden = pending.SelectMany(value => value.GroundAdded).Select(value => value.ActorId).ToHashSet();
            values = partition.Values.Values.Select(value => value.Treasure).ToArray();
            removed = pending.SelectMany(value => value.GroundRemoved).ToArray();
        }
        return values.Where(value => !hidden.Contains(value.ActorId)).Concat(removed).Where(value => value.ExpiresUtcMs > now
            && LocalScenePatrolPosition.DistanceSquared(position, value.Position) <= (double)radius * radius)
            .OrderBy(value => value.ActorId).ToArray();
    }
    public void Expire(SceneInstanceIdentity scene, long now)
    {
        if (!partitions.TryGetValue(scene, out var partition)) return;
        lock (partition.Gate)
        {
            if (now < partition.NextExpiryUtcMs) return;
            foreach (var pair in partition.Values.Where(pair => pair.Value.Treasure.ExpiresUtcMs <= now && !partition.Claims.ContainsKey(pair.Key)).ToArray())
                partition.Values.Remove(pair.Key);
            partition.NextExpiryUtcMs = partition.Values.Where(pair => !partition.Claims.ContainsKey(pair.Key))
                .Select(pair => pair.Value.Treasure.ExpiresUtcMs).DefaultIfEmpty(long.MaxValue).Min();
        }
    }
    private Partition FindOperation(Guid operation) => operationScenes.TryGetValue(operation, out var partition)
        ? partition : throw new InvalidDataException("Map ground has no original in-flight operation.");
    private void RequireOriginalScene(Guid operation, Partition partition)
    {
        if (operationScenes.TryGetValue(operation, out var original) && original != partition)
            throw new InvalidDataException("Ground operation changed its original scene incarnation.");
    }
    private void BindOperation(Guid operation, Partition partition)
    {
        while (true)
        {
            if (operationScenes.TryGetValue(operation, out var original))
            {
                if (original != partition) throw new InvalidDataException("Ground operation changed its original scene incarnation.");
                return;
            }
            if (!operationCapacity.Wait(0)) throw new IOException("Map in-flight ground identity metadata capacity is full before acceptance.");
            if (operationScenes.TryAdd(operation, partition)) return;
            operationCapacity.Release();
        }
    }
    private static void RemovePrepared(Partition partition, Guid operation)
    {
        if (!partition.Prepared.Remove(operation, out var view)) return;
        partition.PendingAdded -= view.GroundAdded.Count;
        foreach (var treasure in view.GroundAdded) partition.PendingActorIds.Remove(treasure.ActorId);
    }
    private void ReleaseOperationIfUnused(Guid operation, Partition partition)
    {
        if (partition.Prepared.ContainsKey(operation) || partition.Roots.ContainsKey(operation)) return;
        if (((ICollection<KeyValuePair<Guid, Partition>>)operationScenes).Remove(new(operation, partition))) operationCapacity.Release();
    }
}
