using Impact.Server.Domain;

// Pure effect graphs. These labels are not gameplay exceptions and create no
// accounts, schemas, inventories or persistent characters.
internal static class InheritedChildRefreshTransferTests
{
    private const uint First = 910001, Second = 910002, Third = 910003, Relay = 910004,
        Shared = 910005, PrivateFirst = 910006, PrivateSecond = 910007,
        CleanupFirst = 910008, CleanupSecond = 910009, CleanupThird = 910010,
        Marker = 910011, Payment = 910012;

    public static Task Run()
    {
        ExplicitNestedRefreshAndPreparedHealth();
        ExactCascadeAndExplicitIdRemoval();
        SameSourceAndShorterDeadline();
        ConditionsAndControlRefusalDoNotTransfer();
        RebaseAndStaleParticipantRemainStrict();
        PeriodicRefreshRetiresOldClock();
        UnqualifiedSourcesRemainRejected();
        Console.WriteLine("Inherited child refresh transfer: 7 focused mechanism groups PASS");
        return Task.CompletedTask;
    }

    private static void ExplicitNestedRefreshAndPreparedHealth()
    {
        var graph = new Graph();
        graph.Apply(First, 100, 0);
        var before = graph.Effect(Shared);
        var oldRelay = graph.Effect(Relay);
        var proposal = graph.Prepare(Second, 40, 1);
        Require(proposal.Result.Accepted,
            "Two permitted roots could not explicitly refresh their shared child: " + proposal.Result.Reason);
        Require(ReferenceEquals(graph.Effect(Shared), before), "Preparation mutated the published child.");
        var refreshed = proposal.Result.Transitions.Where(t => t.Change.Kind == CandidateEffectChangeKind.Refreshed)
            .ToDictionary(t => t.Change.Before.Definition.EffectId, t => t.Change);
        Require(refreshed[Shared].Before.InstanceId == before.InstanceId
            && refreshed[Shared].After?.InstanceId == before.InstanceId
            && refreshed[Relay].After?.InstanceId == oldRelay.InstanceId,
            "A shared singleton was duplicated instead of undergoing the real nested Refresh.");
        // Health/shield descendants fork the already prepared graph. This must
        // carry the transferred owner, without a second source adoption.
        _ = proposal.ResolveHealthChange(graph.Owner, 100, 100, 0);
        _ = proposal.AbsorbDamage(graph.Owner, 0);
        Require(proposal.TryCommit(() => { }), "The shared prepared-health graph did not commit.");
        Require(graph.Effect(Shared).InstanceId == before.InstanceId
            && graph.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(5), "Refresh lost its new exact deadline.");

        var third = graph.Runtime.PrepareBatch([
            graph.Application(Second, 60), graph.Application(Third, 20)], TimeSpan.FromSeconds(2));
        Require(third.Result.Accepted && third.TryCommit(() => { }),
            "A same-batch A-to-B-to-C transfer rejected the final real owner: " + third.Result.Reason);
        Require(graph.Effect(Shared).InstanceId == before.InstanceId
            && graph.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(4), "Last actual Refresh did not own the singleton.");

        var consecutive = new Graph();
        consecutive.Apply(First, 100, 0);
        var firstGuid = consecutive.Effect(Shared).InstanceId;
        var twoTransfers = consecutive.Runtime.PrepareBatch([
            consecutive.Application(Second, 60), consecutive.Application(Third, 20)], TimeSpan.FromSeconds(2));
        Require(twoTransfers.Result.Accepted && twoTransfers.TryCommit(() => { })
            && consecutive.Effect(Shared).InstanceId == firstGuid
            && consecutive.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(4),
            "Two cross-source Refresh operations in the same proposal did not keep the final owner.");
    }

