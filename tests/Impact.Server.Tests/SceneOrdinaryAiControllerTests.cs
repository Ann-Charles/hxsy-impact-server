using Impact.Server.Domain;

internal static partial class SceneOrdinaryAiControllerTests
{
    private static readonly Guid Lease = new("8b99244d-19d1-4aec-b650-27b2c758ec92");

    public static Task Run()
    {
        VerifyMovingEnemyAndAwait();
        VerifyRangeGeometry();
        VerifySameTimestampInvalidation();
        VerifyDeathFreeze();
        VerifyPausedPatrolAndReturn();
        VerifyCoarseReturnArrival();
        VerifyGuardPolicies();
        VerifyReturnPolicies();
        VerifyAttackInhibition();
        VerifyInputValidation();
        VerifyKeepDistance();
        return Task.CompletedTask;
    }

    private static void VerifyMovingEnemyAndAwait()
    {
        var ai = Controller();
        var enemy = Target(20, 10);
        Require(ai.Engage(At(0), enemy) && ai.State.Phase == SceneOrdinaryAiPhase.Hunt
            && ai.Motion is { IsMoving: true, Speed: 2, Goal: { X: 16, Y: 10 } },
            "Passive engagement did not use both radii and adjusted attack range for its full chase goal.");
        var firstGoal = ai.Motion;
        ai.Advance(At(1), true, enemy);
        Require(ai.Position == new ScenePoint(12, 10) && ai.Motion == firstGoal,
            "A chase integration step replaced an unchanged native goal or used walk speed.");
        enemy = enemy with { Position = new(20, 14) };
        ai.Advance(At(2), true, enemy);
        Require(ai.Position.X > 12 && ai.Position.Y > 10 && ai.Motion.Goal.Y > 10
            && ai.Motion.Revision > firstGoal.Revision && Near(Distance(ai.Motion.Goal, enemy.Position), 4),
            "A moved current-world enemy did not change the chase direction and edge goal.");
        ai.Advance(At(20), true, enemy);
        Require(ai.State.Phase == SceneOrdinaryAiPhase.CombatAwaitExecution
            && ai.State.TargetIdentity == enemy.Identity && !ai.Motion.IsMoving && ai.Motion.Speed == 2
            && Near(Distance(ai.Position, enemy.Position), 4),
            "Chase arrival did not stop at the edge and wait for an actual combat executor.");
        var stopped = ai.Motion;
        ai.Advance(At(100), true, enemy);
        Require(ai.Motion == stopped && ai.State.Phase == SceneOrdinaryAiPhase.CombatAwaitExecution
            && ai.State.ReturnCompletions == 0 && enemy.IsAlive && ai.Engage(At(100), enemy)
            && ai.Motion == stopped,
            "Waiting invented another attack cycle/result or repeated engagement restarted the stopped target.");
    }

    private static void VerifyRangeGeometry()
    {
        foreach (var (range, expectedEdge) in new[] { (.25f, 2.25), (.5f, 2.5), (.6f, 2.1) })
        {
            var ai = Controller(Profile() with { MaxAttackRange = range });
            var enemy = Target(16, 10) with { Radius = 1 };
            Require(ai.Engage(At(0), enemy) && Near(Distance(ai.Motion.Goal, enemy.Position), expectedEdge),
                "The .5 range boundary subtracted the approach margin incorrectly or omitted a body radius.");
        }
        var inRange = Controller();
        var target = Target(14.5f, 10);
        Require(inRange.Engage(At(0), target)
            && inRange.State.Phase == SceneOrdinaryAiPhase.CombatAwaitExecution
            && inRange.Position == new ScenePoint(10, 10) && !inRange.Motion.IsMoving,
            "Initial Hunt phase ignored its inclusive full attack range or moved an already reachable enemy.");
        var unchanged = inRange.Motion;
        Require(inRange.Engage(At(0), target) && inRange.Motion == unchanged,
            "Same-target damage shifted an existing combat wait from full range to approach range.");
        inRange.Advance(At(0), true, target with { Position = new(16, 10) });
        Require(inRange.State.Phase == SceneOrdinaryAiPhase.Hunt && inRange.Motion.IsMoving
            && inRange.Motion.Goal == new ScenePoint(12, 10),
            "A target leaving full attack range did not resume Hunt at the same timestamp.");
    }

