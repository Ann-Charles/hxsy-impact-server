using Impact.Server.Domain;
using Impact.Service.Transport;

internal static partial class SharedSceneMonsterSkillTests
{
    internal static async Task ScheduledFrames()
    {
        var clock = new AutomaticCombatTestData.Clock();
        var patrol = new LocalScenePlacement(1, 40323, new(0, 0), [new(10, 0)],
            PatrolEnabled: true, InitialMaxHp: 1000, IsOffensiveTarget: true);
        var world = new SharedSceneInstance(new("S002"), [patrol], clock, new(PatrolSpeed: 1));
        world.UseScheduledSnapshots();
        var first = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var second = world.RegisterPlayer(2, 2, new(0, 0), 100, 100);
        var biology = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        var before = world.ReadUpdateActorsDiagnostics();
        clock.Advance(TimeSpan.FromSeconds(5));
        for (var index = 0; index < 100; index++)
        {
            Require(world.ObservePlayerMovement(second, new(0, index % 2)) is { Accepted: true }
                && world.TryDamage(first, biology, 1, 20).Accepted
                && world.TryCommitPlayerHealth(first, actor => new ScenePersistedHealth<bool>(true,
                    actor.CurrentHp, actor.MaxHp), out _, memoryOnly: true),
                "A scheduled role mutation lost its own immediate committed result.");
            world.DispatchPlayerFury(); world.DispatchMonsterSkills(); world.DispatchOrdinaryCombat();
            world.DispatchPlayerOrdinaryCombat(); world.DispatchPlayerTargetSkills(); world.DispatchOwnedSummonSkills();
        }
        Require(world.Snapshot().Elapsed == TimeSpan.Zero
            && world.Snapshot().Actors.Single(actor => actor.ActorId == biology) is
                { Position: { X: 0, Y: 0 }, CurrentHp: 900 },
            "Role operations or combat phases advanced the first frame or lost ordered damage.");
        world.AdvanceScheduledFrame();
        Require(world.ReadSceneElapsed() == TimeSpan.FromSeconds(5)
            && world.Snapshot().Actors.Single(actor => actor.ActorId == biology).Position == new ScenePoint(5, 0),
            "The first scheduled frame failed to advance shared patrol/time exactly once.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var held = world.TryReserveMapAction(Guid.NewGuid(), first, [])
            ?? throw new InvalidOperationException("Scheduled reservation fixture failed.");
        held.AbortBeforeCommit();
        var protectedFrame = false;
        Require(world.TryCommitPlayerHealth(first, actor =>
        {
            try { world.AdvanceScheduledFrame(); }
            catch (InvalidOperationException) { protectedFrame = true; }
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _, memoryOnly: true) && protectedFrame
            && world.ReadSceneElapsed() == TimeSpan.FromSeconds(5),
            "Explicit frame advancement bypassed the protected resource callback or reservation advanced time.");
        world.AdvanceScheduledFrame();
        var after = world.ReadUpdateActorsDiagnostics();
        Require(world.ReadSceneElapsed() == TimeSpan.FromSeconds(6)
            && (!ServicePerformanceDiagnostics.Enabled || after.Count - before.Count == 2),
            "Two explicit frames were multiplied by per-role operations or combat phases.");
        clock.Advance(TimeSpan.FromSeconds(100));
        Require(world.FreezeMapPlayerRetirement(first), "Scheduled retirement freeze failed.");
        Require(world.TryCaptureRetiredMapPlayer(first, out var retired, out _, out _, out var retiredAt, out _)
            && retired!.CurrentHp == 100 && retiredAt == TimeSpan.FromSeconds(6),
            "Retirement lost the final committed role state or implicitly advanced an unrelated world turn.");
        var replacement = world.RegisterPlayer(1, 1, new(7, 0), 73, 100);
        Require(replacement.Token != first.Token && !world.TryReadPlayerState(first, out _, out _)
            && world.TryReadPlayerState(replacement, out var reentered, out var enteredAt)
            && reentered.CurrentHp == 73 && enteredAt == retiredAt,
            "Reentry reused a retired lease or reset the scheduled scene clock.");
        Require(world.DetachPlayer(replacement) && world.DetachPlayer(second), "Scheduled retirement/reentry cleanup failed.");

        var legacyClock = new AutomaticCombatTestData.Clock();
        var legacy = new SharedSceneInstance(new("S002"), [], legacyClock);
        legacyClock.Advance(TimeSpan.FromSeconds(1));
        Require(legacy.Snapshot().Elapsed == TimeSpan.FromSeconds(1), "Legacy on-demand advancement changed.");

        // Actual compiled float/control effect: cuts retain their individual
        // dispatch phases, while expiry is driven solely by the world frame.
        var f = new Fixture(rootEffect: 58078, separated: true, qualifiedBiology: true);
        f.World.UseScheduledSnapshots(); f.Engage(); f.World.AdvanceScheduledFrame();
        Require(f.World.DispatchMonsterSkills().Started == 1, "Scheduled control cast admission failed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 0, "A combat phase advanced its own clock.");
        f.World.AdvanceScheduledFrame();
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1 && f.Calls == 1,
            "Scheduled first impact was lost or duplicated.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200)); f.World.AdvanceScheduledFrame();
        Require(f.World.DispatchMonsterSkills().CommittedCuts == 1 && f.Calls == 2
            && f.World.Snapshot().WorldEffectEvents.Any(effect => effect.FloatDuration == TimeSpan.FromMilliseconds(1600)),
            "Scheduled second impact/compiled control failed to commit in its existing phase.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1599)); f.World.AdvanceScheduledFrame();
        Require(f.World.ObservePlayerMovement(f.Lease, new(110, 100)) is { Accepted: false }
            && !f.World.Snapshot().WorldEffectEvents.Any(effect => effect.FloatDuration == TimeSpan.Zero),
            "Scheduled control expired before its exact deadline.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(f.World.ObservePlayerMovement(f.Lease, new(110, 100)) is { Accepted: false },
            "A role operation performed the due frame's global expiry.");
        f.World.AdvanceScheduledFrame();
        var deadlineState = f.World.Snapshot();
        var deadlineMove = f.World.ObservePlayerMovement(f.Lease, new(110, 100));
        f.World.TryReadCombatControls(new(f.Lease.ActorId, f.Lease.Token), out var deadlineControls);
        _ = deadlineControls!.TryGet(CandidateEffectControl.NoMove, out var deadlineNoMove);
        Require(deadlineState.WorldEffectEvents.Count(effect => effect.FloatDuration == TimeSpan.Zero) == 1
            && deadlineNoMove == 1 && deadlineMove is { Accepted: false },
            "The exact float deadline failed to end its presentation independently of the remaining NoMove Buff: "
                + $"elapsed={deadlineState.Elapsed}; move={deadlineMove?.Accepted}; noMove={deadlineNoMove}; events="
                + string.Join(';', deadlineState.WorldEffectEvents.Select(effect => $"{effect.At}/{effect.FloatDuration}/{effect.Action}")));
        f.World.AdvanceScheduledFrame();
        Require(f.World.Snapshot().WorldEffectEvents.Count(effect => effect.FloatDuration == TimeSpan.Zero) == 1,
            "Another scheduled frame duplicated an already expired control publication.");
        var controlEnd = deadlineState.CombatBuffs!.Active.Single(buff => buff.Owner == new CombatEffectEntity(f.Lease.ActorId, f.Lease.Token))
            .Instance.ExpiresAt ?? throw new InvalidOperationException("Finite control fixture lost its actual expiry.");
        f.Clock.Advance(controlEnd - deadlineState.Elapsed - TimeSpan.FromTicks(1)); f.World.AdvanceScheduledFrame();
        Require(f.World.ObservePlayerMovement(f.Lease, new(110, 100)) is { Accepted: false },
            "The source control Buff expired before its own exact deadline.");
        f.Clock.Advance(TimeSpan.FromTicks(1)); f.World.AdvanceScheduledFrame();
        Require(f.World.ObservePlayerMovement(f.Lease, new(110, 100)) is { Accepted: true },
            "The source control Buff failed to release movement on its actual expiry frame.");
        await MapSceneEventProductionCreditTests.ScheduledRetirementFollowups();
        Console.WriteLine("VERIFIED scheduled frames: 100 role turns x six phases, two explicit world advances, protected callback, exact control expiry, ordered impacts, EOF child/event closure with A/B isolation, retirement/reentry and legacy advancement.");
    }
}
