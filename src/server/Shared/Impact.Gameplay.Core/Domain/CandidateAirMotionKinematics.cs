namespace Impact.Server.Domain;

public readonly record struct CandidateAirMotionSample(float Height, float Displacement,
    float RawVerticalVelocity, bool UpperClamped);

// Current Impact .58 14047C880: ordinary displacement is fmin(v0*t-17.5*t*t,16).
// A clipped height does not zero the separately retained vertical velocity.
// Supporting-surface landing remains an explicit local policy, not terrain Z.
public static class CandidateAirMotionKinematics
{
    public const float GravityMagnitude = 35;
    public const float MaximumUpwardDisplacement = 16;

    public static CandidateAirMotionSample SampleOrdinary(float origin, float support,
        float initialVelocity, double seconds)
    {
        if (!float.IsFinite(origin) || !float.IsFinite(support) || !float.IsFinite(initialVelocity)
            || !double.IsFinite(seconds) || seconds < 0)
            throw new ArgumentOutOfRangeException(nameof(seconds), "Ordinary air-motion sample is unqualified.");
        var raw = initialVelocity * seconds - GravityMagnitude * seconds * seconds / 2;
        var offset = Math.Min(raw, MaximumUpwardDisplacement);
        var velocity = initialVelocity - GravityMagnitude * seconds;
        var height = Math.Max(support, origin + offset);
        if (!double.IsFinite(raw) || !double.IsFinite(velocity) || !double.IsFinite(height)
            || Math.Abs(offset) > float.MaxValue || Math.Abs(velocity) > float.MaxValue || Math.Abs(height) > float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(seconds), "Ordinary air-motion sample overflowed.");
        return new((float)height, (float)offset, (float)velocity, raw > MaximumUpwardDisplacement);
    }

    public static double LandingSeconds(float origin, float support, float initialVelocity)
    {
        if (!float.IsFinite(origin) || !float.IsFinite(support) || !float.IsFinite(initialVelocity))
            throw new ArgumentOutOfRangeException(nameof(origin), "Ordinary landing frame is unqualified.");
        var rise = Math.Max(0, (double)origin - support);
        return (initialVelocity + Math.Sqrt((double)initialVelocity * initialVelocity + 2 * GravityMagnitude * rise))
            / GravityMagnitude;
    }
}
