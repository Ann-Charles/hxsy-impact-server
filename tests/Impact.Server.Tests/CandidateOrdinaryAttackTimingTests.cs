using Impact.Server.Domain;

internal static class CandidateOrdinaryAttackTimingTests
{
    public static Task Run()
    {
        VerifyCanonicalCandidateIntervals();
        VerifyNativeOrderAndRounding();
        VerifyDemandAndNarrowing();
        VerifyCurrentKeySlices();
        VerifyIndependentPresentationKeys();
        VerifyEqualTimeCuts();
        VerifyInvalidTimelines();
        VerifyRejectedUnknownInputs();
        return Task.CompletedTask;
    }

    private static void VerifyCanonicalCandidateIntervals()
    {
        var rabbit = Calculate(35, 20, 3);
        Require(rabbit.Demand == 1.95f && Near(rabbit.RecoverRatePercent, 10.25641f)
            && rabbit.RoundedIntervalTenths == 31 && rabbit.SignedIntervalTenths == 31
            && rabbit.Interval == TimeSpan.FromMilliseconds(3100),
            "The ordinary rabbit candidate used raw35 as a deadline or miscomputed RecoverRate.");
        var leader = Calculate(20, 20, 3);
        Require(leader.RoundedIntervalTenths == 18 && leader.Interval == TimeSpan.FromMilliseconds(1800),
            "The ordinary leader candidate did not apply final Recover.");
        var elite = Calculate(20, 1528, 20);
        Require(elite.Demand == 21.5f && elite.RecoverRatePercent == 50f
            && elite.SignedIntervalTenths == 10,
            "RecoverRate exceeded the native 50-percent cap.");
        Require(Calculate(0, 0, 3).SignedIntervalTenths == 5
            && Calculate(2, 0, 3).SignedIntervalTenths == 5,
            "An empty/short raw interval bypassed the formula's final five-tenths floor.");
    }

    private static void VerifyNativeOrderAndRounding()
    {
        var midpoint = Calculate(11, 0, 3, -50);
        Require(midpoint.RoundedIntervalTenths == 17,
            "Native lroundf midpoint rounding became round-to-even.");
        Require(Calculate(20, 0, 3, -9999).ClampedEffectPercent == -50
            && Calculate(20, 0, 3, -9999).RoundedIntervalTenths == 30,
            "The negative attack-speed effect did not stop at -50.");
        Require(Calculate(20, 0, 3, 10000).ClampedEffectPercent == 9999
            && Calculate(20, 0, 3, 10000).RoundedIntervalTenths == 5,
            "The positive effect cap or post-rounding interval floor changed.");

        // Independent float32 probe: division before multiplication gives
        // 56268.496 (round 56268); multiplication before division gives 56268.5.
        var order = Calculate(56022, 0, 3, -.44f);
        Require(order.RoundedIntervalTenths == 56268,
            "AttackSpeed changed its native divss-before-mulss order.");
    }

    private static void VerifyDemandAndNarrowing()
    {
        var threshold = Calculate(100, 140, 100);
        Require(threshold.Demand == 280 && threshold.RecoverRatePercent == .5f,
            "The ordinary demand cap or inclusive awakening threshold changed.");
        var awake = CandidateOrdinaryAttackTiming.CalculateInterval(100, 140, 101, 0,
            new(100, 40));
        Require(awake.Demand == 255.775f && Near(awake.RecoverRatePercent, .54735625f),
            "An explicitly supplied high-level divisor was ignored or the ordinary cap was applied to it.");
        foreach (short knownDivisor in new short[] { 0, -1 })
        {
            var knownFallback = CandidateOrdinaryAttackTiming.CalculateInterval(100, 140, 101, 0,
                new(100, knownDivisor));
            Require(knownFallback.Demand == 280 && knownFallback.RecoverRatePercent == .5f,
                "A known nonpositive signed divisor failed to take the native ordinary-demand fallback.");
        }

        var wrapped = Calculate(ushort.MaxValue, 0, 3);
        Require(wrapped.RoundedIntervalTenths == ushort.MaxValue
            && wrapped.SignedIntervalTenths == -1 && !wrapped.CanSchedulePositiveInterval,
            "The signed low-word consumer was replaced with saturation or an unsigned deadline.");
        Expect<InvalidOperationException>(() => _ = wrapped.Interval);
    }

