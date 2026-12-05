using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Protocol;

// Synthetic resource programs exercise the actual Map world, effect runtime,
// source queue and retained common-operation cuts. No PG or live host is used.
internal static class MapSceneEventProductionCreditTests
{
    public static Task CreditAndDeathLifecycle()
    {
        var f = new Fixture(withGenerator: true);
        f.World.SetMapSceneEventProductionAllowance(f.A, 1);
        var target = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        var entity = f.World.ReadMapGmBiologyTarget(f.A, target.ActorId)!.Value;
        var aborted = f.World.TryReserveMapAction(Guid.NewGuid(), f.A, [entity])!;
        _ = f.World.PrepareMapGmDamage(aborted, target.ActorId, entity.Incarnation, 100, 1000);
        Require(f.World.MapSceneEventProductionOutstanding(f.A) == 1
            && f.World.PeekMapProducedSceneEvents(f.A).Count == 0,
            "A preflight death did not reserve an unpublished source credit.");
        aborted.AbortBeforeCommit();
        Require(f.World.MapSceneEventProductionOutstanding(f.A) == 0
            && f.World.Snapshot().Actors.Single(a => a.ActorId == target.ActorId).CurrentHp == 100,
            "Pre-commit death Abort leaked a credit or changed HP.");

        var committed = f.World.TryReserveMapAction(Guid.NewGuid(), f.A, [entity])!;
        var cut = f.World.PrepareMapGmDamage(committed, target.ActorId, entity.Incarnation, 100, 1000);
        f.World.RetainMapSceneEventProductionAllowance(committed, 1);
        committed.Install(() => { f.World.InstallMapGmDamage(cut); return true; });
        Require(f.World.MapSceneEventProductionOutstanding(f.A) == 1
            && f.World.PeekMapProducedSceneEvents(f.A).Count == 0,
            "An installed death source became visible before real common completion.");
        var waiting = f.World.PendingMapProducedSceneEventCompletions(f.A).Single();
        Require(!waiting.IsCompleted, "An unknown installed death root reported completion.");
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(f.World.Snapshot().Actors.Any(a => a.ActorId == target.ActorId),
            "Cleanup removed an incarnation retained by the original death root.");
        Require(f.Emit(f.B, 1), "A's unsettled death root blocked unrelated B production.");
        committed.ConfirmCompletion(); committed.ConfirmCompletion();
        Require(waiting.IsCompleted && f.World.MapSceneEventProductionOutstanding(f.A) == 1,
            "Real completion lost/doubled the pre-admitted death source.");
        var source = f.World.PeekMapProducedSceneEvents(f.A).Single();
        Require(source.Owner == f.A && source.ProducerIncarnation == entity.Incarnation
            && source.NotBeforeUtcMs == Fixture.Epoch.AddMilliseconds(500).ToUnixTimeMilliseconds(),
            "Death source lost its real incarnation or restarted its fixed cleanup deadline at release.");
        f.World.Snapshot();
        Require(f.World.PeekMapProducedSceneEvents(f.A).SequenceEqual([source]),
            "Cleanup produced a duplicate or changed the original death identity.");
        var live = f.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology && a.IsAlive);
        Require(f.World.TryDamage(f.A, live.ActorId, 100, 1000).Error == SceneDamageError.RewardBackpressure
            && f.World.Snapshot().Actors.Single(a => a.ActorId == live.ActorId).CurrentHp == 100,
            "Full death capacity changed HP instead of rejecting before Commit.");

