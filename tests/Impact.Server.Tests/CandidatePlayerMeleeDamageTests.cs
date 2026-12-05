using Impact.Server.Domain;

internal static class CandidatePlayerMeleeDamageTests
{
    public static Task Run()
    {
        var dodge = Target() with { FinalDodge = 99999 };
        var equalityRandom = new TraceRandom((10000, 500));
        var equality = Resolve(Attacker(), dodge, equalityRandom);
        Require(equality.Outcome == CandidateOrdinaryMeleeOutcome.Miss && equality.Rates.HitThreshold == 500
            && equality.CriticalRoll is null && equalityRandom.Count == 1,
            "Player hit equality must miss without further damage rolls.");
        Require(Resolve(Attacker(), dodge, new((10000, 499), (10000, 0))).Outcome == CandidateOrdinaryMeleeOutcome.Hit,
            "Player zero critical threshold must fail even against roll0.");

        var criticalSource = Attacker() with { Level = 3, FinalCritical = 20 };
        var criticalTarget = Target() with { Level = 3, ValidLevel = 3 };
        var criticalEqual = Resolve(criticalSource, criticalTarget, new((10000, 0), (10000, 1026)));
        var criticalBelow = Resolve(criticalSource, criticalTarget, new((10000, 0), (10000, 1025)));
        Require(criticalEqual.Rates.CriticalThreshold == 1026 && criticalEqual.Outcome == CandidateOrdinaryMeleeOutcome.Hit
            && criticalBelow.Outcome == CandidateOrdinaryMeleeOutcome.Critical && criticalBelow.ResolvedDamage == 1300,
            "Player critical must preserve strict > and native threshold rounding.");
        var shared = Resolve(Attacker() with { Level = 100, FinalCritical = 20 }, Target(), new((10000, 0), (10000, 0)));
        Require(shared.Rates.SharedDemand == 1.55f && shared.Rates.CriticalThreshold == 1290,
            "Player-to-biology rates must use the minimum actual level.");

        var weaker = Resolve(Attacker(), Target() with { ValidLevel = 2 }, new((10000, 0), (10000, 0)));
        var distant = Resolve(Attacker(), Target() with { ValidLevel = 100 }, new((10000, 0), (10000, 0)));
        var stronger = Resolve(Attacker() with { Level = 100 }, Target(), new((10000, 0), (10000, 0)));
        Require(weaker.Rates.LevelOffset == -.25f && weaker.ResolvedDamage == 995
            && distant.Rates.LevelOffset == -10 && distant.ResolvedDamage == 800
            && stronger.Rates.LevelOffset == 10 && stronger.ResolvedDamage == 1200,
            "Player physical level adjustment must use quarter levels and the -10..10 clamp.");
        var protectedTarget = Target() with { Level = 100, ValidLevel = 100, FinalDefence = 99999 };
        var reduced = Resolve(Attacker() with { Level = 100 }, protectedTarget, new((10000, 0), (10000, 0)));
        Require(reduced.Rates.DefenceReducePercent == 80 && reduced.ResolvedDamage == 200,
            "Player physical damage acquired the mob25-percent floor.");
        var floor = Resolve(Attacker(), protectedTarget, new((10000, 0), (4, 3), (10000, 0)));
        Require(floor.Rates.SharedDemand == 1.55f && floor.PhysicalDamage == 4 && floor.MinimumDamageRoll == 3,
            "Player zero physical result must use the native1..4 floor after reduction.");
        var midpoint = Resolve(Attacker() with { FinalMeleeDamage = 5, FinalCritical = 1 }, Target(),
            new((10000, 0), (10000, 0)));
        Require(midpoint.PhysicalDamage == 5 && midpoint.ResolvedDamage == 7 && midpoint.MinimumDamageRoll is null,
            "Physical5 or critical lroundf(6.5) changed.");
        var wide = Resolve(Attacker() with { FinalMeleeDamage = 99999999, FinalCritical = 1, FinalCriticalDamagePercent = 300 },
            Target(), new((10000, 0), (10000, 0)));
        Require(wide.PhysicalDamage == 100000000 && wide.ResolvedDamage == 300000000,
            "Player float32 base or signed64 critical product changed.");

        // Native factor*B, then *100, then /10000 rounds this to54029.
        // Collapsing the expression to factor*damage/100 instead gives54030.
        var ordered = Resolve(Attacker() with { Level = 3, FinalMeleeDamage = 54308 },
            Target() with { Level = 3, ValidLevel = 3, FinalDefence = 1 },
            new((10000, 0), (10000, 0)));
        Require(ordered.PhysicalDamage == 54029 && ordered.ResolvedDamage == 54029,
            "Player physical multiplications were reassociated or widened from float32.");
        var exactFloor = Resolve(Attacker() with { FinalMeleeDamage = 4 }, Target(),
            new((10000, 0), (4, 2), (10000, 0)));
        Require(exactFloor.PhysicalDamage == 3 && exactFloor.MinimumDamageRoll == 2,
            "The exact physical4 boundary skipped its bounded floor draw.");

        var extension = Resolve(Attacker() with { FinalHitRatePercent = -50, HitRateExtension = 10 }, Target(),
            new((10000, 5999), (10000, 0)));
        Require(extension.Rates.HitThreshold == 6000 && extension.ResolvedDamage == 1000,
            "Negative final player hit rate or explicit signed extension was discarded.");
        var wrapped = Resolve(Attacker(), Target(), new((10000, 0)),
            CandidatePlayerMeleeParameters.V15Defaults with { BaseHitPercent = 400 });
        Require(wrapped.Rates.HitThreshold == 40000 && wrapped.Rates.SignedHitThreshold == -25536
            && wrapped.Outcome == CandidateOrdinaryMeleeOutcome.Miss,
            "Native signed-word hit threshold was saturated or interpreted unsigned.");

        VerifyRejections();
        return Task.CompletedTask;
    }

