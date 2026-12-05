using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

public static class CombatEffectLifecycleTests
{
    public static Task Run()
    {
        StackingAndRefresh();
        ConflictAndConditions();
        SourcesAndIdentity();
        DurationAndWire();
        PeriodicClock();
        ImmutableReadCache();
        ExactRuntimeInstanceReads();
        Require(CandidateItemEffectDuration.Resolve("", "") == -1 && CandidateItemEffectDuration.Resolve("5", "") == -2
            && CandidateItemEffectDuration.Resolve("1", "86400") == 864000 && CandidateItemEffectDuration.Resolve("2", "60") == 36000,
            "Item duration lost direct/permanent sentinels or current DWORD width.");
        var midnight = new DateTimeOffset(2026, 10, 11, 23, 59, 59, TimeSpan.FromHours(8));
        Require(CandidateItemEffectDuration.ResolveCalendar(0x400, 864000, midnight) == 10
            && CandidateItemEffectDuration.ResolveCalendar(0x400, -2, midnight) == -2
            && CandidateItemEffectDuration.ResolveCalendar(0x2000000, 864000, midnight.AddHours(-18)) == 10
            && CandidateItemEffectDuration.ResolveCalendar(0x2000000, 864000, midnight.AddHours(-18).AddSeconds(1)) == 0
            && CandidateItemEffectDuration.ResolveCalendar(0x2000000, 864000, midnight.AddHours(-18).AddSeconds(2)) == 863990,
            "V15 calendar cutoff changed its local-day boundary, permanent sentinel or06:00 edge.");
        CanonicalDefinitions();
        return CombatEffectRuntimeTests.Run();
    }

    private static readonly CombatEffectEntity Owner = new(100, Guid.NewGuid());
    private static readonly CombatEffectEntity Caster = new(101, Guid.NewGuid());
    private static readonly CombatEffectEntity Other = new(102, Guid.NewGuid());
    private static readonly TimeSpan Now = TimeSpan.Zero;
    private static CandidateEffectConditionResult Satisfied(CandidateEffectGate gate, SceneKnownEnchantState state)
        => CandidateEffectConditionResult.Satisfied;

    private static void ImmutableReadCache()
    {
        var lifecycle = new CandidateCombatEffectLifecycle(Owner);
        var empty = lifecycle.Snapshot;
        var emptyKnown = lifecycle.KnownState;
        Require(ReferenceEquals(empty, lifecycle.Snapshot) && ReferenceEquals(emptyKnown, lifecycle.KnownState),
            "Unchanged lifecycle reads rebuilt their immutable values.");
        lifecycle.Apply(Definition(1, 3), Caster, 1, 1, 50, Now, Satisfied);
        var initial = lifecycle.Snapshot;
        var known = lifecycle.KnownState;
        var instance = initial.Single();
        Require(lifecycle.TryGetInstance(instance.InstanceId, out var direct) && ReferenceEquals(instance, direct)
            && !lifecycle.TryGetInstance(Guid.Empty, out _), "Exact lifecycle lookup lost its actual immutable instance identity.");
        Require(empty.Count == 0 && emptyKnown.Stacks.Count == 0 && known.Stacks[1] == 1
            && !ReferenceEquals(empty, initial) && ReferenceEquals(initial, lifecycle.Snapshot),
            "Registration reused a stale read or mutated an earlier observed value.");
        var detached = lifecycle.Fork();
        Require(ReferenceEquals(initial, detached.Snapshot) && ReferenceEquals(known, detached.KnownState),
            "Detached work needlessly rebuilt the unchanged immutable lifecycle.");
        detached.SetDeadline(instance.InstanceId, TimeSpan.FromSeconds(8));
        Require(detached.Snapshot.Single().ExpiresAt == TimeSpan.FromSeconds(8)
            && initial.Single().ExpiresAt == TimeSpan.FromSeconds(5) && ReferenceEquals(initial, lifecycle.Snapshot),
            "A detached deadline update leaked into its live or previously observed state.");
        Require(detached.TryGetInstance(instance.InstanceId, out var deadlineRead) && deadlineRead.ExpiresAt == TimeSpan.FromSeconds(8)
            && lifecycle.TryGetInstance(instance.InstanceId, out var liveRead) && ReferenceEquals(liveRead, instance),
            "Exact lookup cached a stale deadline or read from another detached lifecycle.");
        var removed = detached.Detach(instance.InstanceId);
        Require(detached.Snapshot.Count == 0 && detached.KnownState.Stacks.Count == 0
            && !detached.TryGetInstance(instance.InstanceId, out _),
            "Internal detach retained stale effect indices.");
        detached.Attach(removed);
        Require(detached.Snapshot.Single() == removed && detached.KnownState.Stacks[1] == 1,
            "Internal attach failed to republish its exact instance.");
        var beforeReject = lifecycle.Snapshot;
        var rejected = lifecycle.Apply(Definition(1, 3), Caster, 1, 1, 50, Now,
            (_, _) => CandidateEffectConditionResult.Unknown);
        Require(!rejected.Accepted && ReferenceEquals(beforeReject, lifecycle.Snapshot),
            "A rejected refresh invalidated or changed a committed read.");
        lifecycle.Apply(Definition(1, 3), Caster, 1, 1, 20, Now, Satisfied);
        Require(initial.Single().Stack == 1 && known.Stacks[1] == 1
            && lifecycle.Snapshot.Single().Stack == 2 && lifecycle.KnownState.Stacks[1] == 2
            && lifecycle.TryGetInstance(instance.InstanceId, out var refreshed) && refreshed.Stack == 2
            && refreshed.ExpiresAt == TimeSpan.FromSeconds(2) && !ReferenceEquals(refreshed, instance),
            "A refresh reused stale stack values or mutated an earlier frame.");
        lifecycle.Expire(TimeSpan.FromSeconds(2));
        Require(lifecycle.Snapshot.Count == 0 && lifecycle.KnownState.Stacks.Count == 0
            && !lifecycle.TryGetInstance(instance.InstanceId, out _),
            "Expiry failed to invalidate lifecycle read caches.");
        detached.RemoveIds([1]);
        Require(detached.Snapshot.Count == 0 && detached.KnownState.Stacks.Count == 0,
            "Explicit ID removal failed to invalidate detached lifecycle reads.");
    }

