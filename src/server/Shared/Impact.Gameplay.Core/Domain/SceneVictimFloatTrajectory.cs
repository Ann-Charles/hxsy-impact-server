namespace Impact.Server.Domain;

// This frame is an explicit local qualification policy. Identical map IDs or
// nearby XY are insufficient; it supplies no absolute world or terrain Z.
public sealed record SceneAirSupportFrame(SceneInstanceKey Scene, ScenePoint Anchor,
    CombatEffectEntity GroundedOwner, long GroundedGeneration)
{
    public const string Policy = "local-same-stationary-ground-anchor-relative/v1";
}

public readonly record struct SceneVictimFloatSample(float RelativeHeight, float VerticalVelocity, JumpMotion Motion);

// Immutable source of both victim physics and trace samples. Native control
// deadline, supporting-surface landing estimate and display lifetime differ.
public sealed record SceneVictimFloatTrajectory(CombatEffectEntity Owner, CombatEffectEntity Source,
    long Generation, TimeSpan StartedAt, TimeSpan ControlUntil, TimeSpan LandingAt,
    ScenePoint Anchor, long MovementSequence, float HeightOrigin, float InitialParameter,
    float ActivationParameter, SceneAirSupportFrame? SupportFrame, string? FrameIssue)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
    public int SourceSlot { get; init; }
    public long WorldEventSequence { get; init; }
    public TimeSpan Until => ControlUntil < LandingAt ? ControlUntil : LandingAt;
    public JumpMotion InitialMotion => new(HeightOrigin, InitialParameter, ActivationParameter, 0);

    public bool TrySample(TimeSpan now, out SceneVictimFloatSample sample)
    {
        sample = default;
        if (Generation <= 0 || now < StartedAt || now >= Until || !float.IsFinite(ActivationParameter)
            || ActivationParameter <= 0 || !float.IsFinite(InitialParameter) || InitialParameter <= 0) return false;
        try
        {
            var value = CandidateAirMotionKinematics.SampleOrdinary(HeightOrigin, 0,
                17.5f * InitialParameter, (now - StartedAt).TotalSeconds);
            sample = new(value.Height, value.RawVerticalVelocity,
                new(value.Height, value.RawVerticalVelocity / 17.5f, ActivationParameter, 0));
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    public bool TryProject(TimeSpan now, out JumpMotion motion, out string? reason)
    {
        motion = default;
        if (!TrySample(now, out var sample)) { reason = "victim-float-projection-expired-or-invalid"; return false; }
        var velocity = 17.5d * InitialParameter;
        var peakDisplacement = velocity * velocity / (2 * CandidateAirMotionKinematics.GravityMagnitude);
        if (now > StartedAt && peakDisplacement > CandidateAirMotionKinematics.MaximumUpwardDisplacement)
        {
            var plateauEnd = (velocity + Math.Sqrt(velocity * velocity
                - 2 * CandidateAirMotionKinematics.GravityMagnitude * CandidateAirMotionKinematics.MaximumUpwardDisplacement))
                / CandidateAirMotionKinematics.GravityMagnitude;
            if ((now - StartedAt).TotalSeconds < plateauEnd)
            {
                // The packet has no elapsed-clock or residual clip-budget
                // field. Rebasing here would manufacture another 16-unit rise.
                reason = "victim-float-projection-unrepresentable-capped-segment";
                return false;
            }
        }
        motion = now == StartedAt ? InitialMotion : sample.Motion;
        reason = null;
        return true;
    }
}
