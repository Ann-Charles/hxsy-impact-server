using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class VictimFloatTrajectoryTests
{
    // Pure scene/runtime checks only. No PG, service, native client or terrain-Z fixture.
    public static Task Run()
    {
        PhysicsAndProjection();
        CommitRenewAndEnd();
        SameBatchAndUnknownFrame();
        DeathAndIncarnation();
        ResidualDescentDoesNotBecomeGrounded();
        StagedMovementSequence();
        return Task.CompletedTask;
    }

    private static void PhysicsAndProjection()
    {
        var capped = CandidateAirMotionKinematics.SampleOrdinary(0, 0, 35, 1);
        Require(capped.Height == 16 && capped.UpperClamped && capped.RawVerticalVelocity == 0,
            "Current ordinary height must use the16-unit cap.");
        var ascending = CandidateAirMotionKinematics.SampleOrdinary(0, 0, 35, .9);
        Require(ascending.Height == 16 && ascending.RawVerticalVelocity > 0,
            "The clipped platform must retain its nonzero raw vertical speed.");
        var active = CandidateActiveAirMotion.Begin(0, 0, 2, 4, TimeSpan.Zero);
        Require(active.HeightAt(TimeSpan.FromSeconds(1)) == capped.Height, "Active motion bypassed the shared cap.");
        var owner = new CombatEffectEntity(2, Guid.NewGuid());
        var frame = new SceneAirSupportFrame(new("float-test"), new(10, 10), owner, 1);
        var trajectory = new SceneVictimFloatTrajectory(owner, owner, 1, TimeSpan.Zero,
            TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2), frame.Anchor, 0, 0, 2, 2, frame, null);
        Require(trajectory.TrySample(TimeSpan.FromSeconds(.9), out var sample) && sample.RelativeHeight == 16,
            "Victim sample bypassed the same capped segment.");
        Require(!trajectory.TrySample(TimeSpan.FromTicks(-1), out _) && !trajectory.TrySample(trajectory.Until, out _),
            "The victim interval must be start-inclusive and end-exclusive.");
        Require(trajectory.TrySample(trajectory.Until - TimeSpan.FromTicks(1), out _),
            "The last valid tick was retired early.");
        Require(trajectory.TryProject(TimeSpan.Zero, out var initial, out _) && initial.VelocityParameter == 2,
            "The exact original generation launch was lost.");
        Require(!trajectory.TryProject(TimeSpan.FromSeconds(.9), out _, out var reason)
            && reason == "victim-float-projection-unrepresentable-capped-segment",
            "Late projection reset the clipped rise budget.");
        Require(trajectory.TryProject(TimeSpan.FromSeconds(1.4), out var descending, out _)
            && descending.VelocityParameter < 0 && Math.Abs(descending.RelativeHeight - 14.7f) < .0001f,
            "Projection after the clipped platform should be representable.");
        var legacy = new SceneWorldEffectEvent(1, TimeSpan.Zero, owner, owner, frame.Anchor, 0, 0, TimeSpan.FromSeconds(2));
        Require(ReadFloat(WorldEffectPackets.FromEvent(legacy, TimeSpan.FromSeconds(.5)), 10) == 2
            && ReadFloat(WorldEffectPackets.FromEvent(legacy, TimeSpan.FromSeconds(2)), 14) == 0,
            "Untyped legacy float must retain original parameters and terminate, not fake a current trajectory.");
        var fall = CandidateActiveAirMotion.BeginRelativeFreeFall(sample.RelativeHeight, frame, 2, TimeSpan.Zero);
        Require(fall.Parameter == 0 && fall.MotionAt(TimeSpan.Zero).ActivationParameter == 2
            && fall.HeightAt(TimeSpan.FromSeconds(.1)) < sample.RelativeHeight
            && Math.Abs(fall.Until.TotalSeconds - Math.Sqrt(32d / 35)) < .000001,
            "Relative trace must have no impulse or activation-derived duration.");
        Require(Math.Abs(CandidateAirMotionKinematics.SampleOrdinary(7, 0, 0, .2).Height - 6.3f) < .0001f,
            "Zero-speed gravity changed relative origin.");
        Expect<ArgumentOutOfRangeException>(() => CandidateAirMotionKinematics.SampleOrdinary(0, 0, 35, double.NaN));
        Expect<ArgumentOutOfRangeException>(() => CandidateAirMotionKinematics.SampleOrdinary(0, 0, 35, -.1));
    }

    private static void CommitRenewAndEnd()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("float-test"), [], clock);
        var caster = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var victim = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        var source = new CombatEffectEntity(1, caster.Token);
        var target = new CombatEffectEntity(2, victim.Token);
        var runtime = Runtime(world, source, target);
        var pending = runtime.PrepareBatch([new(1, source, target, 1, 1, 0)], TimeSpan.Zero);
        Require(world.CanPrepareWorldEffectActions(pending.Result.WorldActions) && world.Snapshot().WorldEffectEvents.Count == 0,
            "Preparation installed or published a victim trajectory.");
        Require(world.TryCommitCombatEffectState(pending), "Real public float commit failed.");
        var launch = world.Snapshot().WorldEffectEvents.Single();
        var first = launch.VictimFloatTrajectory!;
        Require(first is { Generation: 1, SupportFrame: not null } && first.Owner == target && first.Source == source
            && first.WorldEventSequence == launch.Sequence,
            "Committed float lost exact source/target/generation/frame.");
        clock.Advance(TimeSpan.FromMilliseconds(200));
        var now = world.Snapshot().Elapsed;
        Require(first.TrySample(now, out var oldSample), "The active original segment cannot be sampled.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(1, source, target, 1, 1, 0)], now)),
            "Renewal did not use the public float commit.");
        var renewed = world.Snapshot().WorldEffectEvents.Last().VictimFloatTrajectory!;
        Require(renewed.Generation > first.Generation && renewed.HeightOrigin == oldSample.RelativeHeight
            && ReferenceEquals(renewed.SupportFrame, first.SupportFrame),
            "Renewal reset height/frame or reused its old generation.");
        var packet = WorldEffectPackets.FromEvent(world.Snapshot().WorldEffectEvents.Last(), now + TimeSpan.FromMilliseconds(20));
        Require(ReadFloat(packet, 6) == renewed.HeightOrigin && ReadFloat(packet, 10) == renewed.InitialParameter,
            "Journal launch must preserve original initialization, not silently rebase it.");
        clock.Advance(TimeSpan.FromSeconds(10));
        var ended = world.Snapshot();
        Require(ended.WorldEffectEvents.Count(e => e.VictimFloatGeneration == renewed.Generation && e.VictimFloatEndReason is not null) == 1,
            "Natural trajectory end was missing or duplicated.");
        var sequence = ended.LastWorldEffectSequence;
        Require(world.Snapshot().LastWorldEffectSequence == sequence && world.Snapshot().ActiveAirMotions.Count == 0,
            "Ended trajectory replayed a notification or survived in the snapshot.");
    }

    private static void DeathAndIncarnation()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("float-death"), [], clock);
        var caster = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var victim = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        var source = new CombatEffectEntity(1, caster.Token);
        var target = new CombatEffectEntity(2, victim.Token);
        var runtime = Runtime(world, source, target);
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(1, source, target, 1, 1, 0)], TimeSpan.Zero)),
            "Death lifecycle initial float failed.");
        var old = world.Snapshot().WorldEffectEvents.Last().VictimFloatTrajectory!;
        Require(world.TryCommitPlayerHealth(victim, _ => new ScenePersistedHealth<bool>(true, 0, 10), out _, memoryOnly: true),
            "Pure in-memory death did not commit.");
        var dead = world.Snapshot();
        Require(dead.WorldEffectEvents.Count(e => e.VictimFloatGeneration == old.Generation && e.VictimFloatEndReason == "owner-dead") == 1
            && !dead.ActiveAirMotions.Any(e => e.Owner == target), "Death retained or duplicated victim motion.");
        Require(world.UnregisterPlayer(victim), "Dead incarnation did not detach.");
        var next = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        Require(next.Token != victim.Token && !world.Snapshot().ActiveAirMotions.Any(e => e.Owner.ActorId == 2),
            "Reused actor ID inherited an old trajectory.");
    }

    private static void ResidualDescentDoesNotBecomeGrounded()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("float-down-frame"), [], clock);
        var caster = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var victim = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        var source = new CombatEffectEntity(1, caster.Token);
        var target = new CombatEffectEntity(2, victim.Token);
        var runtime = Runtime(world, source, target);
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(1, source, target, 1, 1, 0)], TimeSpan.Zero)),
            "Residual descent initial float failed.");
        clock.Advance(TimeSpan.FromMilliseconds(200));
        var now = world.Snapshot().Elapsed;
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(3, source, target, 1, 1, 0)], now)),
            "Residual descent FloatDown failed.");
        // A newly admitted zero-duration root remains indexed until the next
        // scene clock dispatch. Settle that real End before preparing another
        // detached proposal; public commit advances the scene and must reject
        // an older CAS baseline rather than silently rebasing this graph.
        now = world.Snapshot().Elapsed;
        Require(runtime.Snapshot(target).All(effect => effect.Definition.EffectId != 3),
            "FloatDown's zero-duration root End was not settled before the next proposal.");
        var next = runtime.PrepareBatch([new(1, source, target, 1, 1, 0)], now);
        Require(next.Result.Accepted && next.CanCommit,
            $"Fresh float proposal failed before commit: accepted={next.Result.Accepted}, reason={next.Result.Reason}, "
            + $"outcomes={string.Join(';', next.Result.Outcomes.Select(outcome => outcome.Reason))}.");
        Require(world.TryCommitCombatEffectState(next),
            "A new public float should still publish while support is unknown.");
        Require(world.Snapshot().WorldEffectEvents.Last().VictimFloatTrajectory is { SupportFrame: null },
            "FloatDown's still-descending target was reclassified as grounded.");
    }

    private static void SameBatchAndUnknownFrame()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("float-test"), [], clock);
        var caster = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var victim = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        var source = new CombatEffectEntity(1, caster.Token);
        var target = new CombatEffectEntity(2, victim.Token);
        var runtime = Runtime(world, source, target);
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch(
            [new(1, source, target, 1, 1, 0), new(2, source, target, 1, 1, 0)], TimeSpan.Zero)), "Same-batch float failed.");
        var trajectories = world.Snapshot().WorldEffectEvents.Select(e => e.VictimFloatTrajectory!).ToArray();
        Require(trajectories.Length == 2 && trajectories[1].Generation == trajectories[0].Generation + 1
            && trajectories[1].InitialParameter > trajectories[0].InitialParameter
            && ReferenceEquals(trajectories[1].SupportFrame, trajectories[0].SupportFrame),
            "Same-batch float did not read its staged predecessor.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(3, source, target, 1, 1, 0)], TimeSpan.Zero)),
            "Public FloatDown failed.");
        Require(world.Snapshot().WorldEffectEvents.Last().VictimFloatEndReason == "float-down"
            && !world.Snapshot().ActiveAirMotions.Any(e => e.VictimFloat), "FloatDown retained victim motion.");

        var other = new SharedSceneInstance(new("unknown-air"), [], clock);
        var lease = other.RegisterPlayer(3, 3, new(10, 10), 10, 10);
        var identity = new CombatEffectEntity(3, lease.Token);
        var unknownRuntime = Runtime(other, identity);
        Require(other.RecordPlayerJumpMotion(lease, new(0, .88f, .88f, 4), true), "Unknown-air baseline jump failed.");
        Require(other.TryCommitCombatEffectState(unknownRuntime.PrepareBatch([new(1, identity, identity, 1, 1, 0)], TimeSpan.Zero)),
            "Victim float should keep its public control when support is unknown.");
        var unknown = other.Snapshot().WorldEffectEvents.First(e => e.VictimFloatTrajectory is not null).VictimFloatTrajectory!;
        Require(unknown.SupportFrame is null && unknown.FrameIssue is not null,
            "An existing caster jump was promoted to victim shared support proof.");
    }

    private static void StagedMovementSequence()
    {
        foreach (var (root, count, anchor) in new[] { (4u, 1L, new ScenePoint(10, 9)),
            (5u, 2L, new ScenePoint(10, 10)), (7u, 0L, new ScenePoint(10, 10)) })
        {
            var clock = new Clock();
            var collision = new SceneCollisionMap(new(0, 0, 32, 32, 0x40, new byte[32 * 32]));
            var world = new SharedSceneInstance(new("staged-float-motion"), [], clock, collision: collision);
            var caster = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
            var victim = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
            var source = new CombatEffectEntity(1, caster.Token);
            var target = new CombatEffectEntity(2, victim.Token);
            var runtime = Runtime(world, source, target);
            Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(root, source, target, 1, 1, 0)], TimeSpan.Zero)),
                "Staged move/float failed to commit.");
            var snapshot = world.Snapshot();
            var trajectory = snapshot.WorldEffectEvents.Last(e => e.VictimFloatTrajectory is not null).VictimFloatTrajectory!;
            Require(trajectory.MovementSequence == count && trajectory.Anchor == anchor
                && snapshot.Actors.Single(actor => actor.ActorId == 2).Position == anchor,
                "Float did not retain the exact post-apply displacement sequence and anchor.");
            Require((trajectory.SupportFrame is not null) == (count == 0),
                "A staged round trip restored grounded support, or a no-op move consumed a movement sequence.");
            clock.Advance(TimeSpan.FromMilliseconds(100));
            snapshot = world.Snapshot();
            Require(snapshot.ActiveAirMotions.Any(e => e.Owner == target && e.VictimFloat && e.Generation == trajectory.Generation)
                && !snapshot.WorldEffectEvents.Any(e => e.VictimFloatGeneration == trajectory.Generation && e.VictimFloatEndReason is not null),
                "The correctly staged unknown-frame float was falsely retired as support-moved.");
            Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(6, source, target, 1, 1, 0)], snapshot.Elapsed)),
                "Subsequent real displacement failed.");
            snapshot = world.Snapshot();
            Require(snapshot.WorldEffectEvents.Count(e => e.VictimFloatGeneration == trajectory.Generation
                    && e.VictimFloatEndReason == "forced-support-movement") == 1
                && !snapshot.ActiveAirMotions.Any(e => e.Owner == target && e.VictimFloat),
                "A genuine later displacement did not retire the prior trajectory exactly once.");
        }
    }

    private static CandidateCombatEffectRuntime Runtime(SharedSceneInstance world, params CombatEffectEntity[] owners)
    {
        var programs = new[] { Program(1, new CandidateEffectFloatCommand(1, TimeSpan.FromSeconds(1.6))),
            Program(2, new CandidateEffectFloatCommand(1, TimeSpan.FromSeconds(.4))),
            Program(3, new CandidateEffectFloatDownCommand(1)),
            Program(4, new CandidateEffectDisplacementCommand(1, 1, 102, 100, false, 0),
                new CandidateEffectFloatCommand(2, TimeSpan.FromSeconds(1.6))),
            Program(5, new CandidateEffectDisplacementCommand(1, 1, 102, 100, false, 0),
                new CandidateEffectDisplacementCommand(2, -1, 102, 100, false, 0),
                new CandidateEffectFloatCommand(3, TimeSpan.FromSeconds(1.6))),
            Program(6, new CandidateEffectDisplacementCommand(1, 1, 105, 125, false, 0)),
            Program(7, new CandidateEffectDisplacementCommand(1, 0, 102, 100, false, 0),
                new CandidateEffectFloatCommand(2, TimeSpan.FromSeconds(1.6))) }.ToDictionary(p => p.Definition.EffectId);
        var runtime = new CandidateCombatEffectRuntime(id => new(programs[id], null), (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations(owners.Select(owner =>
            new CandidateEffectOwnerRegistration(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)).ToArray())),
            "Pure owner registration failed.");
        return runtime;
    }
    private static CandidateCombatEffectProgram Program(uint id, params CandidateEffectOnceCommand[] commands)
    {
        var definition = new CurrentCombatEffectDefinition(id, id.ToString(), 0, 1, 0, 0, 0, 0, 1,
            [], [], 0, 0, new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray());
        return new(definition, [], [], commands, []);
    }
    private static float ReadFloat(byte[] bytes, int offset) => BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)));
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected{typeof(T).Name}"); }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
}
