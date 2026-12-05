using Impact.Server.Domain;

internal static class CandidateOrdinaryMeleeDamageTests
{
    private static readonly CandidateOrdinaryMeleeEligibility Ordinary = new(
        CandidateOrdinaryMeleeBranch.OrdinaryMobToPlayerEmptyCombatEffects,
        CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune);

    public static Task Run()
    {
        VerifyHitAndMissBoundaries();
        VerifyCriticalBoundaryAndRounding();
        VerifyMinimumDamageAndRollOrder();
        VerifyDefenceOverflow();
        VerifyLevelInputsAndOffsets();
        VerifySignedThresholdAndWideProduct();
        VerifyUnsupportedInputsAndRandomContract();
        return Task.CompletedTask;
    }

    private static void VerifyHitAndMissBoundaries()
    {
        var target = Target() with { FinalDodge = int.MaxValue };
        var equal = Resolve(Attacker(), target, new((10000, 500), (10000, 1)));
        Require(equal.Rates.DodgePercent == 95 && equal.Rates.HitThreshold == 500
            && equal.Outcome == CandidateOrdinaryMeleeOutcome.Hit && equal.ResolvedDamage == 1000,
            "The signed inclusive hit test rejected its exact threshold or lost the 95-percent dodge cap.");
        var missRandom = new TraceRandom((10000, 501));
        var miss = Resolve(Attacker(), target, missRandom);
        Require(miss.Outcome == CandidateOrdinaryMeleeOutcome.Miss && miss.ResolvedDamage == 0
            && miss.PhysicalDamage == 0 && miss.MinimumDamageRoll is null && miss.CriticalRoll is null
            && missRandom.CallCount == 1,
            "A miss calculated damage, consumed a floor/critical roll or changed its zero result.");

        var bonus = Resolve(Attacker() with { FinalHitRatePercent = 75 }, Target(),
            new((10000, 9999), (10000, 1)));
        Require(bonus.Rates.HitThreshold == 17500 && bonus.Rates.SignedHitThreshold == 17500,
            "The ordinary hit formula acquired an invented 100-percent cap.");
    }

    private static void VerifyCriticalBoundaryAndRounding()
    {
        var attacker = Attacker() with { Level = 3, FinalCritical = 20 };
        var equal = Resolve(attacker, Target(), new((10000, 0), (10000, 1026)));
        var above = Resolve(attacker, Target(), new((10000, 0), (10000, 1027)));
        Require(equal.Rates.CriticalThreshold == 1026
            && equal.Outcome == CandidateOrdinaryMeleeOutcome.Critical && equal.ResolvedDamage == 1300
            && above.Outcome == CandidateOrdinaryMeleeOutcome.Hit && above.ResolvedDamage == 1000,
            "Critical used the wrong level demand, changed >= to >, or ignored the caller's multiplier.");

        var midpoint = Resolve(Attacker() with { FinalAttack = 5 }, Target(),
            new((10000, 0), (10000, 0)));
        Require(midpoint.Rates.CriticalThreshold == 0 && midpoint.Outcome == CandidateOrdinaryMeleeOutcome.Critical
            && midpoint.PhysicalDamage == 5 && midpoint.ResolvedDamage == 7,
            "Zero-threshold roll0 equality or native lroundf(6.5)=7 changed.");
        var minimumFactor = Resolve(Attacker() with { FinalAttack = 10, FinalCriticalDamagePercent = 0 },
            Target(), new((10000, 0), (10000, 0)));
        Require(minimumFactor.Rates.CriticalDamageFactor == 100 && minimumFactor.ResolvedDamage == 10,
            "The physical critical multiplier lost its minimum100 or silently substituted default130.");
    }

