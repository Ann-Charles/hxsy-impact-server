using Impact.Server.Domain;

internal static class CandidateBiologyAttributeCalculatorTests
{
    private const CandidateBiologyAttributeBranch Ordinary =
        CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects;

    public static Task Run()
    {
        VerifyMappedOrdinaryInputs();
        VerifyNativeFloat32AndCaps();
        VerifyTemplateDefaultsAndPercentRounding();
        VerifyLevelAndUnsupportedBranches();
        return Task.CompletedTask;
    }

    private static void VerifyMappedOrdinaryInputs()
    {
        var rabbit = Source();
        var result = Calculate(rabbit, 3);
        Require(result.FinalAttack == 11 && result.FinalCritical == 20 && result.FinalRecover == 20
            && result.FinalDefence == 146 && result.FinalCriticalDamagePercent == 130
            && result.FinalHitRatePercent == 0 && result.Level == 3
            && ReferenceEquals(result.Source, rabbit),
            "The mapped rabbit inputs lost defaults, final attributes, level or source provenance.");
        var elite = rabbit with
        {
            BiologyClientId = 48365,
            AttackBaseRaw = 1813,
            CriticalRaw = 1528,
            RecoverRaw = 1528,
            DefenceBaseRaw = 11456,
            CriticalDamageRaw = 50,
            HitRaw = 100
        };
        var eliteResult = Calculate(elite);
        Require(eliteResult.FinalAttack == 1813 && eliteResult.FinalCritical == 1528
            && eliteResult.FinalRecover == 1528 && eliteResult.FinalDefence == 11456
            && eliteResult.FinalCriticalDamagePercent == 50 && eliteResult.FinalHitRatePercent == 75,
            "The current elite fixture acquired an invented minimum100 critical getter or missed the hit75 cap.");
        var wave = Calculate(rabbit with { WaveRaw = 123, WaveWasEmpty = false });
        Require(wave.FinalAttack == result.FinalAttack && wave.Source.WaveRaw == 123,
            "Attribute calculation changed or consumed the independent damage-wave input.");
    }

    private static void VerifyNativeFloat32AndCaps()
    {
        var large = Calculate(Source() with { AttackBaseRaw = 16777217 });
        Require(large.FinalAttack == 16777216,
            "The signed base was treated as an exact integer or calculated with float64.");
        var multiplyAndDivide = Calculate(Source() with { AttackBaseRaw = 8589973 });
        Require(multiplyAndDivide.FinalAttack == 8589974,
            "The empty-effect multiply1000/divide1000 stages were cancelled as an identity operation.");
        var caps = Calculate(Source() with
        {
            AttackBaseRaw = 100000001,
            CriticalRaw = 100000,
            RecoverRaw = 123456789,
            DefenceBaseRaw = 999999,
            CriticalDamageRaw = ushort.MaxValue,
            HitRaw = ushort.MaxValue
        });
        Require(caps.FinalAttack == 99999999 && caps.FinalCritical == 99999
            && caps.FinalRecover == 99999 && caps.FinalDefence == 99999
            && caps.FinalCriticalDamagePercent == 300 && caps.FinalHitRatePercent == 75,
            "Final caps changed or were applied before the native float and rounding stages.");
        var zero = Calculate(Source() with
        {
            AttackBaseRaw = 0,
            CriticalRaw = 0,
            RecoverRaw = 0,
            DefenceBaseRaw = 0
        });
        Require(zero.FinalAttack == 0 && zero.FinalCritical == 0
            && zero.FinalRecover == 0 && zero.FinalDefence == 0,
            "An explicit zero base manufactured a positive final attribute.");
        foreach (uint raw in new[] { (uint)int.MaxValue, 2147483648u, uint.MaxValue })
            Expect<ArgumentOutOfRangeException>(() => Calculate(Source() with { AttackBaseRaw = raw }));
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source() with { CriticalRaw = uint.MaxValue }));
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source() with { RecoverRaw = uint.MaxValue }));
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source() with { DefenceBaseRaw = uint.MaxValue }));
    }

    private static void VerifyTemplateDefaultsAndPercentRounding()
    {
        var empty = Calculate(Source() with { CriticalDamageWasEmpty = true, HitWasEmpty = true });
        var explicitZero = Calculate(Source() with { CriticalDamageWasEmpty = false, HitWasEmpty = false });
        Require(empty.FinalCriticalDamagePercent == 130 && explicitZero.FinalCriticalDamagePercent == 130
            && empty.FinalHitRatePercent == 0 && explicitZero.FinalHitRatePercent == 0,
            "Template defaults incorrectly depended on the original token's emptiness.");
        var halves = Calculate(Source(), parameters: new(132.5f, 2.5f));
        Require(halves.FinalCriticalDamagePercent == 133 && halves.FinalHitRatePercent == 3,
            "Native lroundf half-away-from-zero percent rounding changed.");
        var negative = Calculate(Source(), parameters: new(-2.5f, -2.5f));
        Require(negative.FinalCriticalDamagePercent == 0 && negative.FinalHitRatePercent == 0,
            "Negative finite candidate defaults bypassed the final zero clamp.");
        var explicitValues = Calculate(Source() with { CriticalDamageRaw = 50, HitRaw = 10 },
            parameters: new(250, 70));
        Require(explicitValues.FinalCriticalDamagePercent == 50 && explicitValues.FinalHitRatePercent == 10,
            "A nonzero parsed word was replaced by a parameter default.");
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source(), parameters: new(float.NaN, 0)));
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source(), parameters: new(130, float.PositiveInfinity)));
        Expect<ArgumentOutOfRangeException>(() => Calculate(Source(), parameters: new(float.MaxValue, 0)));
    }

    private static void VerifyLevelAndUnsupportedBranches()
    {
        var first = Calculate(Source(), 1);
        var last = Calculate(Source(), 100);
        Require(first.FinalAttack == last.FinalAttack && first.FinalCritical == last.FinalCritical
            && first.FinalRecover == last.FinalRecover && first.FinalDefence == last.FinalDefence,
            "Template bases were scaled by an invented level-growth table.");
        foreach (ushort level in new ushort[] { 0, 101, ushort.MaxValue })
            Expect<InvalidOperationException>(() => Calculate(Source(), level));
        foreach (uint id in new uint[] { 0, 63499, 63500 })
            Expect<InvalidOperationException>(() => Calculate(Source() with { BiologyClientId = id }));
        Expect<InvalidOperationException>(() => CandidateBiologyAttributeCalculator.Calculate(Source(), 1,
            CandidateBiologyAttributeBranch.Unknown, CandidateBiologyAttributeParameters.V15Defaults));
        Expect<ArgumentNullException>(() => CandidateBiologyAttributeCalculator.Calculate(null!, 1,
            Ordinary, CandidateBiologyAttributeParameters.V15Defaults));
        Expect<ArgumentNullException>(() => CandidateBiologyAttributeCalculator.Calculate(Source(), 1,
            Ordinary, null!));
    }

    private static CandidateBiologyCombatDefinition Source() => new(40323, 35, false,
        11, false, 146, false, "40323", 1, "C_Biology.ini", "V.11",
        "source-hash", "resource-hash", ["Opaque provenance; never parsed by the calculator"],
        20, false, 20, false, 0, false, 0, false, 0, true);

    private static CandidateBiologyAttributes Calculate(CandidateBiologyCombatDefinition source,
        ushort level = 1, CandidateBiologyAttributeParameters? parameters = null)
        => CandidateBiologyAttributeCalculator.Calculate(source, level, Ordinary,
            parameters ?? CandidateBiologyAttributeParameters.V15Defaults);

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
}
