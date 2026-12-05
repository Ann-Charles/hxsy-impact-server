namespace Impact.Server.Domain;

public sealed record CandidateOrbitSkillPattern(int Layers, int SamplesPerLayer, float FirstRadius,
    float RadiusPitch, float OrbRadius, int Turns, TimeSpan Lifetime, float VisualSpeed, float MaximumRange)
{
    public int OrbCount => checked(Layers * SamplesPerLayer);
    public double PeriodSeconds => Lifetime.TotalSeconds / Turns;
}

public readonly record struct CandidateOrbitSweep(int Lap, double FromSeconds, double ToSeconds);

public static class CandidateOrbitSkillGeometry
{
    private const double Tau = 2 * Math.PI;
    private const double Epsilon = 1e-9;

    public static void Validate(CandidateOrbitSkillPattern pattern)
    {
        if (pattern.Layers is < 1 or > 32 || pattern.SamplesPerLayer is < 1 or > 32 || pattern.OrbCount > 128
            || pattern.Turns is < 1 or > 64 || pattern.OrbCount * pattern.Turns > 4096
            || !float.IsFinite(pattern.FirstRadius) || pattern.FirstRadius <= 0
            || !float.IsFinite(pattern.RadiusPitch) || pattern.RadiusPitch <= 0
            || !float.IsFinite(pattern.OrbRadius) || pattern.OrbRadius <= 0
            || !float.IsFinite(pattern.VisualSpeed) || pattern.VisualSpeed <= 0
            || !float.IsFinite(pattern.MaximumRange) || pattern.MaximumRange <= 0
            || pattern.FirstRadius + (pattern.Layers - 1) * pattern.RadiusPitch + pattern.OrbRadius > pattern.MaximumRange
            || pattern.Lifetime <= TimeSpan.Zero || pattern.Lifetime.TotalSeconds > 3276.7)
            throw new InvalidDataException("orbit-skill-pattern-unqualified");
    }

    public static IEnumerable<CandidateOrbitSweep> Sweeps(CandidateOrbitSkillPattern pattern, double fromSeconds, double toSeconds)
    {
        Validate(pattern);
        if (!double.IsFinite(fromSeconds) || !double.IsFinite(toSeconds) || fromSeconds < 0
            || toSeconds < fromSeconds || toSeconds > pattern.Lifetime.TotalSeconds + Epsilon)
            throw new InvalidDataException("orbit-skill-clock-window-unqualified");
        var period = pattern.PeriodSeconds;
        var first = Math.Min(pattern.Turns - 1, (int)Math.Floor(fromSeconds / period));
        for (var lap = first; lap < pattern.Turns && lap * period <= toSeconds; lap++)
        {
            var from = Math.Max(fromSeconds, lap * period);
            var to = Math.Min(toSeconds, (lap + 1) * period);
            if (to > from) yield return new(lap, from, to);
        }
    }

    public static ScenePoint Position(CandidateOrbitSkillPattern pattern, ScenePoint center, ScenePoint direction, int orb, double seconds)
    {
        Validate(pattern); var (radius, start) = Orbit(pattern, center, direction, orb);
        if (!double.IsFinite(seconds) || seconds < 0 || seconds > pattern.Lifetime.TotalSeconds + Epsilon)
            throw new InvalidDataException("orbit-skill-position-time-unqualified");
        var angle = start + Tau * seconds / pattern.PeriodSeconds;
        return new(checked((float)(center.X + radius * Math.Cos(angle))), checked((float)(center.Y + radius * Math.Sin(angle))));
    }

    public static bool TryFirstContact(CandidateOrbitSkillPattern pattern, ScenePoint center, ScenePoint direction,
        int orb, ScenePoint target, float bodyRadius, CandidateOrbitSweep sweep, out double contactSeconds)
    {
        Validate(pattern); var (radius, start) = Orbit(pattern, center, direction, orb); contactSeconds = 0;
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y) || !float.IsFinite(bodyRadius) || bodyRadius < 0
            || sweep.Lap < 0 || sweep.Lap >= pattern.Turns || sweep.FromSeconds < sweep.Lap * pattern.PeriodSeconds - Epsilon
            || sweep.ToSeconds > (sweep.Lap + 1) * pattern.PeriodSeconds + Epsilon
            || sweep.FromSeconds > sweep.ToSeconds)
            throw new InvalidDataException("orbit-skill-contact-window-unqualified");
        var dx = target.X - (double)center.X; var dy = target.Y - (double)center.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy); var reach = pattern.OrbRadius + (double)bodyRadius;
        if (Math.Abs(radius - distance) > reach + Epsilon) return false;
        if (distance <= Epsilon || reach >= radius + distance)
        { contactSeconds = sweep.FromSeconds; return true; }
        var cosine = (radius * radius + distance * distance - reach * reach) / (2 * radius * distance);
        var half = Math.Acos(Math.Clamp(cosine, -1, 1));
        var alpha = Math.Atan2(dy, dx) - start;
        var from = Tau * sweep.FromSeconds / pattern.PeriodSeconds;
        var to = Tau * sweep.ToSeconds / pattern.PeriodSeconds;
        var cycle = Math.Ceiling((from - alpha - half) / Tau);
        var lower = alpha - half + cycle * Tau; var upper = alpha + half + cycle * Tau;
        var first = Math.Max(from, lower);
        if (first > to + Epsilon || first > upper + Epsilon) return false;
        contactSeconds = Math.Clamp(first * pattern.PeriodSeconds / Tau, sweep.FromSeconds, sweep.ToSeconds);
        return true;
    }

    private static (double Radius, double Start) Orbit(CandidateOrbitSkillPattern pattern, ScenePoint center, ScenePoint direction, int orb)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(direction.X) || !float.IsFinite(direction.Y)
            || direction.X == 0 && direction.Y == 0 || orb < 0 || orb >= pattern.OrbCount)
            throw new InvalidDataException("orbit-skill-exact-position-or-heading-unqualified");
        var layer = orb / pattern.SamplesPerLayer; var sample = orb % pattern.SamplesPerLayer;
        return (pattern.FirstRadius + layer * (double)pattern.RadiusPitch,
            Math.Atan2(direction.Y, direction.X) + Tau * sample / pattern.SamplesPerLayer);
    }
}