    private static void ExactRuntimeInstanceReads()
    {
        var program = new CandidateCombatEffectProgram(Definition(1, 3), [], [], [], []);
        var runtime = new CandidateCombatEffectRuntime(_ => new(program, null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(Owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(Caster, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(runtime.Apply(1, Caster, Owner, 1, 1, 50, Now).Accepted, "Exact runtime read fixture failed.");
        var first = runtime.Snapshot(Owner).Single();
        Require(runtime.TryReadEffectInstance(Owner, first.InstanceId, out var actual) && ReferenceEquals(first, actual)
            && !runtime.TryReadEffectInstance(Owner with { Incarnation = Guid.NewGuid() }, first.InstanceId, out _)
            && !runtime.TryReadEffectInstance(Caster, first.InstanceId, out _),
            "Exact runtime read borrowed an instance from another owner or incarnation.");
        Require(runtime.Apply(1, Caster, Owner, 1, 1, 20, Now).Accepted
            && runtime.TryReadEffectInstance(Owner, first.InstanceId, out var refreshed)
            && refreshed.Stack == 2 && refreshed.ExpiresAt == TimeSpan.FromSeconds(2)
            && first.Stack == 1 && first.ExpiresAt == TimeSpan.FromSeconds(5),
            "A current runtime refresh returned an old instance or changed an already observed instance.");
        Require(runtime.RemoveIds(Owner, [1]).Accepted && !runtime.TryReadEffectInstance(Owner, first.InstanceId, out _),
            "A removed runtime instance remained observable through the exact reader.");
    }

    private static CurrentCombatEffectDefinition Definition(uint id, ushort maximum = 1,
        uint flags = 0, ushort group = 0, byte priority = 0)
    {
        var fields = Enumerable.Repeat("", 63).ToArray();
        fields[0] = id.ToString(); fields[8] = flags.ToString(); fields[40] = maximum.ToString();
        return new(id, id.ToString(), 1, 1, flags, 0, group, priority, maximum, [], [], 0, 0,
            new('a', 64), new('b', 64), fields);
    }

    private static void StackingAndRefresh()
    {
        var owner = new CandidateCombatEffectLifecycle(Owner);
        var definition = Definition(1, 3);
        var initial = owner.Apply(definition, Caster, 1, 2, 50, Now, Satisfied);
        var id = owner.Snapshot.Single().InstanceId;
        Require(initial.Accepted && initial.AppliedStackDelta == 2 && owner.KnownState.Stacks[1] == 2,
            "Initial stack delta was not applied.");
        var capped = owner.Apply(definition, Caster, 1, int.MaxValue, 50, Now, Satisfied);
        Require(capped.AppliedStackDelta == 1 && owner.Snapshot.Single().Stack == 3, "Stack cap drifted.");
        var gates = new List<CandidateEffectGate>();
        var refresh = owner.Apply(definition, Other, 1, 1, 30, TimeSpan.FromSeconds(1), (gate, state) =>
        {
            gates.Add(gate);
            return CandidateEffectConditionResult.Satisfied;
        });
        var current = owner.Snapshot.Single();
        Require(refresh.AppliedStackDelta == 0 && refresh.Changes.Single().Kind == CandidateEffectChangeKind.Refreshed
            && gates.SequenceEqual(new[] { CandidateEffectGate.RefreshCondition, CandidateEffectGate.Once })
            && current.InstanceId == id && current.Caster == Other && current.ExpiresAt == TimeSpan.FromSeconds(4),
            "A cap refresh must retain the instance, replace caster/deadline and still qualify Once.");
        var consume = owner.Apply(definition, Other, 1, -99, 30, TimeSpan.FromSeconds(1), Satisfied);
        Require(consume.AppliedStackDelta == -3 && consume.Changes.Single().Kind == CandidateEffectChangeKind.Removed
            && owner.Snapshot.Count == 0, "Negative consumption must clamp and remove exactly once.");
        var one = Definition(2);
        owner.Apply(one, Caster, 1, 99, 50, TimeSpan.FromSeconds(1), Satisfied);
        var before = owner.Snapshot.Single().InstanceId;
        var replace = owner.Apply(one, Caster, 2, 1, 50, TimeSpan.FromSeconds(1), Satisfied);
        Require(replace.Changes.Select(c => c.Kind).SequenceEqual(new[] { CandidateEffectChangeKind.Removed, CandidateEffectChangeKind.Added })
            && owner.Snapshot.Single().InstanceId != before, "Higher-level max-one effect must remove then create.");
    }

    private static void ConflictAndConditions()
    {
        var owner = new CandidateCombatEffectLifecycle(Owner);
        var old = Definition(1, group: 7, priority: 2);
        owner.Apply(old, Caster, 2, 1, 50, Now, Satisfied);
        var weak = owner.Apply(Definition(2, group: 7, priority: 1), Caster, 9, 1, 50, Now, Satisfied);
        Require(!weak.Accepted && owner.Snapshot.Single().Definition.EffectId == 1, "Lower priority must not replace.");
        var lowerLevel = owner.Apply(Definition(2, group: 7, priority: 2), Caster, 1, 1, 50, Now, Satisfied);
        Require(!lowerLevel.Accepted, "Equal priority must retain a higher level.");
        var unknown = owner.Apply(Definition(2, group: 7, priority: 3), Caster, 1, 1, 50, Now,
            (gate, state) => CandidateEffectConditionResult.Unknown);
        Require(!unknown.Accepted && owner.Snapshot.Count == 1, "Unknown qualification must not mutate.");
        var suppressed = owner.Apply(Definition(2, group: 7, priority: 3), Caster, 1, 1, 50, Now, (gate, state) =>
        {
            Require(!state.Stacks.ContainsKey(1), "New Start must see the old conflict removed.");
            return CandidateEffectConditionResult.Suppressed;
        });
        Require(suppressed.Accepted && suppressed.Suppressed && suppressed.Changes.Single().Before.Definition.EffectId == 1
            && owner.Snapshot.Count == 0, "Native conflict removal must survive a false new Start gate.");
        owner.Apply(old, Caster, 2, 1, 50, Now, Satisfied);
        var rejectedRefresh = owner.Apply(old, Caster, 2, 1, 50, Now, (gate, state) => CandidateEffectConditionResult.Suppressed);
        Require(rejectedRefresh.Suppressed && rejectedRefresh.Changes.Count == 0 && owner.Snapshot.Count == 1,
            "False pre-Reset condition must retain the old instance.");
        var failedOnce = owner.Apply(old, Caster, 2, 0, 50, Now, (gate, state) =>
            gate == CandidateEffectGate.RefreshCondition ? CandidateEffectConditionResult.Satisfied : CandidateEffectConditionResult.Suppressed);
        Require(failedOnce.Suppressed && owner.Snapshot.Count == 0 && failedOnce.Changes.Count == 1,
            "Failed Reset command qualification must clean up the old effect.");
    }

    private static void SourcesAndIdentity()
    {
        var owner = new CandidateCombatEffectLifecycle(Owner);
        var definition = Definition(1, 3, flags: 0x100000);
        owner.Apply(definition, Caster, 1, 1, 50, Now, Satisfied);
        owner.Apply(definition, Other, 1, 2, 50, Now, Satisfied);
        Require(owner.Snapshot.Count == 2 && !owner.KnownState.IsComplete,
            "Different source stacks must not become an invented aggregate.");
        Require(!owner.Apply(definition, Caster with { Incarnation = Guid.NewGuid() }, 1, 1, 50, Now, Satisfied).Accepted,
            "Actor ID reuse must not refresh the old caster incarnation.");
        var changed = definition with { Flags = 0, RawFields = definition.RawFields.Select((v, i) => i == 8 ? "0" : v).ToArray() };
        Require(!owner.Apply(changed, Caster, 1, 1, 50, Now, Satisfied).Accepted,
            "Changed definition must reject without an ambiguous lookup exception.");
        Require(owner.RemoveIds(new uint[] { 1 }).Count == 2 && owner.RemoveIds(new uint[] { 1 }).Count == 0,
            "1823 removal must remove all sources exactly once.");
        var single = Definition(2, flags: 0x200);
        owner.Apply(single, Caster, 1, 1, 50, Now, Satisfied);
        Require(!owner.Apply(single, Caster, 1, 1, 50, Now, Satisfied).Accepted,
            "The native no-repeat flag must bypass Reset.");
    }

    private static void DurationAndWire()
    {
        var owner = new CandidateCombatEffectLifecycle(Owner);
        var definition = Definition(1);
        owner.Apply(definition, Caster, 1, 1, -2, Now, Satisfied);
        Require(owner.Snapshot.Single().ExpiresAt == null, "Permanent duration sentinel was lost.");
        owner.Apply(definition, Caster, 1, 1, 10, Now, Satisfied);
        Require(owner.Snapshot.Single().ExpiresAt == TimeSpan.FromSeconds(1),
            "CheckSame duration overwrite must not borrow DurationRefresh permanent behavior.");
        Require(owner.Expire(TimeSpan.FromMilliseconds(999)).Count == 0, "An active effect expired early.");
        Require(!owner.Apply(definition, Caster, 1, 1, 10, TimeSpan.FromSeconds(1), Satisfied).Accepted,
            "Apply must not erase an unsettled expiry transition.");
        Require(owner.Expire(TimeSpan.FromSeconds(1)).Single().Kind == CandidateEffectChangeKind.Expired
            && owner.Expire(TimeSpan.FromSeconds(1)).Count == 0, "Expiry must be exact and single-use.");
        Require(!owner.Apply(definition, Caster, 1, 1, -1, TimeSpan.FromSeconds(1), Satisfied).Accepted,
            "Direct duration must require the command dispatcher.");
        foreach (var duration in new[] { -3, 0 })
        {
            var finite = new CandidateCombatEffectLifecycle(Owner);
            var now = TimeSpan.FromSeconds(1);
            Require(finite.Apply(definition, Caster, 1, 1, duration, now, Satisfied).Accepted
                && finite.Snapshot.Single().ExpiresAt == now + TimeSpan.FromMilliseconds(duration * 100)
                && !finite.Apply(Definition(2), Caster, 1, 1, 50, now, Satisfied).Accepted
                && finite.Expire(now).Count == 1,
                "Finite past-due duration was rejected, made permanent or silently erased by another public Apply.");
        }
        var fields = new CurrentBuffPresentation(3, 19, 7, 23, 0x100000);
        var wire = new PacketReader(BuffPackets.AddFinite(Owner.ActorId, 1, 101, Caster.ActorId, fields, 4));
        Require(wire.U16() == BuffPackets.AddMessage && wire.U32() == Owner.ActorId && wire.U32() == 1
            && wire.U32() == 2 && wire.Byte() == 4 && wire.U16() == 3 && wire.U32() == 19
            && wire.U16() == 7 && wire.U16() == 23 && wire.U32() == Caster.ActorId
            && wire.U32() == 0x100000 && wire.Byte() == 0 && wire.Remaining == 0,
            "Finite stack/group/source metadata or ceil-decisecond duration drifted.");
    }

    private static void CanonicalDefinitions()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var catalog = new ClientCombatEffectCatalog(resources);
        var cannon = catalog.Get(120675).Definition!;
        Require(cannon is { RawFields.Count: 63 } && cannon.SourceSha256 == "a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4"
            && cannon.Macros.Select(m => m.Kind).SequenceEqual(new uint[] { 2050, 7011 })
            && cannon.Macros[1].Command!.Parameters[0] == 120676, "Canonical cannon macros/provenance were lost.");
        var fury = catalog.Get(51244).Definition!;
        Require(fury.EventMacroSlots.SequenceEqual(new[] { 3 }) && fury.EventMacros.Single().Kind == 7001
            && fury.OrdinaryMacros.Select(m => m.SourceSlot).SequenceEqual(new[] { 1, 2, 4 }),
            "Event relocation must address original macro slots.");
        var nonnumeric = catalog.Get(50797).Definition!;
        Require(nonnumeric.Macros.Any(m => m.Command == null && m.RawParameters.Contains("E309421")),
            "A resource-key command must retain its raw definition without inventing zero parameters.");
        Require(catalog.Get(0).Definition == null && catalog.Get(uint.MaxValue).Definition == null,
            "Sentinel IDs must not address canonical definitions.");
    }

    private static void PeriodicClock()
    {
        var clock = new CandidateCombatEffectClock();
        var id = Guid.NewGuid();
        clock.Set(id, 25, 10, Now);
        Require(clock.NextAt == TimeSpan.FromSeconds(1), "First periodic dispatch must be delayed.");
        Require(clock.TakeDue(TimeSpan.FromMilliseconds(999)).Count == 0, "A periodic command ran early.");
        var first = clock.TakeDue(TimeSpan.FromSeconds(1)).Single();
        Require(first.ExecutePeriodic && !first.Final && first.RemainingBudgetTenths == 15
            && clock.TakeDue(TimeSpan.FromSeconds(1)).Count == 0, "Due bucket must detach before command execution.");
        Require(clock.Complete(first, TimeSpan.FromSeconds(1), true) && clock.NextAt == TimeSpan.FromSeconds(2),
            "Periodic completion must requeue the next budget.");
        var second = clock.TakeDue(TimeSpan.FromSeconds(2)).Single();
        Require(!second.Final && second.RemainingBudgetTenths == 5, "Second periodic budget drifted.");
        clock.Complete(second, TimeSpan.FromSeconds(2), true);
        var final = clock.TakeDue(TimeSpan.FromMilliseconds(2500)).Single();
        Require(final.ExecutePeriodic && final.Final && final.RemainingBudgetTenths == 0,
            "The final partial period must execute before removal.");
        Require(clock.Complete(final, TimeSpan.FromMilliseconds(2500), true) && clock.NextAt == null
            && !clock.Complete(final, TimeSpan.FromMilliseconds(2500), true), "Final dispatch must settle exactly once.");
        clock.Set(id, 25, 10, TimeSpan.FromSeconds(3));
        var late = clock.TakeDue(TimeSpan.FromSeconds(10)).Single();
        clock.Complete(late, TimeSpan.FromSeconds(10), true);
        Require(clock.NextAt == TimeSpan.FromSeconds(11) && clock.TakeDue(TimeSpan.FromSeconds(10)).Count == 0,
            "Late dispatch must requeue from actual time without catch-up ticks.");
        var stale = clock.TakeDue(TimeSpan.FromSeconds(11)).Single();
        clock.Set(id, -2, 10, TimeSpan.FromSeconds(11));
        Require(!clock.IsCurrent(stale) && !clock.Complete(stale, TimeSpan.FromSeconds(11), false)
            && clock.NextAt == TimeSpan.FromSeconds(12),
            "Old detached dispatch must not remove a refreshed generation.");
        var permanentTick = clock.TakeDue(TimeSpan.FromSeconds(12)).Single();
        Require(!permanentTick.Final && permanentTick.RemainingBudgetTenths == -2, "Permanent periodic effects must keep ticking.");
        clock.Complete(permanentTick, TimeSpan.FromSeconds(12), false);
        Require(clock.NextAt == null, "A failed periodic command must not requeue.");
        clock.Set(id, -2, -1, TimeSpan.FromSeconds(12));
        Require(clock.NextAt == null && clock.TakeDue(TimeSpan.FromSeconds(13)).Count == 0,
            "Permanent nonperiodic effects must have no event.");
        foreach (var period in new[] { -1, 10 })
        {
            var finite = new CandidateCombatEffectClock();
            finite.Set(id, -3, period, TimeSpan.FromSeconds(1));
            var dispatch = finite.TakeDue(TimeSpan.FromSeconds(1)).Single();
            Require(dispatch.ScheduledAt == TimeSpan.FromMilliseconds(700) && dispatch.Final
                && dispatch.ExecutePeriodic == (period == 10)
                && finite.Complete(dispatch, TimeSpan.FromSeconds(1), true) && finite.NextAt == null,
                "Negative finite budget did not produce one final past-due dispatch.");
        }
        try { new CandidateCombatEffectClock().Set(id, -1, -1, Now); throw new Exception("Direct command got a clock."); }
        catch (ArgumentOutOfRangeException) { }
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
