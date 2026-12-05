using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public readonly record struct CombatEffectEntity(uint ActorId, Guid Incarnation);
public enum CandidateEffectConditionResult { Satisfied, Suppressed, Unknown }
public enum CandidateEffectGate { RefreshCondition, StartAndOnce, StartPeriodicAndOnce, Start, Once }
public enum CandidateEffectChangeKind { Added, Refreshed, Removed, Expired }
public sealed record CandidateCombatEffectInstance(Guid InstanceId, CurrentCombatEffectDefinition Definition,
    CombatEffectEntity Caster, ushort Level, ushort Stack, TimeSpan AppliedAt, TimeSpan? ExpiresAt)
{
    // Immutable, scene-local evidence of the exact typed Once operations tried
    // by this admission. It is not persisted or sent across service boundaries.
    [System.Text.Json.Serialization.JsonIgnore]
    internal IReadOnlyList<CandidateEffectOnceCommand> AttemptedShortOwnerResources { get; init; } = [];
}
public sealed record CandidateEffectChange(CandidateEffectChangeKind Kind,
    CandidateCombatEffectInstance Before, CandidateCombatEffectInstance? After = null);
public sealed record CandidateEffectMutation(bool Accepted, bool Suppressed, int AppliedStackDelta,
    IReadOnlyList<CandidateEffectChange> Changes, string? Reason = null);

// V15 Add/CheckSameEnchant/Reset candidate lifecycle. This owns instances and
// emits transitions, not macro execution or cast permission. Scene adapters
// must qualify and execute every command/rollback alongside these transitions.
public sealed class CandidateCombatEffectLifecycle
{
    private readonly Dictionary<Guid, CandidateCombatEffectInstance> active = new();
    private TimeSpan lastNow;
    private IReadOnlyList<CandidateCombatEffectInstance>? cachedSnapshot;
    private SceneKnownEnchantState? cachedKnownState;

    public CandidateCombatEffectLifecycle(CombatEffectEntity owner)
    {
        ValidateEntity(owner);
        Owner = owner;
    }

    public CombatEffectEntity Owner { get; }
    public IReadOnlyList<CandidateCombatEffectInstance> Snapshot => cachedSnapshot ??= Array.AsReadOnly(active.Values
        .OrderBy(e => e.Definition.EffectId).ThenBy(e => e.Caster.ActorId).ThenBy(e => e.InstanceId).ToArray());

    public SceneKnownEnchantState KnownState => cachedKnownState ??= Known(active.Values);

    // An exact observation borrows the current immutable instance. It neither
    // advances clocks nor rebuilds the sorted whole-owner snapshot.
    internal bool TryGetInstance(Guid instanceId, [NotNullWhen(true)] out CandidateCombatEffectInstance? instance)
        => active.TryGetValue(instanceId, out instance);

    // A scene transaction works on detached owners; unknown descendant
    // commands can then abort without exposing partial state or attributes.
    internal CandidateCombatEffectLifecycle Fork()
    {
        // These read values contain only frozen instances and read-only maps.
        // Detached work can share them until its own first actual mutation.
        var copy = new CandidateCombatEffectLifecycle(Owner)
        { lastNow = lastNow, cachedSnapshot = cachedSnapshot, cachedKnownState = cachedKnownState };
        foreach (var pair in active) copy.active.Add(pair.Key, pair.Value);
        return copy;
    }

    // Native Once executes while the new/reset parent is absent from indices.
    // These operations are internal to the transaction dispatcher, never
    // public gameplay removal and never attribute rollback.
    internal CandidateCombatEffectInstance Detach(Guid instanceId)
    {
        var instance = active[instanceId];
        active.Remove(instanceId);
        InvalidateReads();
        return instance;
    }
    internal void Attach(CandidateCombatEffectInstance instance)
    {
        active.Add(instance.InstanceId, instance);
        InvalidateReads();
    }
    internal void SetDeadline(Guid instanceId, TimeSpan? deadline)
    {
        active[instanceId] = active[instanceId] with { ExpiresAt = deadline };
        InvalidateReads();
    }

    internal CandidateEffectChange DiminishStack(Guid instanceId, ushort amount)
    {
        if (amount == 0 || !active.TryGetValue(instanceId, out var previous) || amount > previous.Stack)
            throw new InvalidDataException("effect-owned-stack-decrement-unqualified");
        if (amount == previous.Stack)
        {
            active.Remove(instanceId); InvalidateReads();
            return new(CandidateEffectChangeKind.Removed, previous);
        }
        var next = previous with { Stack = checked((ushort)(previous.Stack - amount)) };
        active[instanceId] = next; InvalidateReads();
        return new(CandidateEffectChangeKind.Refreshed, previous, next);
    }

