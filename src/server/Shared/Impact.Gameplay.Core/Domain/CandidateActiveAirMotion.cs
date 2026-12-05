namespace Impact.Server.Domain;

// Current .58 physical consumers, with a local supporting-surface landing estimate.
// This does not supply authoritative terrain Z or an invented landing ACK.
public sealed record CandidateActiveAirMotion(float HeightOrigin, float SupportHeight,
    float Parameter, ushort Mode, TimeSpan StartedAt, TimeSpan Until)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
    public bool TrackOnly { get; init; }
    public float ActivationParameter { get; init; } = Parameter;
    public SceneAirSupportFrame? SupportFrame { get; init; }
    public ScenePlayerTraceCapture? TraceCapture { get; init; }

    // V15 RemoveFloat definition+22 bit2; Impact raw field9 remains a candidate.
    public static bool IsFlightEffect(CurrentCombatEffectDefinition definition) => (definition.Flags & 0x20000) != 0;

    public static CandidateActiveAirMotion Begin(float height, float support, float parameter,
        ushort mode, TimeSpan now)
    {
        if (!float.IsFinite(height) || !float.IsFinite(support) || !float.IsFinite(parameter)
            || parameter <= 0 || parameter > 600 || mode is not (4 or 8))
            throw new ArgumentOutOfRangeException(nameof(parameter), "Active air-motion inputs are unqualified.");
        double duration;
        var rise = Math.Max(0d, (double)height - support);
        if (mode == 8)
        {
            var velocity = 35d * parameter * .005;
            var transition = (velocity + 5) / (35 * .8);
            var atTransition = rise + velocity * .8 * transition - 17.5 * Math.Pow(.8 * transition, 2);
            duration = transition + Math.Max(0, atTransition) / 5;
        }
        else
        {
            var velocity = 17.5d * parameter;
            duration = CandidateAirMotionKinematics.LandingSeconds(height, support, (float)velocity);
        }
        return new(height, support, parameter, mode, now, now + TimeSpan.FromSeconds(duration));
    }

    public float HeightAt(TimeSpan now)
    {
        var seconds = Math.Max(0, (now - StartedAt).TotalSeconds);
        double offset;
        if (Mode == 6) offset = -35 * seconds - 17.5 * seconds * seconds;
        else if (Mode == 8)
        {
            var velocity = 35d * Parameter * .005;
            var transition = (velocity + 5) / (35 * .8);
            var scaled = Math.Min(seconds, transition) * .8;
            offset = velocity * scaled - 17.5 * scaled * scaled - Math.Max(0, seconds - transition) * 5;
        }
        else return CandidateAirMotionKinematics.SampleOrdinary(HeightOrigin, SupportHeight,
            17.5f * Parameter, seconds).Height;
        return (float)Math.Max(SupportHeight, HeightOrigin + offset);
    }

    public JumpMotion MotionAt(TimeSpan now)
    {
        var height = HeightAt(now);
        if (now >= Until) return new(height, 0, 0, 0);
        if (Mode == 6) return new(height, 0, -1, 6);
        var seconds = (float)Math.Max(0, (now - StartedAt).TotalSeconds);
        var parameter = Mode == 8 ? Math.Max(-5f / .175f, Parameter - seconds * 160)
            : Parameter - seconds * 2;
        return new(height, parameter, ActivationParameter, Mode);
    }

    // Explicit local trace policy: relative to the same stationary support
    // frame. Positive activation starts mode4 with exactly zero initial speed;
    // no world-Z, synthetic impulse or skill-ID exception is introduced.
    public static CandidateActiveAirMotion BeginRelativeFreeFall(float height, SceneAirSupportFrame frame,
        float positiveActivation, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!float.IsFinite(height) || height <= 0 || !float.IsFinite(positiveActivation)
            || positiveActivation <= 0 || positiveActivation > 600 || now < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(height), "Relative trace frame or activation is unqualified.");
        var duration = CandidateAirMotionKinematics.LandingSeconds(height, 0, 0);
        return new(height, 0, 0, 4, now, now + TimeSpan.FromSeconds(duration))
            { ActivationParameter = positiveActivation, SupportFrame = frame };
    }

    public CandidateActiveAirMotion Dive(TimeSpan now)
    {
        var height = HeightAt(now);
        var rise = Math.Max(0d, (double)height - SupportHeight);
        var duration = (-35 + Math.Sqrt(35 * 35 + 70 * rise)) / 35;
        return new(height, SupportHeight, 0, 6, now, now + TimeSpan.FromSeconds(duration));
    }
}
