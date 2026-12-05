using Impact.Server.Domain;

internal static partial class SceneOrdinaryAiControllerTests
{
    private static void VerifyKeepDistance()
    {
        var profile = Profile() with { MaxAttackRange = 8, BodyRadius = .1f, KeepDistanceChance = 50,
            KeepDistanceHpThresholds = new sbyte[] { 0, 0, 0 } };
        var target = Target(11, 10);
        var collision = RetreatCollision();
        var ai = Controller(profile);
        var random = new RetreatRandom(50, 49, 6);
        Require(ai.Engage(At(0), target), "Retreat fixture did not engage.");
        Require(!ai.TryKeepDistance(At(3.999), target, random, collision) && random.Bounds.Count == 0,
            "Retreat ignored the strict integer-second gate.");
        Require(!ai.TryKeepDistance(At(4), target, random, collision) && random.Bounds.SequenceEqual(new[] { 100 }),
            "A draw equal to signed chance passed, or failed probability consumed an angle draw.");
        Require(!ai.TryKeepDistance(At(7.999), target, random, collision) && random.Bounds.Count == 1,
            "Failed retreat probability did not consume its interval.");
        Require(ai.TryKeepDistance(At(8), target, random, collision)
            && random.Bounds.SequenceEqual(new[] { 100, 100, 7 })
            && ai.State.KeepDistanceGoal == new ScenePoint(6, 10) && ai.Motion.IsMoving
            && ai.State.Phase == SceneOrdinaryAiPhase.Hunt,
            "Retreat used size/squared range, lost the angle draw, or stayed attackable.");
        Require(!ai.TryKeepDistance(At(8), target, random, collision) && random.Bounds.Count == 3,
            "Repeated observation started another retreat.");
        ai.Advance(At(9), true, target);
        Require(ai.Position == new ScenePoint(8, 10) && ai.IsKeepingDistance, "Retreat did not integrate run speed.");
        ai.SetMovementBlocked(At(9), true);
        ai.Advance(At(20), true, target);
        Require(ai.Position == new ScenePoint(8, 10) && !ai.Motion.IsMoving, "NoMove backfilled a retreat segment.");
        ai.SetMovementBlocked(At(20), false);
        ai.Advance(At(21), true, target);
        Require(ai.Position == new ScenePoint(6, 10) && !ai.IsKeepingDistance && !ai.Motion.IsMoving,
            "Retreat failed to finish after a movement-control pause.");

        var wall = RetreatCollision(wall: true);
        var clipped = Started(wall);
        Require(clipped.State.KeepDistanceGoal is { X: > 8.5f and < 10, Y: 10 },
            "Published retreat goal crossed a half-cell wall.");
        clipped.Advance(At(5), true, target);
        Require(clipped.Position.X > 8.5f && !wall.IsBlocked(clipped.Position) && !clipped.IsKeepingDistance,
            "Retreat integration passed through the collision stop or retained a completed segment.");
        var missing = Controller(profile);
        missing.Engage(At(0), target);
        Require(!missing.TryKeepDistance(At(4), target, new RetreatRandom(0, 0), null)
            && missing.State.KeepDistanceIssue == "collision-map-not-bound" && !missing.IsKeepingDistance,
            "Missing collision data admitted an unbounded retreat or lost its diagnosis.");

        foreach (var invalidation in new[] { "lost", "dead-target", "lease", "owner-dead", "displaced", "switch" })
        {
            var retiring = Started(collision);
            switch (invalidation)
            {
                case "lost": retiring.Advance(At(4), true, null); break;
                case "dead-target": retiring.Advance(At(4), true, target with { IsAlive = false }); break;
                case "lease": retiring.Advance(At(4), true, target with { Identity = new(1, Guid.NewGuid()) }); break;
                case "owner-dead": retiring.Advance(At(4), false, target); break;
                case "displaced": retiring.ApplyDisplacement(At(4), new(12, 12)); break;
                case "switch": retiring.Engage(At(4), target with { Identity = new(2, Lease) }); break;
            }
            Require(!retiring.IsKeepingDistance && retiring.State.KeepDistanceGoal is null,
                $"Retreat outlived {invalidation}.");
        }
        foreach (var chance in new sbyte[] { 0, -1, -128 })
        {
            var disabled = Controller(profile with { KeepDistanceChance = chance }); disabled.Engage(At(0), target);
            var noDraw = new RetreatRandom();
            Require(!disabled.TryKeepDistance(At(4), target, noDraw, collision) && noDraw.Bounds.Count == 0,
                "A nonpositive signed retreat chance consumed probability.");
        }
        var overlap = Controller(profile); overlap.Engage(At(0), Target(10, 10));
        Require(overlap.TryKeepDistance(At(4), Target(10, 10), new RetreatRandom(0, 0), collision)
            && overlap.State.KeepDistanceGoal == new ScenePoint(14, 14), "Overlap retreat lost the reference diagonal fallback.");
        var staged = Controller(profile with { KeepDistanceHpThresholds = new sbyte[] { 100, 100, 100 } });
        staged.Engage(At(0), target);
        var stageDraw = new RetreatRandom();
        Require(!staged.TryKeepDistance(At(4), target, stageDraw, collision, hpPercent: 99)
            && stageDraw.Bounds.Count == 0, "Retreat bypassed the reference combat HP-stage predicate.");
        var unknownPhase = Controller(profile with { KeepDistanceHpThresholds = null }); unknownPhase.Engage(At(0), target);
        Require(!unknownPhase.TryKeepDistance(At(4), target, new RetreatRandom(), collision)
            && unknownPhase.State.KeepDistanceIssue == "keep-distance-phase-input-unavailable",
            "Missing phase data was treated as an empty skill phase.");

        SceneOrdinaryAiController Started(SceneCollisionMap map)
        {
            var result = Controller(profile); result.Engage(At(0), target);
            Require(result.TryKeepDistance(At(4), target, new RetreatRandom(0, 0), map), "Retreat fixture did not start.");
            return result;
        }
    }

    private static SceneCollisionMap RetreatCollision(bool wall = false)
    {
        var cells = new byte[32 * 32];
        if (wall) for (var y = 0; y < 64; y++) cells[(16 + y * 64) >> 2] |= 0x40;
        return new(new SceneCollisionGrid(0, 0, 32, 32, 0x40, cells));
    }

    private sealed class RetreatRandom(params int[] values) : ICandidateOrdinaryMeleeRandom
    {
        private readonly Queue<int> remaining = new(values);
        public List<int> Bounds { get; } = [];
        public int Next(int exclusiveUpperBound)
        {
            Bounds.Add(exclusiveUpperBound);
            return remaining.Dequeue();
        }
    }
}