    private static void VerifyRejections()
    {
        foreach (var source in new[]
        {
            Attacker() with { Level = 0 }, Attacker() with { Level = 101 },
            Attacker() with { EquipmentWave = 1 }, Attacker() with { EquipmentWave = -1 }
        })
        {
            var random = new TraceRandom();
            Expect<InvalidOperationException>(() => Resolve(source, Target(), random));
            Require(random.Count == 0, "Unsupported inputs consumed random state.");
        }
        var unknownRandom = new TraceRandom();
        Expect<InvalidOperationException>(() => CandidatePlayerMeleeDamage.Resolve(Attacker(), Target(),
            CandidatePlayerMeleeBranch.Unknown, CandidatePlayerMeleeParameters.V15Defaults, unknownRandom));
        Require(unknownRandom.Count == 0, "Unknown entity/effect qualification consumed RNG.");
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker() with { FinalHitRatePercent = -51 }, Target(), new()));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target() with { FinalDodge = -1 }, new()));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target() with { FinalDefence = 100000 }, new()));
        Expect<ArgumentOutOfRangeException>(() => Resolve(Attacker(), Target(), new(),
            CandidatePlayerMeleeParameters.V15Defaults with { BaseHitPercent = float.NaN }));
        Expect<InvalidOperationException>(() => Resolve(Attacker(), Target(), new((10000, 10000))));
        Expect<InvalidOperationException>(() => Resolve(Attacker(), Target(), new((10000, -1))));
    }

    private static CandidatePlayerMeleeAttacker Attacker() => new(1, 1000, 0, 130, 0, 0, 0);
    private static CandidatePlayerMeleeTarget Target() => new(1, 1, 0, 0);
    private static CandidatePlayerMeleeDamageResult Resolve(CandidatePlayerMeleeAttacker source,
        CandidatePlayerMeleeTarget target, TraceRandom random, CandidatePlayerMeleeParameters? parameters = null) =>
        CandidatePlayerMeleeDamage.Resolve(source, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            parameters ?? CandidatePlayerMeleeParameters.V15Defaults, random);

    private sealed class TraceRandom(params (int Bound, int Value)[] draws) : ICandidateOrdinaryMeleeRandom
    {
        public int Count { get; private set; }
        public int Next(int exclusiveUpperBound)
        {
            if (Count >= draws.Length || draws[Count].Bound != exclusiveUpperBound)
                throw new InvalidOperationException("Unexpected RNG bound/order.");
            return draws[Count++].Value;
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
