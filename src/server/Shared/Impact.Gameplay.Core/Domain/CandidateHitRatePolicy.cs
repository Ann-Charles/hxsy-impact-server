namespace Impact.Server.Domain;

// Current2103 selector1 descriptions raise the hit ceiling. The existing75
// baseline and additive signed points are explicit local combat policies.
// This numerical domain is an implementation bound, not an official stat cap.
public static class CandidateHitRatePolicy
{
    public const string CapExtraChannel = "combat.hit-cap-extra";
    public const int MaximumFinalHitRate = short.MaxValue;

    public static float Compose(float uncapped, double capExtra)
    {
        if (!float.IsFinite(uncapped) || uncapped != MathF.Truncate(uncapped)
            || !double.IsFinite(capExtra) || capExtra != Math.Truncate(capExtra)
            || capExtra is < short.MinValue or > short.MaxValue)
            throw new InvalidDataException("hit-rate-or-cap-addition-unqualified");
        var cap = Math.Max(0d, 75d + capExtra);
        if (cap > MaximumFinalHitRate) throw new InvalidDataException("hit-rate-cap-addition-overflow");
        return Math.Clamp(uncapped, 0f, (float)cap);
    }

    internal static int Threshold(float percent)
    {
        if (!float.IsFinite(percent)) throw new InvalidDataException("hit-rate-threshold-nonfinite");
        var threshold = CombatDamageMath.Round(MathF.Max(5f, percent) * 100f);
        // Preserve the old diagnostic threshold within its signed-WORD range.
        // Above that range, the rate already guarantees random[0,10000);
        // retain that probability instead of wrapping it to a negative WORD.
        return threshold > short.MaxValue ? 10000 : threshold;
    }
}