    private static void VerifyMinimumDamageAndRollOrder()
    {
        foreach (var (rawAttack, floorRoll, expected) in new[] { (0, 0, 1), (4, 3, 4) })
        {
            var random = new TraceRandom((10000, 9999), (4, floorRoll), (10000, 1));
            var result = Resolve(Attacker() with { FinalAttack = rawAttack }, Target(), random);
            Require(result.Outcome == CandidateOrdinaryMeleeOutcome.Hit && result.ResolvedDamage == expected
                && result.MinimumDamageRoll == floorRoll && result.CriticalRoll == 1 && random.CallCount == 3,
                "The successful <=4 physical floor used a wrong bound, fixed damage or a different RNG order.");
        }
        var noFloorRandom = new TraceRandom((10000, 0), (10000, 1));
        var noFloor = Resolve(Attacker() with { FinalAttack = 5 }, Target(), noFloorRandom);
        Require(noFloor.ResolvedDamage == 5 && noFloor.MinimumDamageRoll is null && noFloorRandom.CallCount == 2,
            "Physical5 consumed the random1..4 floor or was replaced by it.");
        var criticalFloor = Resolve(Attacker() with { FinalAttack = 0 }, Target(),
            new((10000, 0), (4, 3), (10000, 0)));
        Require(criticalFloor.PhysicalDamage == 4 && criticalFloor.ResolvedDamage == 5,
            "Critical was applied before the successful physical floor.");
    }

    private static void VerifyDefenceOverflow()
    {
        var attacker = Attacker() with { Level = 100 };
        var target = Target() with { Level = 100, ValidLevel = 100 };
        var baseResult = Resolve(attacker, target, new((10000, 0), (10000, 1)));
        var exact = Resolve(attacker, target with { FinalDefence = 21000 }, new((10000, 0), (10000, 1)));
        var one = Resolve(attacker, target with { FinalDefence = 21980 }, new((10000, 0), (10000, 1)));
        var cap = Resolve(attacker, target with { FinalDefence = int.MaxValue }, new((10000, 0), (10000, 1)));
        Require(exact.Rates.TargetDemand == 280 && exact.Rates.DefenceReducePercent == 75
            && one.Rates.DefenceReducePercent == 76 && cap.Rates.DefenceReducePercent == 80
            && baseResult.ResolvedDamage == 1000 && exact.ResolvedDamage == 250
            && one.ResolvedDamage == 250 && cap.ResolvedDamage == 250,
            "Defence q*75 threshold, P834/P835 overflow, or the independent physical25-percent floor changed.");

        var smallStep = Resolve(attacker, target with { FinalDefence = 21280 },
            new((10000, 0), (10000, 1)), CandidateOrdinaryMeleeParameters.V15Defaults with { DefenceOverflowStep = .5f });
        Require(smallStep.Rates.DefenceReducePercent == 76,
            "The defence overflow denominator lost its native max(step,1).");
    }

    private static void VerifyLevelInputsAndOffsets()
    {
        var source = Attacker() with { Level = 10 };
        var target = Target() with { Level = 1, ValidLevel = 20, FinalDefence = 2 };
        var result = Resolve(source, target, new((10000, 0), (10000, 1)));
        Require(result.Rates.TargetDemand == 1.55f && result.Rates.LevelOffset == -5
            && Near(result.Rates.DefenceReducePercent, 2f / 1.55f) && result.ResolvedDamage == 887,
            "Player Level and ValidLevel were conflated or the mob->player denominator became a minimum level pair.");
        var nextLevel = Resolve(Attacker(), Target() with { ValidLevel = 2 }, new((10000, 0), (10000, 1)));
        var manyLevels = Resolve(Attacker(), Target() with { ValidLevel = 100 }, new((10000, 0), (10000, 1)));
        Require(nextLevel.Rates.LevelOffset == -1 && nextLevel.ResolvedDamage == 980
            && manyLevels.Rates.LevelOffset == -40 && manyLevels.ResolvedDamage == 250,
            "The negative level offset changed its -1/-40 bounds or bypassed the physical floor.");
    }

    private static void VerifySignedThresholdAndWideProduct()
    {
        var wrapped = Resolve(Attacker(), Target(), new((10000, 0)),
            CandidateOrdinaryMeleeParameters.V15Defaults with { BaseHitPercent = 400 });
        Require(wrapped.Rates.HitThreshold == 40000 && wrapped.Rates.SignedHitThreshold == -25536
            && wrapped.Outcome == CandidateOrdinaryMeleeOutcome.Miss && wrapped.ResolvedDamage == 0,
            "A native signed low-word comparison became an unsigned/saturated hit threshold.");

        var large = Resolve(Attacker() with { FinalAttack = 10000000, FinalCriticalDamagePercent = 300 },
            Target(), new((10000, 0), (10000, 0)));
        Require(large.PhysicalDamage == 10000000 && large.ResolvedDamage == 30000000,
            "The signed64 critical product wrapped as int32 before conversion to float32.");
        var maximum = Resolve(Attacker() with { FinalAttack = 99999999, FinalCriticalDamagePercent = 300 },
            Target(), new((10000, 0), (10000, 0)));
        Require(maximum.PhysicalDamage == 100000000 && maximum.ResolvedDamage == 300000000,
            "Upper ordinary attack range lost native float32 conversion/rounding behavior.");
    }

