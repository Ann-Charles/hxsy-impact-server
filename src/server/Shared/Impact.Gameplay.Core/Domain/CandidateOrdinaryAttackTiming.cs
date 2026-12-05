namespace Impact.Server.Domain;

// Business policy from the V15 ZoneServer sample, not a confirmed Impact formula.
// P915 = 100 in S_Parameter; ordinary DemandParam uses (level^2 + 30) / 20,
// capped at 280. An unknown high-level C_Level divisor stays unknown.
public sealed record CandidateOrdinaryAttackTimingParameters(
    float AwakeningLevelThreshold, short? AwakenDemandDivisor)
{
    public static CandidateOrdinaryAttackTimingParameters V15OrdinaryDefaults { get; } = new(100, null);

    public string Interpretation =>
        "V15 candidate: P915=100; RecoverRate/DemandParam 0x986F90/0x982CF0. Current high-level demand divisor is unmapped.";
}

public sealed record CandidateOrdinaryAttackInterval(
    float Demand, float RecoverRatePercent, float ClampedEffectPercent,
    int RoundedIntervalTenths, short SignedIntervalTenths)
{
    // CombatAttack 0xA80532 uses the signed low word of the int32 attribute.
    // Preserve that narrowing; do not silently saturate a negative result.
    public bool CanSchedulePositiveInterval => SignedIntervalTenths > 0;

    public TimeSpan Interval => CanSchedulePositiveInterval
        ? TimeSpan.FromMilliseconds(SignedIntervalTenths * 100)
        : throw new InvalidOperationException("The candidate interval has no positive signed deadline.");
}

public enum CandidateMotionTimeQuantization
{
    // The current cache stores float seconds; the V15 event uses int tenths.
    // This conversion is a local adaptation, not a recovered V15 KFM reader.
    TruncateCurrentSecondsToV15Tenths
}

public sealed record CandidateOrdinaryAttackSliceTiming(
    int Index, MotionTextKeyDefinition SourceKey, int QuantizedSourceTenths,
    int DelayTenths, TimeSpan Deadline);

public sealed record CandidateOrdinaryAttackSlices(
    MotionTimelineDefinition Timeline, CandidateMotionTimeQuantization Quantization,
    float SourceEndSeconds, int QuantizedEndTenths, int BudgetTenths, float TimeScale,
    IReadOnlyList<CandidateOrdinaryAttackSliceTiming> Slices)
{
    public string Interpretation =>
        "Current model/action keys; local seconds-to-tenths truncation; V15 0x56A160 scale candidate. Equal-time cuts are preserved for the current callbacks and require one cut per dispatch.";
}

public static class CandidateOrdinaryAttackTiming
{
    // finalRecover is the final, clamped Recover attribute, not an unchecked
    // raw C_Biology column. Its effect/attribute conversions belong to callers.
    public static CandidateOrdinaryAttackInterval CalculateInterval(
        ushort rawInterval, int finalRecover, byte level, float attackSpeedEffectPercent,
        CandidateOrdinaryAttackTimingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (level == 0)
            throw new ArgumentOutOfRangeException(nameof(level), "A positive ordinary level is required.");
        if (finalRecover is < 0 or > 99999)
            throw new ArgumentOutOfRangeException(nameof(finalRecover), "Final Recover must be in the native attribute range.");
        if (!float.IsFinite(attackSpeedEffectPercent))
            throw new ArgumentOutOfRangeException(nameof(attackSpeedEffectPercent));
        if (!float.IsFinite(parameters.AwakeningLevelThreshold)
            || parameters.AwakeningLevelThreshold is < 1 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(parameters), "The candidate awakening threshold must be finite and positive.");

        // cvttss2si converts P915 before comparison. Every arithmetic step below
        // is float32, matching the separate mulss/addss/divss instructions.
        float floatLevel = level;
        float square = floatLevel * floatLevel;
        float numerator = square + 30f;
        float demand;
        bool isHighLevel = level > (int)parameters.AwakeningLevelThreshold;
        if (isHighLevel && parameters.AwakenDemandDivisor is null)
            throw new InvalidOperationException("The high-level demand divisor has not been mapped.");
        if (isHighLevel && parameters.AwakenDemandDivisor is > 0)
        {
            demand = MathF.Max(0f, numerator / parameters.AwakenDemandDivisor.Value);
        }
        else
        {
            demand = MathF.Min(280f, MathF.Max(0f, numerator / 20f));
        }

        float recoverRatio = (float)finalRecover / demand;
        float recoverRate = MathF.Min(50f, MathF.Max(0f, recoverRatio));
        float effect = Math.Clamp(attackSpeedEffectPercent, -50f, 9999f);
        float afterRecover = 100f - recoverRate;
        float afterEffect = afterRecover - effect;
        float multiplier = afterEffect / 100f;
        float correctedInterval = (float)rawInterval * multiplier;
        // __lroundf rounds midpoint values away from zero, unlike MathF.Round's
        // default. The native formula applies its minimum after rounding.
        int rounded = (int)MathF.Round(correctedInterval, MidpointRounding.AwayFromZero);
        int tenths = Math.Max(5, rounded);
        return new(demand, recoverRate, effect, tenths, unchecked((short)tenths));
    }

