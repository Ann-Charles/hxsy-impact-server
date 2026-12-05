using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public enum BuffSourceKind { ItemRecovery, Combat, Fury }
public enum BuffClockDomain { Utc, Scene }
public sealed record BuffSourceIdentity(BuffSourceKind Kind, CombatEffectEntity Owner, string Origin);
public sealed record BuffDisplayState(BuffSourceIdentity Identity, uint EffectId, uint SourceKey,
    CurrentBuffPresentation Presentation, BuffClockDomain Clock, long? DeadlineTicks,
    bool MultipleSources = false, long Generation = 0)
{
    public bool Periodic { get; init; }
    public bool IsExpired(BuffDisplayTime at) => DeadlineTicks is { } deadline
        && deadline <= (Clock == BuffClockDomain.Utc ? at.UtcTicks : at.SceneElapsed.Ticks);

    public byte[] Render(BuffDisplayTime at, byte revision)
    {
        if (DeadlineTicks is not { } deadline)
            return BuffPackets.AddPermanent(Identity.Owner.ActorId, EffectId, SourceKey, Presentation, revision);
        var remaining = checked(deadline - (Clock == BuffClockDomain.Utc ? at.UtcTicks : at.SceneElapsed.Ticks));
        if (remaining <= 0) throw new InvalidDataException("An expired buff needs a committed removal, not an active view.");
        var ms = remaining / TimeSpan.TicksPerMillisecond + (remaining % TimeSpan.TicksPerMillisecond == 0 ? 0 : 1);
        return BuffPackets.AddFinite(Identity.Owner.ActorId, EffectId, ms, SourceKey, Presentation, revision);
    }
}

public readonly record struct BuffDisplayTime(long UtcTicks, TimeSpan SceneElapsed)
{
    public static BuffDisplayTime FromUtcMilliseconds(long now, TimeSpan sceneElapsed = default)
        => new(checked(now * TimeSpan.TicksPerMillisecond), sceneElapsed);
}

// Observer-local presentation only. Durable recovery and the transactional
// combat graph remain the authorities for ticks, stacking, expiry and rollback.
public sealed class BuffDisplayLifecycle
{
    private sealed record Pending(TimeSpan Due, byte Revision);
    private Dictionary<BuffSourceIdentity, BuffDisplayState> active = new();
    private Dictionary<(CombatEffectEntity Owner, uint Effect), Pending> pending = new();
    private long version;
    private TimeSpan lastNow;
    public static readonly TimeSpan RemovalRefreshDelay = TimeSpan.FromMilliseconds(250);

    public sealed class Publication
    {
        private readonly Action commit;
        internal Publication(IEnumerable<byte[]> packets, Action commit)
        { Packets = Array.AsReadOnly(packets.ToArray()); this.commit = commit; }
        public IReadOnlyList<byte[]> Packets { get; }
        // The host calls this only after successful transport under its publication gate.
        public void Commit() => commit();
    }