    private static void VerifyRejectedUnknownInputs()
    {
        Expect<InvalidOperationException>(() => Calculate(35, 20, 101));
        Expect<ArgumentOutOfRangeException>(() => Calculate(35, 20, 0));
        Expect<ArgumentOutOfRangeException>(() => Calculate(35, -1, 3));
        Expect<ArgumentOutOfRangeException>(() => Calculate(35, 100000, 3));
        foreach (var effect in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Expect<ArgumentOutOfRangeException>(() => Calculate(35, 20, 3, effect));
        Expect<ArgumentOutOfRangeException>(() =>
            CandidateOrdinaryAttackTiming.CalculateInterval(35, 20, 3, 0, new(float.NaN, null)));
    }

    private static void VerifyCurrentKeySlices()
    {
        // Same times as the current m002/1020 cache, represented as a synthetic
        // timeline. Runtime definitions remain in the canonical catalog.
        var timeline = Timeline((.445667f, "hit"), (1.166668f, "end"));
        var start = TimeSpan.FromSeconds(10);
        var slices = Slices(Calculate(35, 20, 3), timeline, start);
        Require(slices.Timeline == timeline && slices.QuantizedEndTenths == 11
            && slices.BudgetTenths == 27 && slices.TimeScale == 1
            && slices.Slices is [{ QuantizedSourceTenths: 4, DelayTenths: 4 }]
            && slices.Slices[0].Deadline == TimeSpan.FromMilliseconds(10400),
            "Current float seconds became a raw attack deadline or acquired an invented hit/end key.");

        var fast = Slices(Calculate(5, 0, 3), timeline, start);
        Require(fast.BudgetTenths == 5 && Near(fast.TimeScale, 5f / 11f)
            && fast.Slices[0].DelayTenths == 1
            && fast.Slices[0].Deadline == TimeSpan.FromMilliseconds(10100),
            "The V15 budget/ratio/truncation order did not shorten the current candidate hit.");
        var exactBudget = Slices(Calculate(15, 0, 3), timeline, start);
        Require(exactBudget.BudgetTenths == 11 && exactBudget.TimeScale == 1,
            "Equal end/budget unexpectedly rescaled a current hit.");
    }

    private static void VerifyEqualTimeCuts()
    {
        var sourceEqual = Slices(Calculate(20, 0, 3),
            Timeline((.4f, "hit_l"), (.4f, "hit_r"), (.8f, "fhit"), (1f, "end")));
        Require(sourceEqual.Slices.Count == 3 && sourceEqual.Slices[0].DelayTenths == 4
            && sourceEqual.Slices[1].DelayTenths == 4 && sourceEqual.Slices[2].DelayTenths == 8
            && sourceEqual.Slices[0].SourceKey.Name == "hit_l" && sourceEqual.Slices[1].SourceKey.Name == "hit_r"
            && sourceEqual.Slices.Select(slice => slice.Index).SequenceEqual(new[] { 0, 1, 2 }),
            "Current equal-time callbacks were merged, deduplicated or reordered.");
        var quantizedEqual = Slices(Calculate(5, 0, 3),
            Timeline((.41f, "hit_l"), (.49f, "hit_r"), (2f, "end")));
        Require(quantizedEqual.Slices.Count == 2
            && quantizedEqual.Slices.All(slice => slice.QuantizedSourceTenths == 4 && slice.DelayTenths == 1)
            && quantizedEqual.Slices[0].Deadline == quantizedEqual.Slices[1].Deadline,
            "Local quantization discarded distinct cuts that share a deadline.");
    }

    private static void VerifyIndependentPresentationKeys()
    {
        // Current m035/1020 keeps bow after end in source order although its
        // time is earlier. Only selected ordinary hits constrain our cut order.
        var source = Timeline((0f, "start"), (.000001f, "e1"), (.015867f, "s1"),
            (.172266f, "m1"), (.303733f, "m2"), (.439733f, "hit"),
            (1.133331f, "end"), (.423866f, "bow"));
        var candidate = Slices(Calculate(35, 20, 3), source);
        Require(candidate.Timeline == source && candidate.Timeline.Keys.Count == 8
            && candidate.Timeline.Keys[^1].Name == "bow"
            && candidate.Slices is [{ QuantizedSourceTenths: 4, DelayTenths: 4 }],
            "An unrelated presentation key changed hit eligibility or the retained current source array.");

        var endBeforeHit = Slices(Calculate(20, 0, 3), Timeline((1f, "end"), (.4f, "hit")));
        Require(endBeforeHit.Slices.Count == 1 && endBeforeHit.Slices[0].DelayTenths == 4,
            "End's source-row order was confused with its actual key time.");
    }

    private static void VerifyInvalidTimelines()
    {
        foreach (var timeline in new[]
        {
            Timeline((1f, "end")), Timeline((.4f, "hit")),
            Timeline((.4f, "hit"), (.3f, "end")),
            Timeline((.3f, "end"), (.4f, "hit")),
            Timeline((.6f, "hit_l"), (.4f, "hit_r"), (1f, "end")),
            Timeline((.4f, "hit"), (.8f, "end"), (1f, "end")),
            Timeline((float.NaN, "hit"), (1f, "end")),
            Timeline((-.1f, "hit"), (1f, "end")),
            Timeline((0f, "hit"), (.05f, "end")),
            Timeline((float.MaxValue, "hit"), (float.MaxValue, "end")),
            Timeline((.4f, "hit"), (1f, "end")) with { DeclaredKeyCount = 3 }
        })
            Expect<ArgumentException>(() => Slices(Calculate(20, 0, 3), timeline));
        Expect<InvalidOperationException>(() => Slices(Calculate(ushort.MaxValue, 0, 3),
            Timeline((.4f, "hit"), (1f, "end"))));
        Expect<ArgumentOutOfRangeException>(() => Slices(Calculate(20, 0, 3),
            Timeline((.4f, "hit"), (1f, "end")), TimeSpan.FromSeconds(-1)));
    }

    private static CandidateOrdinaryAttackSlices Slices(CandidateOrdinaryAttackInterval interval,
        MotionTimelineDefinition timeline, TimeSpan start = default)
        => CandidateOrdinaryAttackTiming.CreateSlices(interval, timeline, start,
            CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);

    private static MotionTimelineDefinition Timeline(params (float Time, string Name)[] keys)
        => new("synthetic-model", 1020, keys.Length, "synthetic-animation", "synthetic-info", 1,
            Array.Empty<string>(), keys.Select((key, index) => new MotionTextKeyDefinition(key.Time, key.Name,
                $"synthetic-key-{index}", index + 2, Array.Empty<string>())).ToArray(),
            "synthetic-source", "V.synthetic", 1, "synthetic-sha", "synthetic-resource");

    private static CandidateOrdinaryAttackInterval Calculate(ushort raw, int recover, byte level, float effect = 0)
        => CandidateOrdinaryAttackTiming.CalculateInterval(raw, recover, level, effect,
            CandidateOrdinaryAttackTimingParameters.V15OrdinaryDefaults);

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
}