    public IReadOnlyList<CandidateEffectChange> RemoveInstance(Guid instanceId,
        CandidateEffectChangeKind kind = CandidateEffectChangeKind.Removed)
    {
        if (kind is not (CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired))
            throw new ArgumentException("A removal transition is required.");
        var changes = new List<CandidateEffectChange>();
        if (active.TryGetValue(instanceId, out var instance)) Remove(instance, kind, changes);
        return changes.AsReadOnly();
    }

    // -2 is permanent; -1 belongs to the direct command dispatcher. Other
    // signed values (including zero) create finite, possibly past deadlines.
    public CandidateEffectMutation Apply(CurrentCombatEffectDefinition definition, CombatEffectEntity caster,
        ushort level, int stackDelta, int durationTenths, TimeSpan now,
        Func<CandidateEffectGate, SceneKnownEnchantState, CandidateEffectConditionResult> qualify)
        => ApplyCore(definition, caster, level, stackDelta, durationTenths, now, qualify, false);

    // The runtime dispatches old due instances once before a command graph.
    // New zero/negative-duration children remain indexed until the next
    // dispatch, so siblings can observe them without silently expiring them.
    internal CandidateEffectMutation ApplyInExecution(CurrentCombatEffectDefinition definition, CombatEffectEntity caster,
        ushort level, int stackDelta, int durationTenths, TimeSpan now,
        Func<CandidateEffectGate, SceneKnownEnchantState, CandidateEffectConditionResult> qualify, bool preventRepeat = false, bool calendarResolved = false)
        => ApplyCore(definition, caster, level, stackDelta, durationTenths, now, qualify, true, preventRepeat, calendarResolved);