    public Publication Prepare(BuffSourceKind kind, IReadOnlyList<BuffDisplayState> desired,
        BuffDisplayTime at, TimeSpan now, Func<CombatEffectEntity, bool> visible, Func<byte> nextRevision)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(visible);
        ArgumentNullException.ThrowIfNull(nextRevision);
        if (!Enum.IsDefined(kind) || now < lastNow || at.UtcTicks < 0 || at.SceneElapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(now));
        var incoming = new Dictionary<BuffSourceIdentity, BuffDisplayState>();
        foreach (var view in desired)
        {
            if (view is null || view.Identity is null || view.Identity.Kind != kind
                || view.Identity.Owner.ActorId == 0 || view.Identity.Owner.Incarnation == Guid.Empty
                || string.IsNullOrWhiteSpace(view.Identity.Origin) || !Enum.IsDefined(view.Clock)
                || view.Presentation is null || view.Presentation.Group != 0
                || !visible(view.Identity.Owner) || !incoming.TryAdd(view.Identity, view))
                throw new InvalidDataException("Buff source, exact owner, ordinary metadata and origin must be qualified.");
            _ = view.Render(at, 0); // Validate the whole snapshot before any transport/revision.
        }
        var next = active.Where(pair => pair.Key.Kind != kind).ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var pair in incoming) next.Add(pair.Key, pair.Value);
        // SQL row IDs, caster/graph origins and native source keys are separate.
        // Reject an unqualified cross-provider collision rather than choosing a winner.
        foreach (var group in next.Values.GroupBy(view => (view.Identity.Owner, view.EffectId)))
            if (group.Count() > 1 && (!group.All(view => view.MultipleSources)
                || group.Select(view => view.SourceKey).Distinct().Count() != group.Count()))
            {
                // The RPC ledger intentionally omits arbitrary handler error
                // messages. Keep these bounded, non-secret native identities
                // at the qualification boundary so a failed observer can be
                // attributed without weakening the collision guard.
                Console.Error.WriteLine($"Buff native identity collision: actor={group.Key.Owner.ActorId}; "
                    + $"incarnation={group.Key.Owner.Incarnation:N}; effect={group.Key.EffectId}; "
                    + $"sources={string.Join(',', group.Select(view => $"{view.Identity.Kind}/{view.SourceKey}/{view.MultipleSources}"))}.");
                throw new InvalidDataException($"Buff native identity collision: actor={group.Key.Owner.ActorId}, effect={group.Key.EffectId}.");
            }
        var cleanup = new Dictionary<(CombatEffectEntity Owner, uint Effect), Pending>(pending);
        var packets = new List<byte[]>();
        var changed = next.Values.Where(view => visible(view.Identity.Owner) && incoming.ContainsKey(view.Identity)
            && (!active.TryGetValue(view.Identity, out var old) || !SamePresentation(old, view))).ToArray();
        // Impact's signed-negative actor cache APPENDS every S17501, whereas
        // S28356 erases only one matching effect/source record. The live
        // multisource map also ignores an existing key instead of refreshing it.
        // Replace that exact native slot before publishing a real renewal.
        var replacements = changed.Where(NeedsNativeReplacement).Select(NativeSlot).ToHashSet();
        var initialRemovals = active.Values.Where(previous => visible(previous.Identity.Owner)
            && (replacements.Contains(NativeSlot(previous)) || previous.Identity.Kind == kind
            && !(incoming.TryGetValue(previous.Identity, out var current)
                && current.EffectId == previous.EffectId && current.SourceKey == previous.SourceKey)
            && !next.Values.Any(view => view.Identity.Owner == previous.Identity.Owner
                && view.EffectId == previous.EffectId && view.SourceKey == previous.SourceKey))).ToArray();
        var removedEffects = initialRemovals.Select(view => (view.Identity.Owner, view.EffectId)).ToHashSet();
        // S28356 removes the effect-wide secondary index even when another
        // native source remains. Before rebuilding that index, also remove
        // surviving cache/multisource slots; a bare re-add duplicates biology
        // cache records and cannot restore a multisource live secondary index.
        // All removals precede all adds, including another provider's sources.
        var removals = active.Values.Where(view => visible(view.Identity.Owner)
            && (initialRemovals.Contains(view) || NeedsNativeReplacement(view)
                && removedEffects.Contains((view.Identity.Owner, view.EffectId)))).ToArray();
        var additions = next.Values.Where(view => visible(view.Identity.Owner)
            && (changed.Contains(view)
                || removedEffects.Contains((view.Identity.Owner, view.EffectId)) && !view.IsExpired(at))).ToArray();
        foreach (var view in additions) _ = view.Render(at, 0);
        foreach (var previous in active.Values.Where(view => view.Identity.Kind == kind))
        {
            var key = (previous.Identity.Owner, previous.EffectId);
            if (!visible(previous.Identity.Owner)) { cleanup.Remove(key); continue; }
        }
        foreach (var previous in removals)
        {
            var key = (previous.Identity.Owner, previous.EffectId);
            var revision = nextRevision();
            packets.Add(BuffPackets.Remove(previous.Identity.Owner.ActorId, previous.EffectId, previous.SourceKey, revision));
            cleanup[key] = new(now + RemovalRefreshDelay, revision);
        }
        foreach (var current in additions) packets.Add(current.Render(at, nextRevision()));
        // S28336 is effect-wide: any live source/provider cancels old cleanup.
        foreach (var current in next.Values) cleanup.Remove((current.Identity.Owner, current.EffectId));
        return Build(packets, next, cleanup, now);
    }

    public Publication PrepareRefresh(TimeSpan now, Func<CombatEffectEntity, bool> visible)
    {
        ArgumentNullException.ThrowIfNull(visible);
        if (now < lastNow) throw new ArgumentOutOfRangeException(nameof(now));
        var next = active.Where(pair => visible(pair.Key.Owner)).ToDictionary(pair => pair.Key, pair => pair.Value);
        var cleanup = new Dictionary<(CombatEffectEntity Owner, uint Effect), Pending>(pending);
        var packets = new List<byte[]>();
        foreach (var (key, item) in pending)
        {
            if (!visible(key.Owner) || next.Values.Any(view => view.Identity.Owner == key.Owner && view.EffectId == key.Effect))
                cleanup.Remove(key);
            else if (now >= item.Due)
            {
                packets.Add(BuffPackets.RemovalPresentationRefresh(key.Owner.ActorId, key.Effect, item.Revision));
                cleanup.Remove(key);
            }
        }
        return Build(packets, next, cleanup, now);
    }

    public void Clear()
    { active.Clear(); pending.Clear(); version++; }

    private static bool NeedsNativeReplacement(BuffDisplayState view)
        => unchecked((int)view.Identity.Owner.ActorId) < 0 || view.MultipleSources;

    private static (CombatEffectEntity Owner, uint Effect, uint Source) NativeSlot(BuffDisplayState view)
        => (view.Identity.Owner, view.EffectId, view.SourceKey);

    private static bool SamePresentation(BuffDisplayState previous, BuffDisplayState current)
    {
        // The periodic clock reschedules from actual dispatch time; small
        // scene delays slide its authoritative end without reapplying a buff.
        // Keep aging the native icon instead of replaying its add animation.
        // AppliedAt/Generation, stack, source and every other displayed field
        // still distinguish real renewal. Re-entry uses the latest deadline.
        if (previous.Identity.Kind == BuffSourceKind.Combat && previous.Clock == BuffClockDomain.Scene
            && previous.Periodic && current.Periodic
            && previous.DeadlineTicks.HasValue && current.DeadlineTicks.HasValue)
            previous = previous with { DeadlineTicks = current.DeadlineTicks };
        return previous == current;
    }

    private Publication Build(List<byte[]> packets, Dictionary<BuffSourceIdentity, BuffDisplayState> next,
        Dictionary<(CombatEffectEntity Owner, uint Effect), Pending> cleanup, TimeSpan now)
    {
        var preparedVersion = version;
        return new(packets, () =>
        {
            if (version != preparedVersion) throw new InvalidOperationException("Stale or repeated buff publication.");
            active = next; pending = cleanup; lastNow = now; version++;
        });
    }
}
