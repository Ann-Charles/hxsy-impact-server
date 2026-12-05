namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly HashSet<(CombatEffectEntity Owner, long Generation)> deferredVictimFloatProjections = [];
    private sealed record RetiredVictimFloatSupport(long Generation, CandidateActiveAirMotion? Descent);
    private readonly Dictionary<CombatEffectEntity, RetiredVictimFloatSupport> retiredVictimFloatSupport = new();
    private bool HasStationaryGroundBaseline(Entry entry, ScenePoint position)
        => entry.Actor.IsAlive && Finite(position) && position == entry.Actor.Position
            && entry.ActiveAirMotion is null && entry.NativeFloatUntil <= elapsed && entry.ForcedMoveUntil <= elapsed
            && (!retiredVictimFloatSupport.TryGetValue(Entity(entry), out var retired)
                || retired.Descent is { } descent && elapsed >= descent.Until)
            && (!entry.AirHeightReportedAt.HasValue || elapsed - entry.AirHeightReportedAt.Value > LocalJumpState.MaximumReportAge);

    private SceneVictimFloatTrajectory PrepareVictimFloatTrajectory(Entry owner, CombatEffectEntity source,
        ScenePoint position, CandidateEffectFloatCommand command, TimeSpan duration, TimeSpan until,
        SceneVictimFloatTrajectory? previous, long generation, long movementSequence, bool samePosition, bool otherMotionStaged)
    {
        var identity = Entity(owner);
        var frame = previous?.SupportFrame;
        var origin = 0f;
        string? issue = null;
        if (previous is not null && previous.Owner == identity && previous.Anchor == position
            && previous.MovementSequence == movementSequence && samePosition && !otherMotionStaged
            && previous.TrySample(elapsed, out var sample))
        {
            origin = sample.RelativeHeight;
            issue = previous.FrameIssue;
        }
        else if (samePosition && !otherMotionStaged && HasStationaryGroundBaseline(owner, position))
            frame = new(Key, position, identity, generation);
        else
        {
            frame = null;
            issue = "victim-float-height-frame-unavailable/unknown-air-state-or-moved-support";
        }
        var parameter = checked((float)duration.TotalSeconds);
        var landing = elapsed + TimeSpan.FromSeconds(CandidateAirMotionKinematics.LandingSeconds(origin, 0, 17.5f * parameter));
        return new(identity, source, generation, elapsed, until, landing, position,
            movementSequence, origin, parameter, parameter, frame, issue)
        { Runtime = command.Runtime, SourceInstance = command.SourceInstance, SourceSlot = command.SourceSlot };
    }

    private bool TryReadVictimFloatTrajectory(Entry owner, out SceneVictimFloatTrajectory? trajectory,
        out SceneVictimFloatSample sample, out string? reason)
    {
        trajectory = owner.VictimFloatTrajectory;
        sample = default;
        if (trajectory is null) { reason = "active-life-float-trace-trajectory-unavailable"; return false; }
        return TryValidateVictimFloatTrajectory(owner, trajectory, out sample, out reason);
    }

    private bool TryValidateVictimFloatTrajectory(Entry owner, SceneVictimFloatTrajectory expected,
        out SceneVictimFloatSample sample, out string? reason)
    {
        sample = default;
        if (!ReferenceEquals(owner.VictimFloatTrajectory, expected) || owner.VictimFloatGeneration != expected.Generation)
        { reason = "active-life-float-trace-trajectory-replaced"; return false; }
        if (Entity(owner) != expected.Owner || !owner.Actor.IsAlive)
        { reason = "active-life-float-trace-target-incarnation-changed-or-dead"; return false; }
        if (owner.Actor.Position != expected.Anchor || owner.MovementActivitySequence != expected.MovementSequence)
        { reason = "active-life-float-trace-height-frame-moved"; return false; }
        if (owner.NativeFloatUntil != expected.ControlUntil || !expected.TrySample(elapsed, out sample))
        { reason = "active-life-float-trace-trajectory-expired-or-invalid"; return false; }
        if (expected.SupportFrame is not { } frame || frame.Scene != Key || frame.Anchor != expected.Anchor)
        { reason = "active-life-float-trace-height-frame-unavailable"; return false; }
        reason = null;
        return true;
    }

    private bool TryShareVictimFloatSupport(Entry caster, SceneVictimFloatTrajectory trajectory, out string? reason)
    {
        if (trajectory.SupportFrame is not { } frame || frame.Scene != Key || frame.Anchor != trajectory.Anchor
            || !HasStationaryGroundBaseline(caster, frame.Anchor))
        { reason = "active-life-float-trace-height-frame-unavailable"; return false; }
        reason = null;
        return true;
    }

    private IReadOnlyList<SceneActorAirMotionSnapshot> ReadVictimFloatAirMotions()
    {
        var result = new List<SceneActorAirMotionSnapshot>();
        foreach (var entry in actors.Values)
        {
            if (!ActorClockReserved(entry) && PublishedActor(entry) is not null
                && entry.VictimFloatTrajectory is { } trajectory && entry.Actor.IsAlive
                && trajectory.Owner == Entity(entry) && trajectory.Generation == entry.VictimFloatGeneration
                && entry.Actor.Position == trajectory.Anchor && entry.MovementActivitySequence == trajectory.MovementSequence)
            {
                if (trajectory.TryProject(elapsed, out var motion, out var reason))
                    result.Add(new(trajectory.Owner, trajectory.StartedAt, motion)
                        { VictimFloat = true, Generation = trajectory.Generation });
                else if (reason == "victim-float-projection-unrepresentable-capped-segment"
                    && deferredVictimFloatProjections.Add((trajectory.Owner, trajectory.Generation)))
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] victim float snapshot deferred: owner=0x{trajectory.Owner.ActorId:X8}/{trajectory.Owner.Incarnation:N}, "
                        + $"generation={trajectory.Generation}, at={elapsed.TotalSeconds:R}, reason={reason}");
            }
        }
        return result;
    }

    private void RetireVictimFloatTrajectory(Entry entry, string reason, bool publish = true)
    {
        if (reason is "owner-detached" or "owner-retired" or "owner-dead" or "trajectory-ended")
            retiredVictimFloatSupport.Remove(Entity(entry));
        if (entry.VictimFloatTrajectory is not { } previous) return;
        if (reason == "float-down")
        {
            CandidateActiveAirMotion? descent = null;
            if (previous.SupportFrame is not null && previous.TrySample(elapsed, out var sample))
                descent = new(sample.RelativeHeight, 0, 0, 6, elapsed,
                    elapsed + TimeSpan.FromSeconds(CandidateAirMotionKinematics.LandingSeconds(sample.RelativeHeight, 0, -35)));
            // Rejection-only residual motion: no player permissions, control
            // counters, new float or invented unknown starting height.
            retiredVictimFloatSupport[previous.Owner] = new(previous.Generation, descent);
        }
        entry.VictimFloatTrajectory = null;
        deferredVictimFloatProjections.Remove((previous.Owner, previous.Generation));
        entry.VictimFloatGeneration = checked(entry.VictimFloatGeneration + 1);
        if (publish)
            RecordWorldEffect(previous.Source, previous.Owner, entry.Actor.Position, 0, 0, TimeSpan.Zero,
                airMotion: new(0, 0, 0, 0), victimFloatGeneration: previous.Generation, victimFloatEndReason: reason);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] victim float retired: owner=0x{previous.Owner.ActorId:X8}/{previous.Owner.Incarnation:N}, "
            + $"generation={previous.Generation}, reason={reason}, at={elapsed.TotalSeconds:R}, until={previous.Until.TotalSeconds:R}");
        version++;
    }

    private void AdvanceVictimFloatTrajectory(Entry entry)
    {
        if (entry.VictimFloatTrajectory is not { } trajectory) return;
        var reason = !entry.Actor.IsAlive ? "owner-dead"
            : Entity(entry) != trajectory.Owner ? "owner-incarnation-changed"
            : entry.Actor.Position != trajectory.Anchor || entry.MovementActivitySequence != trajectory.MovementSequence ? "support-moved"
            : entry.ActiveAirMotion is not null ? "other-air-motion"
            : entry.NativeFloatUntil != trajectory.ControlUntil ? "control-replaced"
            : elapsed >= trajectory.Until ? "trajectory-ended" : null;
        if (reason is not null) RetireVictimFloatTrajectory(entry, reason);
    }
}
