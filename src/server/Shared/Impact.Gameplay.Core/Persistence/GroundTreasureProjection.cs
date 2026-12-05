using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// Business-target-owned, active-scene-only projection. Database receipts remain
// authoritative; only committed changes enter this disposable visibility state.
internal sealed class GroundTreasureProjection
{
    private readonly ConcurrentDictionary<SceneInstanceKey, Entry> scenes = new();
    internal GroundTreasure? Find(SceneInstanceKey scene, uint actor)
    {
        if (!scenes.TryGetValue(scene, out var entry)) return null;
        lock (entry.Gate) return entry.Loaded && !entry.Retired ? entry.Values.GetValueOrDefault(actor) : null;
    }
    internal sealed class Entry
    {
        internal readonly object Gate = new();
        internal readonly Dictionary<uint, GroundTreasure> Values = new();
        internal readonly HashSet<uint> PendingAdded = [], PendingRemoved = [];
        internal readonly HashSet<uint> PickupClaims = [], ExpirationClaims = [];
        // IDs are allocated once; a consumed actor must never reappear when
        // an older insert receipt or first-load SELECT finishes later.
        internal readonly HashSet<uint> Removed = [];
        internal bool Loaded, Loading, Retired;
        internal int Users, InFlight;
    }

    // Claims are short metadata changes, not locks held across calculation or
    // SQL. Once an in-memory pickup is accepted, PendingRemoved takes over its
    // protection until the frozen asset batch has a durable acknowledgement.
    internal PickupClaim? TryClaimPickup(SceneInstanceKey scene, uint actor, long character, long now)
    {
        if (!scenes.TryGetValue(scene, out var entry)) return null;
        lock (entry.Gate)
        {
            if (entry.Retired || !entry.Loaded || entry.ExpirationClaims.Contains(actor)
                || entry.PendingRemoved.Contains(actor) || entry.PickupClaims.Contains(actor)
                || !entry.Values.TryGetValue(actor, out var treasure)
                || treasure.OwnerCharacterId != character || treasure.ExpiresUtcMs <= now) return null;
            entry.PickupClaims.Add(actor); entry.InFlight++;
            return new(this, scene, entry, treasure);
        }
    }

    internal ExpirationClaim ClaimExpiration(SceneInstanceKey scene, IReadOnlyList<uint> candidates)
    {
        while (true)
        {
            var entry = scenes.GetOrAdd(scene, _ => new());
            lock (entry.Gate)
            {
                if (entry.Retired) continue;
                var selected = candidates.Distinct().Where(actor => !entry.PickupClaims.Contains(actor)
                    && !entry.PendingRemoved.Contains(actor) && !entry.ExpirationClaims.Contains(actor)).ToArray();
                foreach (var actor in selected)
                {
                    entry.ExpirationClaims.Add(actor);
                    // Candidates are already proven expired by the database
                    // read. Expiry revokes pickup eligibility even if DELETE's
                    // commit acknowledgement is lost. A request carrying an
                    // older timestamp must not resurrect that source row.
                    entry.Values.Remove(actor); entry.Removed.Add(actor);
                }
                entry.InFlight++;
                return new(this, scene, entry, selected);
            }
        }
    }

