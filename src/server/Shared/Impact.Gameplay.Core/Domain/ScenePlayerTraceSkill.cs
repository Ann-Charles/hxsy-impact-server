namespace Impact.Server.Domain;

// A self request has no target field. Capture its already published selection
// and exact victim trajectory once, before Map waits for these participants.
public sealed record ScenePlayerTraceCapture(ScenePlayerLease Source, SceneSelectedTarget Selection,
    SceneVictimFloatTrajectory Trajectory, ScenePoint CasterAnchor, long CasterMovementSequence);
public sealed record ScenePlayerTraceSkillSource(CandidateCombatEffectRuntime Runtime, ScenePlayerTraceCapture Capture);
internal sealed record ScenePlayerTraceSkillAdmission(CombatEffectEntity Owner, ScenePlayerTraceSkillSource Source);

public sealed partial class SharedSceneInstance
{
    private ScenePlayerTraceSkillAdmission? activeTraceSkillCut;

    public bool TryQualifyPlayerTraceSkill(ScenePlayerLease source, CandidateCombatEffectRuntime runtime,
        ScenePlayerTraceSkillSource? original, IReadOnlySet<CombatEffectEntity>? publishedInterest,
        out ScenePlayerTraceSkillSource? qualified, out string? reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            qualified = null;
            reason = "active-life-float-trace-source-unavailable";
            if (!TryPlayer(source, out var owner) || !owner.Actor.IsAlive || !runtime.CanPublishToScene(this)) return false;
            if (original is not null)
            {
                if (!ReferenceEquals(original.Runtime, runtime) || original.Capture.Source != source)
                { reason = "active-life-float-trace-runtime-or-owner-changed"; return false; }
                if (!TryValidatePlayerTraceCapture(owner, original, out _, out reason)) return false;
                if (publishedInterest is not null && !publishedInterest.Contains(original.Capture.Selection.Target))
                { reason = "active-life-float-trace-selection-not-published"; return false; }
                qualified = original; return true;
            }
            if (!TryResolvePlayerSelectedTargetCore(source, out var selection, out var victim, out reason)) return false;
            if (publishedInterest is not null && !publishedInterest.Contains(selection!.Target))
            { reason = "active-life-float-trace-selection-not-published"; return false; }
            if (!TryReadVictimFloatTrajectory(victim!, out var trajectory, out var sample, out reason)) return false;
            if (sample.RelativeHeight <= 0 || !TryShareVictimFloatSupport(owner, trajectory!, out reason))
            { reason ??= "active-life-float-trace-target-not-airborne"; return false; }
            qualified = new(runtime, new(source, selection!, trajectory!, owner.Actor.Position, owner.MovementActivitySequence));
            reason = null; return true;
        }
    }

    private bool TryValidatePlayerTraceCapture(Entry owner, ScenePlayerTraceSkillSource source,
        out SceneVictimFloatSample sample, out string? reason)
    {
        sample = default!;
        var capture = source.Capture;
        reason = "active-life-float-trace-source-controlled";
        if (capture.Source != new ScenePlayerLease(owner.Actor.ActorId, owner.Token ?? Guid.Empty)
            || !owner.Actor.IsAlive || !source.Runtime.CanPublishToScene(this)
            || !MovementAllowed(owner.CombatControls) || owner.NativeFloatUntil > elapsed
            || owner.ForcedMoveUntil > elapsed) return false;
        if (owner.Actor.Position != capture.CasterAnchor || owner.MovementActivitySequence != capture.CasterMovementSequence)
        { reason = "active-life-float-trace-source-anchor-changed"; return false; }
        if (!TryValidatePlayerSelectedTargetCore(capture.Source, capture.Selection, out var victim, out reason)) return false;
        if (ActorReserved(victim!) || targetHealthReservations.ContainsKey(Entity(victim!)))
        { reason = "active-life-float-trace-target-reserved"; return false; }
        if (!TryValidateVictimFloatTrajectory(victim!, capture.Trajectory, out sample, out reason)) return false;
        if (sample.RelativeHeight <= 0)
        { reason = "active-life-float-trace-target-not-airborne"; return false; }
        return TryShareVictimFloatSupport(owner, capture.Trajectory, out reason);
    }

    private bool TryPreparePlayerTraceSkill(Entry owner, ScenePlayerTraceSkillSource source,
        out ScenePlayerTraceSkillAdmission? admission, out string? reason)
    {
        admission = null;
        if (!TryValidatePlayerTraceCapture(owner, source, out _, out reason)) return false;
        admission = new(Entity(owner), source); return true;
    }

    // Called only while the accepted cast owns the one-use self-effect cut.
    // Return a fresh caster motion from the victim's current sample, rather
    // than the height captured at admission. This is a local relative-frame
    // policy; it does not claim absolute world Z or add a target effect.
    private CandidateActiveAirMotion PrepareTraceFloat(Entry owner, CandidateEffectTraceFloatCommand command)
    {
        if (activeTraceSkillCut is not { } cut || cut.Owner != Entity(owner)
            || !ReferenceEquals(cut.Source.Runtime, command.Runtime))
            throw new InvalidDataException("active-life-float-trace-cast-cut-unavailable");
        if (!TryValidatePlayerTraceCapture(owner, cut.Source, out var sample, out var reason))
            throw new InvalidDataException(reason);
        if (cut.Source.Capture.Trajectory.SupportFrame is not { } frame)
            throw new InvalidDataException("active-life-float-trace-height-frame-unavailable");
        return CandidateActiveAirMotion.BeginRelativeFreeFall(sample.RelativeHeight, frame,
            cut.Source.Capture.Trajectory.ActivationParameter, elapsed)
            // A trace is a one-shot launch, not a persistent flight Buff.
            // Its accepted root can have a real zero duration; that root's
            // retirement must not retire the independent falling segment.
            with { Runtime = command.Runtime, TraceCapture = cut.Source.Capture };
    }
}