        // Fill the real source queue to its actual limit through effect commands.
        // A whole fixed batch must fail atomically; prefix release is the only refund.
        var full = new Fixture();
        for (var index = 0; index < 256; index++) Require(full.Emit(full.A, 16), "Real 4096-source admission stopped early.");
        Require(full.World.MapSceneEventProductionOutstanding(full.A) == 4096
            && full.World.PeekMapProducedSceneEvents(full.A).Count == 32 && !full.Emit(full.A, 1),
            "The 4096 admission boundary or bounded 32-source prefix is incorrect.");
        var prefix = full.World.PeekMapProducedSceneEvents(full.A);
        var abortPrefix = full.RetainPrefix(full.A, prefix);
        abortPrefix.AbortBeforeCommit();
        Require(full.World.PeekMapProducedSceneEvents(full.A).SequenceEqual(prefix)
            && full.World.MapSceneEventProductionOutstanding(full.A) == 4096,
            "An aborted source consumer changed its original FIFO prefix or credits.");
        var acceptPrefix = full.RetainPrefix(full.A, prefix);
        full.World.RetainMapSceneEventProductionAllowance(acceptPrefix, 4064);
        acceptPrefix.Install(() => true);
        Require(full.World.MapSceneEventProductionOutstanding(full.A) == 4096,
            "An installed/unknown consumer refunded credits before common completion.");
        acceptPrefix.ConfirmCompletion(); acceptPrefix.ConfirmCompletion();
        Require(full.World.MapSceneEventProductionOutstanding(full.A) == 4064
            && full.World.PeekMapProducedSceneEvents(full.A).All(value => value.SourceSequence > prefix[^1].SourceSequence)
            && !full.Emit(full.A, 1),
            "Completed prefix release reset a reduced Game allowance or consumed the wrong suffix.");
        return Task.CompletedTask;
    }

    public static Task PeriodicBackpressureAndRoleIsolation()
    {
        var f = new Fixture();
        f.World.SetMapSceneEventProductionAllowance(f.A, 1);
        Require(f.ApplyPeriodic(f.A), "A's periodic event fixture could not install.");
        Require(f.Emit(f.A, 1), "A's source queue could not fill.");
        f.Clock.Advance(TimeSpan.FromSeconds(1)); f.World.Snapshot();
        Require(f.World.MapSceneEventProductionOutstanding(f.A) == 1
            && !f.Runtime.IsClockFaulted(f.Owner(f.A)),
            "Capacity defer consumed a source or permanently faulted the periodic owner.");
        Require(f.World.MovePlayer(f.B, new(30, 30)) && f.Emit(f.B, 1),
            "A's full periodic source queue blocked B movement or event commit.");
        var execution = f.Runtime.BeginExecution(f.World.Snapshot().Elapsed);
        Require(execution.ApplyBatch([new(1, f.Owner(f.B), f.Owner(f.B), 1, 1, -1)]).Accepted
            && f.World.TryCommitCombatEffectState(execution.Seal()),
            "B's shared effect execution absorbed A's deferred periodic deadline.");
        var attack = f.Runtime.PrepareAttackMacros(new(f.Owner(f.B), f.Owner(f.B), 0,
            CandidateOrdinaryMeleeOutcome.Hit, 100), f.World.Snapshot().Elapsed);
        Require(f.World.TryCommitCombatEffectState(attack),
            "B's shared hit macro preparation absorbed A's deferred periodic deadline.");
        // This used to deadlock: the uncommitted periodic clock held A's effect
        // owner, while only A's real common consumer could free its source slot.
        var prefix = f.World.PeekMapProducedSceneEvents(f.A);
        var consumer = f.RetainPrefix(f.A, prefix);
        consumer.Install(() => true); consumer.ConfirmCompletion();
        Require(f.World.MapSceneEventProductionOutstanding(f.A) == 0,
            "A's backpressured periodic turn held its own source-consumer reservation.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1)); f.World.Snapshot();
        var resumed = f.World.PeekMapProducedSceneEvents(f.A).Single();
        Require(resumed.SourceId != prefix[0].SourceId
            && f.World.MapSceneEventProductionOutstanding(f.A) == 1
            && !f.Runtime.IsClockFaulted(f.Owner(f.A)),
            "A's original periodic deadline did not resume after a true credit refund.");
        f.World.Snapshot();
        Require(f.World.PeekMapProducedSceneEvents(f.A).SequenceEqual([resumed]),
            "One deferred periodic deadline produced more than one source after recovery.");

        // Pre-admission for an immutable common Buff cut owns a credit before
        // the decision, and Abort refunds it without installing the effect.
        var fixedCut = new Fixture();
        fixedCut.World.SetMapSceneEventProductionAllowance(fixedCut.A, 1);
        var reservation = fixedCut.World.TryReserveMapAction(Guid.NewGuid(), fixedCut.A, [])!;
        var proposal = reservation.Inspect(() => fixedCut.Prepare(fixedCut.A, 1));
        fixedCut.World.RetainMapCombatEffectProduction(reservation, proposal);
        Require(fixedCut.World.MapSceneEventProductionOutstanding(fixedCut.A) == 1,
            "Fixed Buff production was not admitted before common prepare.");
        reservation.AbortBeforeCommit();
        Require(fixedCut.World.MapSceneEventProductionOutstanding(fixedCut.A) == 0,
            "Aborted fixed Buff production retained its source reservation.");
        var accepted = fixedCut.World.TryReserveMapAction(Guid.NewGuid(), fixedCut.A, [])!;
        var fixedProposal = accepted.Inspect(() => fixedCut.Prepare(fixedCut.A, 1));
        fixedCut.World.RetainMapCombatEffectProduction(accepted, fixedProposal);
        var uncovered = false;
        try { fixedCut.World.RetainMapSceneEventProductionAllowance(accepted, 0); }
        catch (IOException) { uncovered = true; }
        Require(uncovered, "Game queue allowance ignored an already admitted fixed Buff source.");
        fixedCut.World.RetainMapSceneEventProductionAllowance(accepted, 1);
        Require(accepted.Install(() => fixedCut.World.TryCommitCombatEffectState(fixedProposal))
            && fixedCut.World.PeekMapProducedSceneEvents(fixedCut.A).Count == 0,
            "A pre-admitted fixed Buff cut failed after prepare or published before common completion.");
        accepted.ConfirmCompletion();
        Require(fixedCut.World.PeekMapProducedSceneEvents(fixedCut.A).Count == 1
            && fixedCut.World.MapSceneEventProductionOutstanding(fixedCut.A) == 1,
            "A fixed common Buff reserved twice or lost its source at true release.");

        var batch = new Fixture();
        batch.World.SetMapSceneEventProductionAllowance(batch.A, 1);
        Require(!batch.Emit(batch.A, 16) && batch.World.MapSceneEventProductionOutstanding(batch.A) == 0
            && batch.World.PeekMapProducedSceneEvents(batch.A).Count == 0 && batch.Emit(batch.A, 1),
            "A rejected multi-command event batch partially committed or leaked its earlier reserved slots.");
        var consumed = batch.RetainPrefix(batch.A, batch.World.PeekMapProducedSceneEvents(batch.A));
        consumed.Install(() => true); consumed.ConfirmCompletion();
        Require(batch.ApplyPeriodic(batch.A), "Periodic demand-pollution fixture could not install.");
        batch.Clock.Advance(TimeSpan.FromSeconds(1)); batch.World.Snapshot();
        Require(batch.World.MapSceneEventProductionOutstanding(batch.A) == 1
            && !batch.Runtime.IsClockFaulted(batch.Owner(batch.A)),
            "A failed unrelated large ordinary batch permanently suppressed a small periodic deadline.");
        return Task.CompletedTask;
    }

    public static Task RetirementAndLeaseAllowance()
    {
        var f = new Fixture();
        for (var index = 0; index < 256; index++) Require(f.Emit(f.A, 16), "Retirement fixture source admission failed.");
        Require(f.ApplyPeriodic(f.A), "Retirement periodic fixture failed.");
        Require(f.World.FreezeMapPlayerRetirement(f.A), "Could not freeze the actual old lease.");
        var accepted = f.World.CaptureAllMapProducedSceneEvents(f.A);
        Require(accepted.Count == 4096 && accepted.Select(value => value.SourceId).Distinct().Count() == 4096,
            "Retirement did not capture all real accepted sources outside the normal 32 prefix.");
        f.Clock.Advance(TimeSpan.FromSeconds(2)); f.World.Snapshot();
        Require(f.World.CaptureAllMapProducedSceneEvents(f.A).SequenceEqual(accepted),
            "Frozen retirement admitted new periodic work or changed its accepted prefix.");
        Require(f.World.TryCaptureRetiredMapPlayer(f.A, out var final, out _, out _, out _, out var captured)
            && final is { CurrentHp: 100 } && captured.SequenceEqual(accepted)
            && f.World.MapSceneEventProductionOutstanding(f.A) == 0,
            "Atomic HP/effect/source retirement capture rejected or truncated a full admitted queue.");

        var replacement = f.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        Require(replacement.Token != f.A.Token, "Reconnect reused the retired lease incarnation.");
        f.Register(replacement);
        // This is the exact exported role budget supplied on destination entry.
        f.World.SetMapSceneEventProductionAllowance(replacement, 0);
        Require(!f.Emit(replacement, 1) && f.World.MapSceneEventProductionOutstanding(replacement) == 0,
            "A new Map lease silently replenished the exhausted exported Game budget.");
        f.World.SetMapSceneEventProductionAllowance(replacement, 1);
        Require(f.Emit(replacement, 1) && !f.Emit(replacement, 1)
            && f.World.PeekMapProducedSceneEvents(replacement).All(value => value.Owner == replacement)
            && f.World.PeekMapProducedSceneEvents(f.A).Count == 0 && f.Emit(f.B, 1),
            "Reduced reentry allowance leaked old sources, reset to 4096, or blocked another role.");

        var death = new Fixture(withGenerator: true);
        death.World.SetMapSceneEventProductionAllowance(death.A, 1);
        var target = death.World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        var entity = death.World.ReadMapGmBiologyTarget(death.A, target.ActorId)!.Value;
        var operation = death.World.TryReserveMapAction(Guid.NewGuid(), death.A, [entity])!;
        var damage = death.World.PrepareMapGmDamage(operation, target.ActorId, entity.Incarnation, 100, 1000);
        operation.Install(() => { death.World.InstallMapGmDamage(damage); return true; });
        Require(death.World.FreezeMapPlayerRetirement(death.A)
            && !death.World.TryCaptureRetiredMapPlayer(death.A, out _, out _, out _, out _, out _),
            "Retirement detached an installed death root before its causal source was known.");
        var pending = death.World.PendingMapProducedSceneEventCompletions(death.A).Single();
        operation.ConfirmCompletion();
        Require(pending.IsCompleted
            && death.World.TryCaptureRetiredMapPlayer(death.A, out _, out _, out _, out _, out var produced)
            && produced.Count == 1 && produced[0].ProducerIncarnation == entity.Incarnation,
            "Retirement did not capture the original deferred death source after true common release.");
        return Task.CompletedTask;
    }

    internal static Task ScheduledRetirementFollowups()
    {
        var f = new Fixture();
        f.World.UseScheduledSnapshots();
        Require(f.Emit(f.A, 42) && f.Emit(f.B, 42)
            && f.World.PeekMapProducedSceneEvents(f.A).Count == 0
            && f.World.PeekMapProducedSceneEvents(f.B).Count == 0,
            "A committed area child ran outside the scheduled frame/retirement closure.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.FreezeMapPlayerRetirement(f.A)
            && f.World.PeekMapProducedSceneEvents(f.A).Count == 1
            && f.World.PeekMapProducedSceneEvents(f.B).Count == 0
            && f.World.ReadSceneElapsed() == TimeSpan.Zero,
            "Owner retirement lost its last committed child or advanced unrelated B/time.");
        Require(f.World.TryCaptureRetiredMapPlayer(f.A, out _, out _, out _, out var capturedAt, out var produced)
            && capturedAt == TimeSpan.Zero && produced.Count == 1 && produced[0].Owner == f.A,
            "EOF before the next frame lost the child's committed final event suffix.");
        Require(f.World.FreezeMapPlayerRetirement(f.B)
            && f.World.TryCaptureRetiredMapPlayer(f.B, out _, out _, out _, out _, out var other)
            && other.Count == 1 && other[0].Owner == f.B,
            "A retirement consumed or invalidated B's independent queued child.");
        return Task.CompletedTask;
    }

    private sealed class Fixture
    {
        internal static readonly DateTimeOffset Epoch = new(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
        internal readonly Clock Clock = new();
        internal readonly SharedSceneInstance World;
        internal readonly CandidateCombatEffectRuntime Runtime;
        internal readonly ScenePlayerLease A, B;
        private readonly Dictionary<uint, CandidateCombatEffectProgram> programs;
        internal Fixture(bool withGenerator = false)
        {
            var sceneEvent = new SceneEventProgram("map-credit-fixture", 43, [new([], [new SceneScreenMessage(1, "synthetic")])]);
            LocalScenePlacement[] placements = withGenerator ? [new(7, 23, new(10, 10), IsOffensiveTarget: true,
                InitialMaxHp: 100, InitialLevel: 1, DeathCleanupProfile: new(false),
                GeneratorProfile: new(1, 0, true, [new(0, new(10, 10))]))
                { GeneratorLifecycle = new(43, 0, null) { Hooks = new Dictionary<int, SceneGeneratorEventGraph>
                    { [10] = new(8, 43, new Dictionary<uint, SceneEventProgram> { [43] = sceneEvent },
                        new Dictionary<uint, bool> { [43] = true }) } } }] : [];
            World = new(new("map-credit-fixture"), placements, Clock);
            World.EnableMapSceneEventProduction();
            A = World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
            B = World.RegisterPlayer(2, 2, new(12, 10), 100, 100);
            programs = new() { [1] = Program(1, 0) with { Once = [new CandidateEffectSceneEventCommand(1, 8, 43)] },
                [16] = Program(16, 0) with { Once = Enumerable.Range(1, 16)
                    .Select(slot => (CandidateEffectOnceCommand)new CandidateEffectSceneEventCommand(slot, 8, 43)).ToArray() },
                [42] = Program(42, 0) with { Once = [new CandidateEffectTargetChildCommand(1, 1, -1, null, true, false)
                    { TargetMode = 4 }] },
                [99] = Program(99, 10) with { PeriodicCommands = [new CandidateEffectSceneEventCommand(1, 8, 43)] } };
            Runtime = new(id => new(programs[id], null), (_, _, _) => null, _ => 0,
                selectTargets: (_, caster, _) => [caster]);
            Register(A); Register(B);
            World.SetMapSceneEventProductionAllowance(A, 4096); World.SetMapSceneEventProductionAllowance(B, 4096);
        }
        internal CombatEffectEntity Owner(ScenePlayerLease lease) => new(lease.ActorId, lease.Token);
        internal void Register(ScenePlayerLease lease)
        {
            Require(World.TryCommitCombatEffectState(Runtime.PrepareOwnerRegistrations([
                new(Owner(lease), SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])),
                "Synthetic effect owner registration failed.");
            Require(World.PreparePlayerSceneEvents(lease, new Dictionary<uint, bool> { [43] = true },
                [new("map-credit-fixture", 43, [new([], [new SceneScreenMessage(1, "synthetic")])])], 8),
                "Synthetic Map event resource registration failed.");
        }
        internal CandidateEffectBatchProposal Prepare(ScenePlayerLease lease, int count)
            => Runtime.PrepareBatch([new((uint)count, Owner(lease), Owner(lease), 1, 1, -1)], World.Snapshot().Elapsed);
        internal bool Emit(ScenePlayerLease lease, int count) => World.TryCommitCombatEffectState(Prepare(lease, count));
        internal bool ApplyPeriodic(ScenePlayerLease lease)
        {
            var proposal = Runtime.PrepareBatch([new(99, Owner(lease), Owner(lease), 1, 1, 1000)], World.Snapshot().Elapsed);
            return World.TryCommitCombatEffectState(proposal,
                CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, _ => 33, "Synthetic Map capacity clock"));
        }
        internal SceneMapActionReservation RetainPrefix(ScenePlayerLease lease, IReadOnlyList<MapSceneEventProducedSource> sources)
        {
            var reservation = World.TryReserveMapAction(Guid.NewGuid(), lease, [], requiresAlive: false);
            Require(reservation is not null, "Actual effect owner could not admit its own source-prefix consumer.");
            reservation!.Inspect(() => { World.RetainMapProducedSceneEvents(reservation, sources); return true; });
            return reservation;
        }
        private static CandidateCombatEffectProgram Program(uint id, uint period)
            => new(new(id, id.ToString(), 0, 1, 0, period, 0, 0, 1, [], [], 0, 0,
                new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], [], []);
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => Fixture.Epoch + TimeSpan.FromTicks(ticks);
        internal void Advance(TimeSpan value) => ticks += value.Ticks;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