    private CandidateEffectMutation ApplyCore(CurrentCombatEffectDefinition definition, CombatEffectEntity caster,
        ushort level, int stackDelta, int durationTenths, TimeSpan now,
        Func<CandidateEffectGate, SceneKnownEnchantState, CandidateEffectConditionResult> qualify,
        bool dueEventsDispatched, bool preventRepeat = false, bool calendarResolved = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(qualify);
        ValidateEntity(caster);
        ValidateTime(now);
        if (definition.EffectId is 0 or > int.MaxValue || level > short.MaxValue
            || definition.SourceSha256.Length != 64 || definition.RawFields.Count != 63)
            throw new ArgumentException("Current effect identity, signed stack domain and detached source are required.");
        if (durationTenths == -1)
            return Reject("effect-direct-command-requires-dispatcher");
        if (durationTenths < -2)
            return Reject("effect-negative-duration-requires-qualified-child-source");
        if ((definition.Flags & 0x2000400) != 0 && !calendarResolved)
            return Reject("effect-daily-expiry-needs-calendar-owner");
        // Expiry dispatch/rollback belongs to the caller. Do not silently
        // erase expired instances and lose their end commands during Apply.
        if (!dueEventsDispatched && active.Values.Any(e => e.ExpiresAt is { } end && now >= end))
            return Reject("effect-expiry-transitions-must-be-settled");
        var sameId = active.Values.Where(e => e.Definition.EffectId == definition.EffectId
            && e.Definition.IsEventProjection == definition.IsEventProjection).ToArray();
        if (sameId.Any(e => e.Definition.SourceSha256 != definition.SourceSha256
            || !e.Definition.RawFields.SequenceEqual(definition.RawFields)))
            return Reject("effect-definition-changed-before-refresh");
        var previous = sameId.SingleOrDefault(e => !definition.MultipleSources || e.Caster.ActorId == caster.ActorId);
        if (previous is not null && previous.Caster.ActorId == caster.ActorId
            && previous.Caster.Incarnation != caster.Incarnation)
            return Reject("effect-caster-incarnation-changed");
        if (previous is not null && (preventRepeat || (definition.Flags & 0x200) != 0))
            return Reject("effect-definition-rejects-repeat");
        // V15 CheckSameEnchant permits zero as its explicit level override;
        // flag0x8000 bypasses the ordinary lower-level rejection.
        if (previous is not null && level != 0 && level < previous.Level && (definition.Flags & 0x8000) == 0)
            return Reject("effect-level-below-existing");
        // The source eviction branch is separate from layer saturation.
        // Do not silently create an unlimited source family without its owner.
        if (previous is null && definition.MultipleSources && sameId.Length >= 10)
            return Reject("effect-multisource-eviction-needs-mapping");
        var replacing = previous is not null && definition.MaximumStack == 1 && level > previous.Level;
        var conflicts = previous is not null && !replacing || definition.ConflictGroup == 0 ? [] : active.Values
            .Where(e => e.Definition.ConflictGroup == definition.ConflictGroup
                && e.Definition.EffectId != definition.EffectId).ToArray();
        if (conflicts.Any(e => (!definition.MultipleSources || e.Caster.ActorId == caster.ActorId)
            && (definition.Priority < e.Definition.Priority
            || definition.Priority == e.Definition.Priority && level < e.Level)))
            return Reject("effect-conflict-has-higher-priority-or-level");
        // Max-one higher-level applications remove the old instance and add
        // a new one (B51F80/B52100), rather than treating it as a refresh.
        var oldStack = replacing ? 0 : previous?.Stack ?? 0;
        var normalized = definition.MaximumStack == 1 ? Math.Sign(stackDelta) : stackDelta;
        var newStack = (int)Math.Clamp((long)oldStack + normalized, 0L, definition.MaximumStack);
        var appliedDelta = newStack - oldStack;
        if (previous is not null && !replacing)
        {
            var refreshCondition = qualify(CandidateEffectGate.RefreshCondition, KnownState);
            if (refreshCondition == CandidateEffectConditionResult.Unknown)
                return Reject("effect-refresh-condition-state-unknown");
            if (refreshCondition == CandidateEffectConditionResult.Suppressed)
                return new(true, true, 0, [], "effect-refresh-condition-false");
            if (refreshCondition != CandidateEffectConditionResult.Satisfied)
                throw new ArgumentException("Invalid refresh condition result.");
        }
        var beforeConditions = active.Values.Except(conflicts);
        // Reset removes type indices, but exact-ID conditions still see the
        // old stack until Once finishes and Start increments it.
        if (previous is not null) beforeConditions = beforeConditions.Where(e => e.InstanceId != previous.InstanceId);
        var gate = previous is null || replacing ? CandidateEffectGate.StartAndOnce
            : appliedDelta > 0 ? CandidateEffectGate.StartPeriodicAndOnce
            : appliedDelta == 0 ? CandidateEffectGate.Once : CandidateEffectGate.Start;
        var conditionState = Known(beforeConditions);
        if (previous is not null && !replacing)
        {
            var stacks = conditionState.Stacks.ToDictionary();
            var key = SceneEnchantIdentity.Key(previous.Definition);
            // The refresh predicate observes this exact previous namespace.
            // It does not choose between another caster's unequal stacks.
            if (stacks.TryGetValue(key, out var other) && other != previous.Stack)
                conditionState = conditionState with { IsComplete = false };
            else stacks[key] = previous.Stack;
            conditionState = conditionState with { Stacks = new ReadOnlyDictionary<uint, ushort>(stacks) };
        }
        var condition = qualify(gate, conditionState);
        if (condition == CandidateEffectConditionResult.Unknown) return Reject("effect-start-condition-state-unknown");
        if (condition is not (CandidateEffectConditionResult.Satisfied or CandidateEffectConditionResult.Suppressed))
            throw new ArgumentException("Invalid effect condition result.");
        // B52754 removes conflicts before B52890 checks the new start gate.
        // False gates suppress the new registration; old conflict removals
        // remain real transitions and must still execute their cleanup.
        var changes = new List<CandidateEffectChange>();
        foreach (var conflict in conflicts) Remove(conflict, CandidateEffectChangeKind.Removed, changes);
        if (replacing) Remove(previous!, CandidateEffectChangeKind.Removed, changes);
        if (condition == CandidateEffectConditionResult.Suppressed)
        {
            // Reset failure is followed by RemoveByEnchant at B51ECF.
            if (previous is not null && !replacing) Remove(previous, CandidateEffectChangeKind.Removed, changes);
            return Result(true, 0, changes, "effect-start-condition-false");
        }
        if (newStack == 0)
        {
            if (previous is not null && !replacing) Remove(previous, CandidateEffectChangeKind.Removed, changes);
            return Result(false, appliedDelta, changes);
        }
        // CheckSameEnchant B51FBB overwrites the duration even if the old
        // instance was permanent. DurationRefresh B4C540 is a different API.
        // Refresh updates the caster/level but retains the instance identity.
        var deadline = durationTenths == -2
            ? (TimeSpan?)null : now + TimeSpan.FromMilliseconds(durationTenths * 100L);
        var instance = new CandidateCombatEffectInstance(replacing || previous is null ? Guid.NewGuid() : previous.InstanceId,
            Freeze(definition), caster, level, checked((ushort)newStack), now, deadline);
        active[instance.InstanceId] = instance;
        InvalidateReads();
        changes.Add(previous is null || replacing
            ? new(CandidateEffectChangeKind.Added, instance)
            : new(CandidateEffectChangeKind.Refreshed, previous, instance));
        return Result(false, appliedDelta, changes);
    }

