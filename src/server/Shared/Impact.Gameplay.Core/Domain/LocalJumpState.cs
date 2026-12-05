namespace Impact.Server.Domain;

public readonly record struct JumpMotion(float RelativeHeight, float VelocityParameter,
    float ActivationParameter, ushort Mode);

// Local, supporting-surface policy, not a recovered official server algorithm.
// .58 0x14047B280/0x14047C880: mode4 has g=-35, v0=17.5*Field2.
// Only the first flight can consume one additional impulse, on ascent or descent.
// The session owns this state; neither reports nor requests contain an actor ID.
public sealed class LocalJumpState
{
    public const float GravityMagnitude = CandidateAirMotionKinematics.GravityMagnitude;
    public const float GroundParameter = 0.88f;
    public const float GroundVelocity = GravityMagnitude * GroundParameter / 2;
    public const float ReportHeightTolerance = 2;
    public static readonly TimeSpan MaximumReportAge = TimeSpan.FromMilliseconds(250);

    private TimeSpan lastTime;
    private bool hasTime;
    private bool hasReport;
    private float reportedHeight;
    private TimeSpan reportTime;
    private bool flying;
    private bool airJumpUsed;
    private TimeSpan flightStart;
    private TimeSpan landingAt;
    private float baseHeight;
    private float supportHeight;
    private float initialVelocity;

    public bool HasActiveFlight => flying;
    public bool AirJumpUsed => airJumpUsed;
    public void DiscardRelativeHeightReport() => hasReport = false;

    // C36684 is a one-use preflight report. A second fresh report cannot overwrite it.
    // Model Z minus sampled surface Z is signed (including water); finite reports
    // do not make a client-supplied height an authoritative world position.
    public bool ReportRelativeHeight(float height, TimeSpan now)
    {
        if (!float.IsFinite(height) || !AcceptTime(now))
            return false;
        AdvanceLanding(now);
        if (hasReport && now - reportTime <= MaximumReportAge)
            return false;
        reportedHeight = height;
        reportTime = now;
        hasReport = true;
        return true;
    }

    // Every action consumes its preflight, including rejected skills/fields/phase.
    // The caller must reply with the existing native failure when this returns false.
    public bool TryJump(ushort skillId, ushort field16, TimeSpan now, out JumpMotion motion)
    {
        motion = default;
        var hadReport = hasReport;
        hasReport = false;
        if (!AcceptTime(now))
            return false;
        AdvanceLanding(now);
        if (!hadReport || now - reportTime > MaximumReportAge || field16 != 0)
            return false;

        if (skillId == InitialPlayerAbilities.GroundJumpSkillId)
        {
            if (flying)
                return false;
            // C36684 is model Z minus terrain Z, so a roof can have nonzero height
            // while the client selects the grounded 62005 action. Water can report
            // a negative offset. Echo either signed origin without changing XY.
            supportHeight = reportedHeight;
            motion = new(reportedHeight, GroundParameter, GroundParameter, 4);
            BeginFlight(now, reportedHeight, GroundVelocity, false);
            return true;
        }

        if (skillId != InitialPlayerAbilities.AirJumpSkillId || !flying || airJumpUsed)
            return false;
        var elapsed = (float)(now - flightStart).TotalSeconds;
        var sample = CandidateAirMotionKinematics.SampleOrdinary(baseHeight, supportHeight, initialVelocity, elapsed);
        var velocity = sample.RawVerticalVelocity;
        var predictedHeight = sample.Height;
        if (elapsed <= 0 || reportedHeight <= supportHeight
            || Math.Abs(reportedHeight - predictedHeight) > ReportHeightTolerance)
            return false;

        // Explicit local policy: preserve upward momentum; descent gets a fresh ground impulse.
        // Mode4/height echo are observed; this impulse rule is not claimed as official.
        var boostedVelocity = GroundVelocity + Math.Max(velocity, 0);
        var parameter = 2 * boostedVelocity / GravityMagnitude;
        motion = new(reportedHeight, parameter, parameter, 4);
        BeginFlight(now, reportedHeight, boostedVelocity, true);
        return true;
    }

    private bool AcceptTime(TimeSpan now)
    {
        // Leave room for the bounded local flight; reject wall-clock reversal.
        if (now < TimeSpan.Zero || now > TimeSpan.MaxValue - TimeSpan.FromSeconds(5)
            || (hasTime && now < lastTime))
            return false;
        hasTime = true;
        lastTime = now;
        return true;
    }

    private void BeginFlight(TimeSpan now, float height, float velocity, bool usedAirJump)
    {
        flying = true;
        airJumpUsed = usedAirJump;
        flightStart = now;
        baseHeight = height;
        initialVelocity = velocity;
        // Return to the starting surface, not terrain zero. Its offset is not airtime.
        // No client landing ACK or authoritative roof collision is invented.
        var duration = CandidateAirMotionKinematics.LandingSeconds(height, supportHeight, velocity);
        landingAt = now + TimeSpan.FromSeconds(duration);
    }

    private void AdvanceLanding(TimeSpan now)
    {
        if (!flying || now < landingAt)
            return;
        flying = false;
        airJumpUsed = false;
        baseHeight = 0;
        supportHeight = 0;
        initialVelocity = 0;
    }
}