    private static void VerifyUnsupportedInputsAndRandomContract()
    {
        foreach (var eligibility in new[]
        {
            Ordinary with { Branch = CandidateOrdinaryMeleeBranch.Unknown },
            Ordinary with { TargetState = CandidateOrdinaryMeleeTargetState.Unknown }
        })
        {
            var random = new TraceRandom();
            Expect<InvalidOperationException>(() => CandidateOrdinaryMeleeDamage.Resolve(
                Attacker(), Target(), eligibility, CandidateOrdinaryMeleeParameters.V15Defaults, random));
            Require(random.CallCount == 0, "An unsupported profile consumed RNG before rejection.");
        }
        foreach (var attacker in new[]
        {
            Attacker() with { Wave = 1 }, Attacker() with { Wave = -1 },
            Attacker() with { Level = 0 }, Attacker() with { Level = 101 }
        })
            Expect<InvalidOperationException>(() => Resolve(attacker, Target(), new()));
        foreach (var target in new[]
        {
            Target() with { Level = 101 }, Target() with { ValidLevel = 0 }, Target() with { ValidLevel = 101 }
        })
            Expect<InvalidOperationException>(() => Resolve(Attacker(), target, new()));
        foreach (var attacker in new[]
        {
            Attacker() with { FinalAttack = -1 }, Attacker() with { FinalAttack = 100000000 },
            Attacker() with { FinalCritical = 100000 }, Attacker() with { FinalCriticalDamagePercent = 301 },
            Attacker() with { FinalHitRatePercent = 76 }
        })
            Expect<ArgumentOutOfRangeException>(() => Resolve(attacker, Target(), new()));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target() with { FinalDodge = -1 }, new()));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target() with { FinalDefence = -1 }, new()));
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target(), new(),
                CandidateOrdinaryMeleeParameters.V15Defaults with { BaseHitPercent = invalid }));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target(), new(),
            CandidateOrdinaryMeleeParameters.V15Defaults with { BaseHitPercent = float.MaxValue }));
        Expect<InvalidOperationException>(() => Resolve(Attacker(), Target(), new((10000, -1))));
        Expect<InvalidOperationException>(() => Resolve(Attacker(), Target(), new((10000, 10000))));
        Expect<InvalidOperationException>(() => Resolve(Attacker() with { FinalAttack = 0 }, Target(),
            new((10000, 0), (4, 4))));
    }

    private static CandidateOrdinaryMeleeAttacker Attacker() => new(1, 1000, 0, 130, 0, 0);

    private static CandidateOrdinaryMeleeTarget Target() => new(1, 1, 0, 0);

    private static CandidateOrdinaryMeleeDamageResult Resolve(CandidateOrdinaryMeleeAttacker attacker,
        CandidateOrdinaryMeleeTarget target, TraceRandom random, CandidateOrdinaryMeleeParameters? parameters = null)
        => CandidateOrdinaryMeleeDamage.Resolve(attacker, target, Ordinary,
            parameters ?? CandidateOrdinaryMeleeParameters.V15Defaults, random);

    private static bool Near(float left, float right) => MathF.Abs(left - right) < .00001f;

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name} was not thrown.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class TraceRandom(params (int Bound, int Value)[] draws) : ICandidateOrdinaryMeleeRandom
    {
        public int CallCount { get; private set; }

        public int Next(int exclusiveUpperBound)
        {
            if (CallCount >= draws.Length)
                throw new InvalidOperationException("The calculator consumed an unplanned random draw.");
            var draw = draws[CallCount++];
            Require(draw.Bound == exclusiveUpperBound, "The calculator changed its native random bound/order.");
            return draw.Value;
        }
    }
}