    public IReadOnlyList<CandidateEffectChange> Expire(TimeSpan now)
    {
        ValidateTime(now);
        // Periodic native effects run even their last partial-period command
        // before removal. The clock/command owner must settle that dispatch;
        // expiry-only cleanup cannot silently skip it.
        if (active.Values.Any(e => e.ExpiresAt is { } end && now >= end && e.Definition.PeriodTenths != 0))
            throw new InvalidOperationException("Periodic effect dispatch must be settled before lifecycle removal.");
        var changes = new List<CandidateEffectChange>();
        foreach (var instance in active.Values.Where(e => e.ExpiresAt is { } end && now >= end).ToArray())
            Remove(instance, CandidateEffectChangeKind.Expired, changes);
        return changes.AsReadOnly();
    }

    // Macro1823 removes each referenced target ID across sources; ordinary
    // codec removals use the retained caster/source discriminator per instance.
    public IReadOnlyList<CandidateEffectChange> RemoveIds(IEnumerable<uint> effectIds)
    {
        ArgumentNullException.ThrowIfNull(effectIds);
        var ids = effectIds.ToHashSet();
        if (ids.Any(id => id is 0 or > int.MaxValue)) throw new ArgumentException("Positive current effect IDs are required.");
        var changes = new List<CandidateEffectChange>();
        foreach (var instance in active.Values.Where(e => ids.Contains(e.Definition.EffectId)).ToArray())
            Remove(instance, CandidateEffectChangeKind.Removed, changes);
        return changes.AsReadOnly();
    }

    private void Remove(CandidateCombatEffectInstance instance, CandidateEffectChangeKind kind,
        List<CandidateEffectChange> changes)
    {
        active.Remove(instance.InstanceId);
        InvalidateReads();
        changes.Add(new(kind, instance));
    }

    private void InvalidateReads()
    {
        cachedSnapshot = null;
        cachedKnownState = null;
    }

    private static SceneKnownEnchantState Known(IEnumerable<CandidateCombatEffectInstance> instances)
    {
        var snapshot = instances.ToArray();
        var groups = snapshot.GroupBy(e => SceneEnchantIdentity.Key(e.Definition)).ToArray();
        // FindEnchant(id, caster=0) selection among different multisource
        // stacks in the same namespace is not yet mapped. Ordinary and event
        // instances have distinct identities. Keep complete instances; don't
        // invent a sum or select one namespace's stack for the other.
        var complete = groups.All(g => g.Select(e => e.Stack).Distinct().Count() == 1);
        return new(complete, new ReadOnlyDictionary<uint, ushort>(groups.ToDictionary(g => g.Key, g => g.First().Stack)))
            { RuntimeInstances = Array.AsReadOnly(snapshot) };
    }

    private static CurrentCombatEffectDefinition Freeze(CurrentCombatEffectDefinition definition) => definition with
    {
        RawFields = Array.AsReadOnly(definition.RawFields.ToArray()),
        EventMacroSlots = Array.AsReadOnly(definition.EventMacroSlots.ToArray()),
        Macros = Array.AsReadOnly(definition.Macros.Select(m => m with
        {
            RawParameters = Array.AsReadOnly(m.RawParameters.ToArray()),
            Command = m.Command is null ? null : m.Command with { Parameters = Array.AsReadOnly(m.Command.Parameters.ToArray()) }
        }).ToArray())
    };

    private void ValidateTime(TimeSpan now)
    {
        if (now < lastNow) throw new ArgumentOutOfRangeException(nameof(now), "Effect time must be monotonic.");
        lastNow = now;
    }

    private static void ValidateEntity(CombatEffectEntity entity)
    {
        if (entity.ActorId == 0 || entity.Incarnation == Guid.Empty)
            throw new ArgumentException("A current actor incarnation is required.");
    }

    private static CandidateEffectMutation Reject(string reason) => new(false, false, 0, [], reason);
    private static CandidateEffectMutation Result(bool suppressed, int delta,
        List<CandidateEffectChange> changes, string? reason = null) => new(true, suppressed, delta, changes.AsReadOnly(), reason);
}