    private static void VerifySameTimestampInvalidation()
    {
        foreach (var cause in new[] { "left", "dead", "lease" })
        {
            var ai = Controller();
            var target = Target(30, 10);
            Require(ai.Engage(At(0), target), "The invalidation fixture could not engage.");
            ai.Advance(At(1), true, target);
            var position = ai.Position;
            var revision = ai.Motion.Revision;
            var changed = cause switch
            {
                "left" => null,
                "dead" => target with { IsAlive = false },
                _ => target with { Identity = target.Identity with { LeaseToken = Guid.NewGuid() } }
            };
            ai.Advance(At(1), true, changed);
            Require(ai.Position == position && ai.State.Phase == SceneOrdinaryAiPhase.Return
                && ai.State.TargetIdentity is null && ai.State.ReturnGoal == new ScenePoint(10, 10)
                && ai.Motion.Revision > revision && ai.Motion.IsMoving,
                "Same-time target loss/death/lease replacement inherited a combat target or added movement.");
            if (cause == "lease")
                Require(!ai.Engage(At(1), changed!), "A replacement lease inherited an active return's old enemy.");
            ai.Advance(At(2), true, null);
            Require(ai.Position == new ScenePoint(10, 10) && ai.State.Phase == SceneOrdinaryAiPhase.Roam
                && ai.State.ReturnCompletions == 1 && !ai.Motion.IsMoving && ai.Motion.Speed == 1,
                "A completed ordinary return added rest, retained combat or failed to restore walk mode.");
        }
    }

    private static void VerifyDeathFreeze()
    {
        var ai = Controller();
        var target = Target(30, 10);
        Require(ai.Engage(At(0), target), "The death fixture could not engage.");
        ai.Advance(At(1), true, target);
        var position = ai.Position;
        var revision = ai.Motion.Revision;
        ai.Advance(At(100), false, target);
        Require(ai.State.Phase == SceneOrdinaryAiPhase.Dead && ai.Position == position
            && ai.Motion.Revision > revision && !ai.Motion.IsMoving && ai.Motion.Speed == 2,
            "Death backfilled a stale segment, kept active movement or zeroed base speed.");
        var frozen = ai.Motion;
        ai.Advance(At(100), false, null);
        ai.Advance(At(200), true, target);
        Require(ai.Motion == frozen && ai.Position == position && !ai.Engage(At(200), target),
            "A dead controller resumed movement or repeated its final motion transition.");
    }

    private static void VerifyPausedPatrolAndReturn()
    {
        var ai = Controller(placement: Placement(patrol: true));
        Require(ai.Motion.SourceSlot == 1 && ai.Motion.Goal == new ScenePoint(14, 10),
            "The ordinary AI wrapper reset the source selector's initial cursor.");
        ai.Advance(At(2), true, null);
        var target = Target(30, 10);
        Require(ai.Position == new ScenePoint(12, 10) && ai.Engage(At(2), target)
            && ai.State.RetainedPatrolSourceSlot == 1, "Engagement did not retain the interrupted patrol source.");
        ai.Advance(At(100), true, target);
        var beforeReturn = ai.Motion.Revision;
        ai.Advance(At(100), true, null);
        ai.Advance(At(108), true, null);
        Require(ai.State.Phase == SceneOrdinaryAiPhase.Roam && ai.Position == new ScenePoint(10, 10)
            && ai.Motion is { IsMoving: true, SourceSlot: 2, Speed: 1, Goal: { X: 18, Y: 10 } }
            && ai.Motion.Revision > beforeReturn,
            "Return reconstructed patrol cursor0, replayed time away or added a two-second arrival rest.");
        ai.Advance(At(109), true, null);
        Require(ai.Position == new ScenePoint(11, 10) && ai.Motion.SourceSlot == 2,
            "Resumed patrol caught up the paused 100 seconds instead of integrating from return completion.");

        // A repeated next goal remains a source slot and keeps the selector's previous goal/RNG.
        var duplicate = Controller(placement: Placement(patrol: true, duplicate: true));
        duplicate.Advance(At(2), true, null);
        Require(duplicate.Engage(At(2), target), "The duplicate-resume fixture could not engage.");
        duplicate.Advance(At(100), true, target);
        duplicate.Advance(At(100), true, null);
        duplicate.Advance(At(108), true, null);
        Require(duplicate.Motion is { SourceSlot: 2, IsMoving: false, Goal: { X: 14, Y: 10 } }
            && duplicate.Position == new ScenePoint(10, 10),
            "Resume discarded a repeated source goal or reset the previous-goal policy.");
        duplicate.Advance(At(114.999), true, null);
        Require(duplicate.Motion.SourceSlot == 2 && !duplicate.Motion.IsMoving,
            "Resume bypassed the repeated-goal minimum rest and RNG state.");
        duplicate.Advance(At(119), true, null);
        Require(duplicate.Motion.SourceSlot == 0,
            "The retained repeated-goal wait failed to select its next source slot.");
    }