    internal sealed class PickupClaim(GroundTreasureProjection owner, SceneInstanceKey scene, Entry entry,
        GroundTreasure treasure) : IDisposable
    {
        private int released;
        internal GroundTreasure Treasure => treasure;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            lock (entry.Gate)
            { entry.PickupClaims.Remove(treasure.ActorId); entry.InFlight--; owner.TryRetire(scene, entry); }
        }
    }

    internal sealed class ExpirationClaim(GroundTreasureProjection owner, SceneInstanceKey scene, Entry entry,
        uint[] actors) : IDisposable
    {
        private int released;
        internal IReadOnlyList<uint> Actors { get; } = Array.AsReadOnly(actors);
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            lock (entry.Gate)
            {
                foreach (var actor in actors) entry.ExpirationClaims.Remove(actor);
                entry.InFlight--; owner.TryRetire(scene, entry);
            }
        }
    }

    internal Lease Acquire(SceneInstanceKey scene, Func<IReadOnlyList<GroundTreasure>> load)
    {
        while (true)
        {
            var entry = scenes.GetOrAdd(scene, _ => new());
            lock (entry.Gate)
            {
                if (entry.Retired) continue;
                if (entry.Loaded) { entry.Users++; return new(this, scene, entry); }
                if (entry.Loading) { Monitor.Wait(entry.Gate); continue; }
                entry.Loading = true; entry.InFlight++;
            }
            try
            {
                var snapshot = load(); // No projection gate or scene gate owns SQL.
                lock (entry.Gate)
                {
                    foreach (var treasure in snapshot)
                        if (!entry.Values.ContainsKey(treasure.ActorId) && !entry.Removed.Contains(treasure.ActorId)
                            && !entry.PendingRemoved.Contains(treasure.ActorId))
                            entry.Values[treasure.ActorId] = treasure;
                    entry.Loaded = true; entry.Users++;
                    return new(this, scene, entry);
                }
            }
            finally
            {
                lock (entry.Gate)
                {
                    entry.Loading = false; entry.InFlight--;
                    Monitor.PulseAll(entry.Gate);
                    TryRetire(scene, entry);
                }
            }
        }
    }

    internal void Commit(IReadOnlyList<GroundTreasure> added,
        IReadOnlyList<(SceneInstanceKey Scene, uint Actor)> removed, Action commit, bool pending = false)
    {
        var keys = added.Select(t => t.Scene).Concat(removed.Select(t => t.Scene)).Distinct()
            .OrderBy(s => s.MapId, StringComparer.Ordinal).ThenBy(s => s.InstanceId).ToArray();
        var held = new List<(SceneInstanceKey Scene, Entry Entry)>();
        while (true)
        {
            held.Clear();
            try
            {
                foreach (var key in keys)
                {
                    var entry = scenes.GetOrAdd(key, _ => new());
                    Monitor.Enter(entry.Gate); held.Add((key, entry));
                    if (entry.Retired) break;
                }
                if (held.Any(e => e.Entry.Retired)) continue;
                foreach (var (_, entry) in held) entry.InFlight++;
                break;
            }
            finally { for (var i = held.Count - 1; i >= 0; i--) Monitor.Exit(held[i].Entry.Gate); }
        }
        try
        {
            commit(); // Transaction atomicity is unchanged; visibility is published only after success.
            // Atomic multi-scene publication takes only short metadata gates.
            foreach (var (_, entry) in held) Monitor.Enter(entry.Gate);
            try
            {
                foreach (var (key, entry) in held)
                {
                    foreach (var treasure in added.Where(t => t.Scene == key))
                    {
                        if (!entry.Removed.Contains(treasure.ActorId) && !entry.PendingRemoved.Contains(treasure.ActorId)) entry.Values[treasure.ActorId] = treasure;
                        if (pending) entry.PendingAdded.Add(treasure.ActorId);
                    }
                    foreach (var treasure in removed.Where(t => t.Scene == key))
                    {
                        entry.Values.Remove(treasure.Actor); entry.Removed.Add(treasure.Actor);
                        if (pending) entry.PendingRemoved.Add(treasure.Actor);
                    }
                }
            }
            finally { for (var i = held.Count - 1; i >= 0; i--) Monitor.Exit(held[i].Entry.Gate); }
        }
        finally
        {
            foreach (var (key, entry) in held)
                lock (entry.Gate) { entry.InFlight--; TryRetire(key, entry); }
        }
    }

    private void TryRetire(SceneInstanceKey scene, Entry entry)
    {
        // Tombstones cover only overlapping receipts/loads. Persistent pending
        // removals have their own marker, so active scenes do not retain every
        // consumed actor for the lifetime of the server.
        if (entry.Loaded && entry.InFlight == 0) entry.Removed.Clear();
        if (!entry.Retired && entry.Users == 0 && entry.InFlight == 0
            && entry.PendingAdded.Count + entry.PendingRemoved.Count == 0) Retire(scene, entry);
    }

    private void Retire(SceneInstanceKey scene, Entry entry)
    {
        entry.Retired = true;
        ((ICollection<KeyValuePair<SceneInstanceKey, Entry>>)scenes).Remove(new(scene, entry));
        entry.Values.Clear(); entry.Removed.Clear();
    }

    internal void AcknowledgePending(CharacterAssetBatch batch)
    {
        foreach (var key in batch.GroundAdded.Select(t => t.Scene).Concat(batch.GroundRemoved.Select(t => t.Scene)).Distinct())
            if (scenes.TryGetValue(key, out var entry))
                lock (entry.Gate)
                {
                    foreach (var treasure in batch.GroundAdded.Where(t => t.Scene == key)) entry.PendingAdded.Remove(treasure.ActorId);
                    foreach (var treasure in batch.GroundRemoved.Where(t => t.Scene == key)) entry.PendingRemoved.Remove(treasure.ActorId);
                    TryRetire(key, entry);
                }
    }

    internal sealed class Lease(GroundTreasureProjection owner, SceneInstanceKey scene, Entry entry) : IDisposable
    {
        private bool disposed;
        internal IReadOnlyList<GroundTreasure> Snapshot(long nowUtcMs)
        {
            lock (entry.Gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                return entry.Values.Values.Where(t => t.ExpiresUtcMs > nowUtcMs).OrderBy(t => t.ActorId).ToArray();
            }
        }
        public void Dispose()
        {
            lock (entry.Gate)
            {
                if (disposed) return;
                disposed = true;
                entry.Users--; owner.TryRetire(scene, entry);
            }
        }
    }
}