    private static void ExactCascadeAndExplicitIdRemoval()
    {
        var suppressedEnd = new Graph();
        suppressedEnd.Apply(First, 100, 0);
        suppressedEnd.Apply(Second, 50, 1);
        var shared = suppressedEnd.Effect(Shared).InstanceId;
        Require(suppressedEnd.Runtime.UpdateExternalControls(suppressedEnd.Owner, new(true,
            new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoBuff] = 1 }, "pure known NoBuff")),
            "NoBuff observation did not install.");
        var removed = suppressedEnd.Runtime.RemoveIds(suppressedEnd.Owner, [First]);
        Require(removed.Accepted && suppressedEnd.Effect(Shared).InstanceId == shared
            && suppressedEnd.Find(PrivateFirst) is null,
            "Old exact dependency cascade removed a transferred child when its ordinary End wrapper was refused.");
        Require(suppressedEnd.Runtime.RemoveIds(suppressedEnd.Owner, [Second]).Accepted
            && suppressedEnd.Find(Shared) is null && suppressedEnd.Find(Relay) is null,
            "New source cleanup failed to withdraw its exact transferred children under NoBuff.");

        foreach (var oldFirst in new[] { true, false })
        {
            var explicitEnd = new Graph();
            explicitEnd.Apply(First, oldFirst ? 20 : 100, 0);
            explicitEnd.Apply(Second, oldFirst ? 50 : 10, 1);
            var ended = explicitEnd.Runtime.Advance(TimeSpan.FromSeconds(2));
            Require(ended.Accepted && explicitEnd.Find(Shared) is null && explicitEnd.Find(Relay) is null,
                "A real End1823 stopped removing the shared effect by ID: " + ended.Reason);
            Require(ended.Transitions.Count(t => t.Change.Before.Definition.EffectId == Shared
                && t.Change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired) == 1,
                "An explicit End removed the common instance twice.");
            var tail = explicitEnd.Runtime.Advance(TimeSpan.FromSeconds(12));
            var afterWrapper = explicitEnd.Runtime.Advance(TimeSpan.FromSeconds(12.2));
            Require(tail.Accepted && afterWrapper.Accepted && explicitEnd.Runtime.Snapshot(explicitEnd.Owner).Count == 0,
                "Other-root expiration left an orphan dependency or recreated the removed child: " + tail.Reason);
        }
    }

    private static void SameSourceAndShorterDeadline()
    {
        var graph = new Graph();
        graph.Apply(First, 20, 0);
        var first = graph.Effect(First).InstanceId;
        var shared = graph.Effect(Shared).InstanceId;
        graph.Apply(First, 100, 1);
        Require(graph.Effect(First).InstanceId == first && graph.Effect(Shared).InstanceId == shared
            && graph.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(11),
            "Same-source refresh could not execute while its parent was temporarily detached.");
        graph.Apply(Second, 10, 2);
        Require(graph.Effect(Shared).InstanceId == shared && graph.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(3),
            "A shorter explicit new source silently kept the old longer child lifetime.");
        var expiry = graph.Runtime.Advance(TimeSpan.FromSeconds(3));
        Require(expiry.Accepted && graph.Find(Shared) is null && graph.Find(First) is not null,
            "Transferred child survived its real shorter source or removed the other root: " + expiry.Reason);

        var conflict = new Graph(sameConflictGroup: true);
        conflict.Apply(First, 100, 0);
        var previous = conflict.Effect(Shared).InstanceId;
        conflict.Apply(Second, 30, 1);
        Require(conflict.Find(First) is null && conflict.Effect(Shared).InstanceId != previous,
            "An ordinary same-group replacement stopped removing its old root before fresh child admission.");
    }

    private static void ConditionsAndControlRefusalDoNotTransfer()
    {
        var extended = new Graph(conditional: true);
        extended.Apply(First, 100, 0);
        var shorter = extended.Effect(Shared);
        Require(extended.Runtime.UpdateKnownExternal(extended.Owner, SceneKnownEnchantState.KnownEmpty), "Marker removal failed.");
        extended.Apply(First, 200, 1);
        Require(ReferenceEquals(extended.Effect(Shared), shorter)
            && extended.Effect(First).ExpiresAt == TimeSpan.FromSeconds(21), "A suppressed child lost its legitimate shorter old scope.");
        Require(extended.Runtime.UpdateKnownExternal(extended.Owner, new(true,
            new Dictionary<uint, ushort> { [Marker] = 1 })), "Marker restore failed.");
        extended.Apply(Second, 20, 2);
        Require(extended.Effect(Shared).InstanceId == shorter.InstanceId
            && extended.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(4),
            "A valid shorter old scope was confused with its subsequently extended parent's clock.");

        var graph = new Graph(conditional: true);
        graph.Apply(First, 100, 0);
        var before = graph.Effect(Shared);
        Require(graph.Runtime.UpdateKnownExternal(graph.Owner, SceneKnownEnchantState.KnownEmpty), "Marker removal failed.");
        graph.Apply(Second, 30, 1);
        Require(ReferenceEquals(graph.Effect(Shared), before), "A suppressed Refresh changed or adopted the old child.");
        Require(graph.Runtime.UpdateExternalControls(graph.Owner, new(true,
            new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoBuff] = 1 }, "pure known NoBuff")),
            "NoBuff observation failed.");
        Require(graph.Runtime.RemoveIds(graph.Owner, [First]).Accepted && graph.Find(Shared) is null
            && graph.Find(Second) is not null, "A condition-suppressed leaf acquired the new source.");
        var denied = graph.Prepare(Third, 30, 2);
        Require(denied.Result.Accepted && denied.Result.Outcomes.Single().Accepted == false
            && graph.Find(Third) is null, "Known NoBuff refusal invented a successful root or transfer.");
    }

    private static void RebaseAndStaleParticipantRemainStrict()
    {
        var graph = new Graph();
        graph.Apply(First, 100, 0);
        var shared = graph.Effect(Shared).InstanceId;
        var proposal = graph.Prepare(Second, 40, 1);
        Require(proposal.Result.Accepted, "Transfer proposal rejected before reservation: " + proposal.Result.Reason);
        using (var reservation = proposal.ReserveStorage?.Invoke())
        {
            var rebased = reservation?.Rebase();
            Require(rebased is { Result.Accepted: true } && rebased.TryCommit(() => { })
                && graph.Effect(Shared).InstanceId == shared,
                "Unchanged participant rebase lost its prepared transfer.");
        }
        var stale = graph.Prepare(Third, 30, 2);
        using var staleReservation = stale.ReserveStorage?.Invoke()
            ?? throw new InvalidOperationException("A fresh reservation failed.");
        // Published owner changes must invalidate rebase, rather than copying
        // the captured transfer onto a newer live source generation.
        Require(graph.Runtime.UpdateKnownExternal(graph.Owner, new(true,
            new Dictionary<uint, ushort> { [Marker] = 1 })), "Participant change failed.");
        Require(staleReservation.Rebase() is null && !stale.TryCommit(() => { }) && graph.Find(Third) is null,
            "A stale transfer adopted a changed participant during rebase.");
    }

    private static void PeriodicRefreshRetiresOldClock()
    {
        var graph = new Graph(periodic: true);
        graph.Apply(First, 100, 0);
        graph.Apply(Second, 40, .5);
        var early = graph.Runtime.Advance(TimeSpan.FromSeconds(1));
        Require(early.Accepted && early.Transitions.All(t => t.Change.Before.Definition.EffectId != Payment),
            "The old child's pre-refresh clock still paid at its old due time.");
        var first = graph.Runtime.Advance(TimeSpan.FromSeconds(1.5));
        var final = graph.Runtime.Advance(TimeSpan.FromSeconds(4.5));
        Require(first.Accepted && final.Accepted
            && first.Transitions.Count(t => t.Change.Before.Definition.EffectId == Payment && t.Change.Kind == CandidateEffectChangeKind.Added) == 1
            && final.Transitions.Count(t => t.Change.Before.Definition.EffectId == Payment && t.Change.Kind == CandidateEffectChangeKind.Added) == 1
            && graph.Find(Shared) is null, "Delayed fixed deadline paid more than one real final dispatch.");
        var tail = graph.Runtime.Advance(TimeSpan.FromSeconds(5));
        Require(tail.Accepted && tail.Transitions.All(t => t.Change.Before.Definition.EffectId != Payment),
            "A retired old generation paid after the new source's deadline.");

        // Refresh while the old child's dispatch is actually pending, not
        // merely before its due time. Completion of that old generation must
        // not overwrite the clock just installed by the nested new root.
        var pending = new Graph(periodic: true);
        pending.Programs[Shared] = pending.Programs[Shared] with { PeriodicCommands = [Child(Second, 40)] };
        pending.Apply(First, 100, 0);
        var oldGuid = pending.Effect(Shared).InstanceId;
        var dispatched = pending.Runtime.Advance(TimeSpan.FromSeconds(1));
        Require(dispatched.Accepted && pending.Effect(Shared).InstanceId == oldGuid
            && pending.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(5)
            && dispatched.Transitions.Count(t => t.Change.Before.Definition.EffectId == Second
                && t.Change.Kind == CandidateEffectChangeKind.Added) == 1,
            "A real pending dispatch lost its recursively refreshed generation: " + dispatched.Reason);
        var quiet = pending.Runtime.Advance(TimeSpan.FromSeconds(1.1));
        Require(quiet.Accepted && quiet.Transitions.Count == 0
            && pending.Effect(Shared).ExpiresAt == TimeSpan.FromSeconds(5),
            "Settling an old pending dispatch replayed or shifted the new child clock.");
    }

    private static void UnqualifiedSourcesRemainRejected()
    {
        var unbound = new Graph();
        Require(unbound.Runtime.Apply(Shared, unbound.Owner, unbound.Owner, 1, 1, 100, TimeSpan.Zero).Accepted,
            "Unbound starting effect failed.");
        var old = unbound.Effect(Shared);
        RejectUnchanged(unbound, unbound.Prepare(Second, 20, 1), old, "unbound existing child");

        var persistent = new Graph();
        var saved = persistent.Runtime.PrepareBatch([
            new(Shared, persistent.Owner, persistent.Owner, 1, 1, 100) { PersistSelfEffect = true }], TimeSpan.Zero);
        Require(saved.Result.Accepted && saved.TryCommit(() => { }), "Persistent starting effect failed.");
        RejectUnchanged(persistent, persistent.Prepare(Second, 20, 1), persistent.Effect(Shared), "persistent child");

        foreach (var fault in new[] { "cleanup", "projection", "cross-owner", "retired-incarnation", "past-due",
            "persistent-source", "old-definition", "removed-during-once" })
        {
            var graph = new Graph();
            if (fault == "removed-during-once") graph.Programs[Shared] = graph.Programs[Shared] with
                { Once = [new CandidateEffectRemoveCommand(1, [First])] };
            graph.Apply(First, fault == "past-due" ? 10 : 100, 0);
            var before = graph.Effect(Shared);
            var application = graph.Application(Second, 20);
            if (fault == "cleanup") graph.Programs[Second] = graph.Programs[Second] with { End = [] };
            if (fault == "projection") graph.Programs[Second] = graph.Programs[Second] with
                { Definition = graph.Programs[Second].Definition with { IsEventProjection = true } };
            if (fault == "cross-owner") application = application with { Caster = graph.Other };
            if (fault == "retired-incarnation") application = application with
                { Caster = new(graph.Owner.ActorId, Guid.NewGuid()) };
            if (fault == "persistent-source") application = application with { PersistSelfEffect = true };
            if (fault == "old-definition") graph.Programs[First] = graph.Programs[First] with
                { Definition = graph.Programs[First].Definition with { SourceSha256 = new('c', 64) } };
            if (fault == "past-due")
            {
                // A scene-bound preparation must not absorb overdue clocks.
                // It therefore exercises the expired-old-source transfer gate.
                Require(graph.Runtime.PrepareBatch([], TimeSpan.Zero).TryCommitForScene(new object(), () => { }),
                    "Pure scene binding failed.");
            }
            RejectUnchanged(graph, graph.Runtime.PrepareBatch([application], TimeSpan.FromSeconds(2)), before, fault);
        }
    }

    private static void RejectUnchanged(Graph graph, CandidateEffectBatchProposal proposal,
        CandidateCombatEffectInstance before, string scenario)
    {
        Require(!proposal.Result.Accepted && !proposal.TryCommit(() => throw new InvalidOperationException("Rejected graph committed."))
            && ReferenceEquals(graph.Effect(Shared), before) && graph.Find(Second) is null,
            "An unqualified " + scenario + " adopted a child or published partial state: " + proposal.Result.Reason);
    }

    private sealed class Graph
    {
        internal readonly CombatEffectEntity Owner = new(1, Guid.NewGuid()), Other = new(2, Guid.NewGuid());
        internal readonly Dictionary<uint, CandidateCombatEffectProgram> Programs = new();
        internal CandidateCombatEffectRuntime Runtime { get; }

        internal Graph(bool conditional = false, bool periodic = false, bool sameConflictGroup = false)
        {
            Programs[Shared] = Program(Shared, [], [], period: periodic ? 10u : 0) with
            {
                Conditions = conditional ? [new(Marker, 1, 1, true, false)] : [],
                PeriodicCommands = periodic ? [Child(Payment, 1)] : []
            };
            Programs[Relay] = Program(Relay, [Child(Shared, -3)], []);
            Programs[PrivateFirst] = Program(PrivateFirst, [], []);
            Programs[PrivateSecond] = Program(PrivateSecond, [], []);
            Programs[Payment] = Program(Payment, [], []);
            AddRoot(First, CleanupFirst, PrivateFirst, 1);
            AddRoot(Second, CleanupSecond, PrivateSecond, sameConflictGroup ? 1u : 2u);
            AddRoot(Third, CleanupThird, PrivateSecond, 3);
            Runtime = new(id => Programs.TryGetValue(id, out var program) ? new(program, null) : new(null, "unknown-pure-graph"),
                (_, _, _) => null, _ => 0);
            Runtime.RegisterOwner(Owner, conditional ? new(true, new Dictionary<uint, ushort> { [Marker] = 1 })
                : SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
            Runtime.RegisterOwner(Other, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        }

        private void AddRoot(uint root, uint cleanup, uint privateChild, uint group)
        {
            uint[] removed = [Relay, Shared, privateChild, Payment];
            Programs[cleanup] = Program(cleanup, [new CandidateEffectRemoveCommand(1, removed)], [],
                macros: [new(1, 1823, [], new(1823, []))]);
            Programs[root] = Program(root, [Child(Relay, -3), Child(privateChild, -3, 2)],
                [new CandidateEffectTargetChildCommand(4, cleanup, 1, 100, true, true) { TargetMode = 1, Friendship = 1 }], group: group);
        }

        internal CandidateCombatEffectApplication Application(uint effect, int duration) => new(effect, Owner, Owner, 1, 1, duration);
        internal CandidateEffectBatchProposal Prepare(uint effect, int duration, double seconds)
            => Runtime.PrepareBatch([Application(effect, duration)], TimeSpan.FromSeconds(seconds));
        internal void Apply(uint effect, int duration, double seconds)
        {
            var proposal = Prepare(effect, duration, seconds);
            Require(proposal.Result.Accepted && proposal.TryCommit(() => { }),
                $"Pure graph {effect} did not commit at {seconds}: {proposal.Result.Reason}");
        }
        internal CandidateCombatEffectInstance? Find(uint effect) => Runtime.Snapshot(Owner)
            .SingleOrDefault(instance => instance.Definition.EffectId == effect);
        internal CandidateCombatEffectInstance Effect(uint effect) => Find(effect)
            ?? throw new InvalidOperationException("Expected live pure graph effect " + effect);
    }

    private static CandidateEffectChildCommand Child(uint effect, int duration, int slot = 1)
        => new(slot, [effect], duration, 100, false, false, false);

    private static CandidateCombatEffectProgram Program(uint effect, IReadOnlyList<CandidateEffectOnceCommand> once,
        IReadOnlyList<CandidateEffectOnceCommand> end, uint group = 0, uint period = 0,
        IReadOnlyList<CurrentCombatEffectMacro>? macros = null)
        => new(new(effect, effect.ToString(), 1, 1, 0, period, group, 1, 1, macros ?? [], [], 0, 0,
            new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], once, []) { End = end };

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