    private static void VerifyGuardPolicies()
    {
        var unknown = Controller(Profile() with { GuardDefault = SceneOrdinaryAiGuardDefault.Unknown });
        Require(!unknown.Engage(At(0), Target(30, 10)) && unknown.State.Phase == SceneOrdinaryAiPhase.Hold
            && unknown.State.Reason == SceneOrdinaryAiReason.GuardDefaultUnknown && !unknown.Motion.IsMoving,
            "Guard0 with no mapped default silently became an unlimited chase.");
        var ordinary = Controller();
        Require(!ordinary.Engage(At(0), Target(56, 10)) && ordinary.State.ReturnCompletions == 1
            && ordinary.State.TargetIdentity is null && !ordinary.Motion.IsMoving,
            "V15 ordinary guard0 failed to apply its explicit 45-unit candidate fallback.");
        var boss = Controller(Profile() with { GuardDefault = SceneOrdinaryAiGuardDefault.V15Boss75 });
        Require(boss.Engage(At(0), Target(56, 10)) && boss.Motion.IsMoving,
            "An explicitly selected Boss75 fallback was replaced with the ordinary fallback.");
        var disabled = Controller(Profile() with
        {
            GuardDefault = SceneOrdinaryAiGuardDefault.Unknown,
            CandidateFlags = Flags() with { DisableGuard = true }
        });
        Require(disabled.Engage(At(0), Target(56, 10)), "Explicit disable-guard policy still required a default radius.");

        foreach (var fromBirth in new[] { false, true })
        {
            var ai = Controller(Profile() with
            {
                GuardRadius = 48,
                CandidateFlags = Flags() with { GuardFromBirth = fromBirth }
            }, Placement(patrol: true));
            ai.Advance(At(4), true, null);
            var accepted = ai.Engage(At(4), Target(60, 10));
            Require(fromBirth ? !accepted && ai.State.Phase == SceneOrdinaryAiPhase.Return : accepted,
                "The caller's birth/engage guard-anchor candidate was ignored.");
        }
    }

    private static void VerifyCoarseReturnArrival()
    {
        var coarse = Controller(placement: Placement(patrol: true));
        var fine = Controller(placement: Placement(patrol: true));
        var target = Target(30, 10);
        foreach (var ai in new[] { coarse, fine })
        {
            ai.Advance(At(1), true, null);
            Require(ai.Engage(At(1), target), "The coarse Return fixture could not engage.");
            ai.Advance(At(2), true, target);
            Require(ai.Position == new ScenePoint(13, 10), "The coarse Return fixture lost its actual chase position.");
            ai.Advance(At(2), true, null);
        }
        fine.Advance(At(3.5), true, null);
        Require(fine.State.Phase == SceneOrdinaryAiPhase.Roam && fine.Position == new ScenePoint(10, 10),
            "Return did not resume Roam at the actual physical arrival time.");
        var previous = 3.5;
        foreach (var seconds in new[] { 10d, 25d })
        {
            for (var sample = 1; sample <= 10; sample++)
                fine.Advance(At(previous + (seconds - previous) * sample / 10), true, null);
            coarse.Advance(At(seconds), true, null);
            Require(Near(Distance(coarse.Position, fine.Position), 0) && coarse.Motion == fine.Motion
                && coarse.State == fine.State,
                "A coarse Return tick lost time after arrival or changed the retained patrol selector/revision.");
            previous = seconds;
        }
    }

    private static void VerifyReturnPolicies()
    {
        var unknown = Controller(Profile() with { ReturnPolicy = SceneOrdinaryAiReturnPolicy.Unknown }, Placement(patrol: true));
        unknown.Advance(At(2), true, null);
        var heldPosition = unknown.Position;
        Require(!unknown.Engage(At(2), Target(30, 10)) && unknown.State.Phase == SceneOrdinaryAiPhase.Hold
            && unknown.State.Reason == SceneOrdinaryAiReason.ReturnPolicyUnknown
            && unknown.Position == heldPosition && unknown.State.TargetIdentity is null && !unknown.Motion.IsMoving,
            "An unknown return policy allowed a Hunt goal before its group semantics were resolved.");
        foreach (var policy in new[] { SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
            SceneOrdinaryAiReturnPolicy.GroupAttackStart })
        {
            var ai = Controller(Profile() with { ReturnPolicy = policy }, Placement(patrol: true));
            ai.Advance(At(2), true, null);
            var target = Target(30, 10);
            Require(ai.Engage(At(2), target), "The return-policy fixture could not engage.");
            ai.Advance(At(3), true, target);
            var position = ai.Position;
            ai.Advance(At(3), true, null);
            Require(ai.State.Phase == SceneOrdinaryAiPhase.Return && ai.Position == position
                    && ai.State.ReturnGoal == new ScenePoint(policy == SceneOrdinaryAiReturnPolicy.GroupNoneBirth ? 10 : 12, 10),
                "Unknown group semantics guessed a return goal or a known group policy chose the wrong anchor.");
        }
    }