    public static CandidateOrdinaryAttackSlices CreateSlices(
        CandidateOrdinaryAttackInterval interval, MotionTimelineDefinition timeline,
        TimeSpan attackStartedAt, CandidateMotionTimeQuantization quantization)
    {
        ArgumentNullException.ThrowIfNull(interval);
        ArgumentNullException.ThrowIfNull(timeline);
        if (!interval.CanSchedulePositiveInterval)
            throw new InvalidOperationException("A positive signed interval is required for slice deadlines.");
        if (attackStartedAt < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(attackStartedAt));
        if (quantization != CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths)
            throw new ArgumentOutOfRangeException(nameof(quantization));
        if (string.IsNullOrWhiteSpace(timeline.ModelKey) || timeline.ActionId <= 0
            || timeline.Keys is null || timeline.DeclaredKeyCount != timeline.Keys.Count)
            throw new ArgumentException("The current timeline identity or declared key count is invalid.", nameof(timeline));

        float previousHit = -1f;
        MotionTextKeyDefinition? end = null;
        var hits = new List<MotionTextKeyDefinition>();
        foreach (var key in timeline.Keys)
        {
            if (key is null || !float.IsFinite(key.TimeSeconds) || key.TimeSeconds < 0)
                throw new ArgumentException("Current text keys must have finite, nonnegative times.", nameof(timeline));
            if (key.Name == "end")
            {
                if (end is not null)
                    throw new ArgumentException("Multiple end keys do not define one supported ordinary timeline.", nameof(timeline));
                end = key;
            }
            else if (key.Name is "hit" or "hit_l" or "hit_r" or "fhit")
            {
                if (key.TimeSeconds < previousHit)
                    throw new ArgumentException("Supported ordinary hit keys must have nondecreasing times.", nameof(timeline));
                previousHit = key.TimeSeconds;
                hits.Add(key);
            }
        }
        if (end is null || hits.Count == 0)
            throw new ArgumentException("A supported current hit and end key are both required; there is no fallback.", nameof(timeline));
        if (hits.Any(key => key.TimeSeconds > end.TimeSeconds))
            throw new ArgumentException("A current hit occurs after the end key.", nameof(timeline));

        int endTenths = Quantize(end.TimeSeconds);
        if (endTenths == 0)
            throw new ArgumentException("The end key has no positive duration after the explicit quantization.", nameof(timeline));
        int budget = Math.Max(5, interval.SignedIntervalTenths - 4);
        float scale = budget < endTenths ? (float)budget / endTenths : 1f;
        var slices = new List<CandidateOrdinaryAttackSliceTiming>(hits.Count);
        foreach (var key in hits)
        {
            int sourceTenths = Quantize(key.TimeSeconds);
            float scaled = (float)sourceTenths * scale;
            int delayTenths = (int)scaled;
            var delay = TimeSpan.FromTicks((long)delayTenths * TimeSpan.TicksPerMillisecond * 100);
            // Equal times remain separate immutable cuts. An executor must not
            // turn this list into a catch-up loop that applies all overdue HP.
            slices.Add(new(slices.Count, key, sourceTenths, delayTenths, attackStartedAt + delay));
        }
        return new(timeline, quantization, end.TimeSeconds, endTenths, budget, scale, slices.AsReadOnly());
    }

    private static int Quantize(float seconds)
    {
        float tenths = seconds * 10f;
        if (!float.IsFinite(tenths) || tenths >= 2147483648f)
            throw new ArgumentOutOfRangeException(nameof(seconds), "The current time does not fit the candidate signed-int time unit.");
        return (int)tenths;
    }
}