    private static void VerifyAttackInhibition()
    {
        var noAttack = Controller(Profile() with { CandidateFlags = Flags() with { NoAttack = true } }, Placement(patrol: true));
        Require(!noAttack.Engage(At(1), Target(30, 10)) && noAttack.Position == new ScenePoint(11, 10)
            && noAttack.State.Phase == SceneOrdinaryAiPhase.Roam && noAttack.Motion is { IsMoving: true, SourceSlot: 1 },
            "Static no-attack refused combat by freezing a valid Roam patrol.");
        noAttack.Advance(At(2), true, null);
        Require(noAttack.Position == new ScenePoint(12, 10), "A rejected no-attack engagement paused later Roam movement.");
        var noMelee = Controller(Profile() with { CandidateFlags = Flags() with { NoMeleeAttack = true } });
        var target = Target(12, 10);
        Require(noMelee.Engage(At(0), target) && noMelee.State.Phase == SceneOrdinaryAiPhase.Hunt
            && noMelee.State.Reason == SceneOrdinaryAiReason.NoMeleeAttack && !noMelee.Motion.IsMoving,
            "No-melee without a supported skill executor invented ordinary combat execution.");
        noMelee.Advance(At(10), true, target);
        Require(noMelee.State.Phase == SceneOrdinaryAiPhase.Hunt && noMelee.Position == new ScenePoint(10, 10),
            "No-melee waiting manufactured a hit or movement while no executor was available.");
    }

    private static void VerifyInputValidation()
    {
        foreach (var profile in new[] { Profile() with { RunSpeed = 0 }, Profile() with { WalkSpeed = float.MaxValue },
            Profile() with { MaxAttackRange = float.NaN }, Profile() with { BodyRadius = -1 }, Profile() with { GuardRadius = -1 } })
            Expect<InvalidDataException>(() => Controller(profile));
        var ai = Controller();
        Require(!ai.Engage(At(0), Target(20, 10) with { Radius = -1 })
            && !ai.Engage(At(0), Target(20, 10) with { Identity = new(1, Guid.Empty) })
            && !ai.Engage(At(0), Target(20, 10) with { Position = new(float.NaN, 10) }),
            "Unsupported target identity, radius or position entered an ordinary chase.");
        ai.Advance(At(1), true, null);
        Expect<InvalidOperationException>(() => ai.Advance(At(0), true, null));
    }

    private static SceneOrdinaryAiCandidateFlags Flags() => new(false, false, false, false, false);
    private static SceneOrdinaryAiProfile Profile() => new(1, 2, 2, 1, 0,
        SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth, Flags());
    private static SceneOrdinaryAiController Controller(SceneOrdinaryAiProfile? profile = null, LocalScenePlacement? placement = null) =>
        new(placement ?? Placement(), profile ?? Profile(), new LocalScenePolicy());
    private static SceneOrdinaryAiTarget Target(float x, float y) => new(1, Lease, new(x, y), 1.5f);
    private static LocalScenePlacement Placement(bool patrol = false, bool duplicate = false) => new(1, 40325, new(10, 10),
        IsOffensiveTarget: true, PatrolEnabled: patrol,
        PatrolRoute: patrol ? new ScenePatrolRoute(3, [new(0, new(14, 14), 1, 0),
            new(1, new(14, 10), 0, 0),
            new(2, new(duplicate ? 14 : 18, 10), 0, 0)]) : null);
    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);
    private static double Distance(ScenePoint left, ScenePoint right) =>
        Math.Sqrt((double)(left.X - right.X) * (left.X - right.X) + (double)(left.Y - right.Y) * (left.Y - right.Y));
    private static bool Near(double left, double right) => Math.Abs(left - right) < .0001;
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
