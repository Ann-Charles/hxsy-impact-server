using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private ScenePlayerAirSkillAdmission? activeAirSkillCut;
    private PendingPlayerTargetSkill? activePlayerSelfSkillCut;

    private IReadOnlyList<SceneActorAirMotionSnapshot> ReadActiveAirMotions()
        => actors.Values.Where(entry => entry.Actor.IsAlive && !ActorClockReserved(entry)
            && PublishedActor(entry) is not null && entry.ActiveAirMotion is { TrackOnly: false } motion && motion.Until > elapsed)
            .Select(entry => new SceneActorAirMotionSnapshot(Entity(entry), entry.ActiveAirMotion!.StartedAt,
                entry.ActiveAirMotion.MotionAt(elapsed))).Concat(ReadVictimFloatAirMotions()).ToArray();

    private bool TryPreparePlayerAirSkill(Entry owner, ScenePlayerAirSkillSource source,
        out ScenePlayerAirSkillAdmission? admission)
    {
        admission = null;
        if (!Enum.IsDefined(source.Kind) || !source.Runtime.CanPublishToScene(this)
            || owner.ActiveAirMotion is not { Mode: 4 or 8 } flight || flight.Until <= elapsed
            || owner.NativeFloatUntil > elapsed || !MovementAllowed(owner.CombatControls)
            || flight.HeightAt(elapsed) <= flight.SupportHeight) return false;
        var offset = 0f;
        if (source.Kind == ScenePlayerAirSkillKind.Glide)
        {
            if (flight.Mode != 4) return false;
            // The accepted jump already owns the trajectory. A glide can start
            // later in that same flight without another preflight height report.
            if (owner.AirHeightReportedAt is { } at && elapsed >= at
                && elapsed - at <= LocalJumpState.MaximumReportAge)
            {
                offset = owner.ReportedAirHeight - flight.HeightAt(elapsed);
                if (Math.Abs(offset) > LocalJumpState.ReportHeightTolerance) return false;
            }
        }
        admission = new(new(owner.Actor.ActorId, owner.Token ?? owner.Incarnation), source, flight, offset);
        return true;
    }

    private bool TryCommitPlayerSelfSkillEffects(PendingPlayerTargetSkill pending,
        CandidateEffectBatchProposal proposal, IReadOnlyList<CurrentEffectBuffBinding> bindings)
    {
        if (activeAirSkillCut is not null || activePlayerSelfSkillCut is not null || activeTraceSkillCut is not null)
            throw new InvalidOperationException("Nested player self-effect cut.");
        activePlayerSelfSkillCut = pending;
        activeAirSkillCut = pending.AirAdmission;
        activeTraceSkillCut = pending.TraceAdmission;
        try
        {
            if (activeAirSkillCut is { } air && (!TryControlOwner(air.Owner, out var owner)
                || !ReferenceEquals(owner!.ActiveAirMotion, air.Flight) || air.Flight.Until <= elapsed
                || owner.NativeFloatUntil > elapsed || !MovementAllowed(owner.CombatControls)
                || air.Source.Runtime != proposal.Runtime)) return false;
            if (activeTraceSkillCut is { } trace)
            {
                string? traceReason = "active-life-float-trace-owner-or-runtime-changed";
                if (!TryControlOwner(trace.Owner, out var traceOwner) || !ReferenceEquals(trace.Source.Runtime, proposal.Runtime)
                    || !TryValidatePlayerTraceCapture(traceOwner!, trace.Source, out _, out traceReason))
                {
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] trace skill commit refused: source={trace.Owner}; "
                        + $"cast={pending.Plan.CastId}; target={trace.Source.Capture.Selection.Target}; "
                        + $"selection={trace.Source.Capture.Selection.Generation}; trajectory={trace.Source.Capture.Trajectory.Generation}; "
                        + $"elapsed={elapsed.TotalSeconds:R}; reason={traceReason}");
                    return false;
                }
            }
            return TryCommitCombatEffectStateCore(proposal, bindings, null, false, advanceActors: false);
        }
        finally { activeAirSkillCut = null; activePlayerSelfSkillCut = null; activeTraceSkillCut = null; }
    }

    public bool CanBeginPlayerJump(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            return TryPlayer(lease, out var owner) && owner.Actor.IsAlive && !ActorReserved(owner)
                && elapsed >= owner.NativeFloatUntil && elapsed >= owner.ForcedMoveUntil
                && MovementAllowed(owner.CombatControls) && owner.ActiveAirMotion is not { Mode: 6 or 8 };
        }
    }
    // This is a qualified report, not a persisted/authoritative world Z.
    public bool ReportPlayerAirHeight(ScenePlayerLease lease, float height)
    {
        if (!float.IsFinite(height)) return false;
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive) return false;
            player.ReportedAirHeight = height; player.AirHeightReportedAt = elapsed;
            return true;
        }
    }

    // Existing jump admission owns its quota/clock. Effects need the resulting
    // motion in the scene so descent can work without another C36684 report.
    public bool RecordPlayerJumpMotion(ScenePlayerLease lease, JumpMotion motion, bool firstJump)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive || motion.Mode != 4
                || elapsed < player.NativeFloatUntil || elapsed < player.ForcedMoveUntil || !MovementAllowed(player.CombatControls)
                || player.ActiveAirMotion is { Mode: 6 or 8 }
                || !float.IsFinite(motion.RelativeHeight) || !float.IsFinite(motion.VelocityParameter)
                || motion.VelocityParameter is <= 0 or > 600) return false;
            var support = firstJump ? motion.RelativeHeight : player.ActiveAirMotion?.SupportHeight ?? motion.RelativeHeight;
            if (player.ActiveAirMotion is { Runtime: not null } previous
                && !ClearFlightEffects(new(lease.ActorId, lease.Token), previous)) return false;
            player.ActiveAirMotion = CandidateActiveAirMotion.Begin(motion.RelativeHeight, support,
                motion.VelocityParameter, motion.Mode, elapsed) with { TrackOnly = true };
            if (player.Actor.IsSitting) { player.Actor = player.Actor with { IsSitting = false }; version++; }
            return true;
        }
    }

    private CandidateActiveAirMotion PrepareActiveFloat(Entry owner, CandidateEffectActiveFloatCommand command,
        CandidateActiveAirMotion? stagedMotion = null)
    {
        var previous = (stagedMotion ?? owner.ActiveAirMotion) is { } flight && flight.Until > elapsed ? flight : null;
        var fresh = owner.AirHeightReportedAt is { } at && elapsed - at <= LocalJumpState.MaximumReportAge;
        var height = fresh ? owner.ReportedAirHeight : previous?.HeightAt(elapsed) ?? 0;
        var accepted = activeAirSkillCut is { Source.Kind: ScenePlayerAirSkillKind.Glide } cut
            && cut.Owner == new CombatEffectEntity(owner.Actor.ActorId, owner.Token ?? owner.Incarnation)
            && cut.Source.Runtime == command.Runtime && ReferenceEquals(cut.Flight, previous);
        // Motion's real hit may be later than the 250ms report window (current
        // action651 hit=.466s). The accepted one-use report belongs to that
        // exact cast/flight, not to the next request or an unrelated producer.
        if (accepted) height = previous!.HeightAt(elapsed) + activeAirSkillCut!.HeightOffset;
        var support = previous?.SupportHeight ?? height;
        if (command.Glide && owner.Actor.Kind == SceneActorKind.Player)
        {
            if (previous is null || !fresh && !accepted || owner.NativeFloatUntil > elapsed || !MovementAllowed(owner.CombatControls)
                || Math.Abs(height - previous.HeightAt(elapsed)) > LocalJumpState.ReportHeightTolerance)
                throw new InvalidDataException("active-glide-air-state-or-height-report-unavailable");
        }
        var seconds = command.Duration.TotalSeconds;
        if (command.Glide) seconds *= 100; // V15 accumulation8, current mode8 consumer.
        else if (previous is { Mode: 4 }) seconds += (previous.Until - elapsed).TotalSeconds;
        return CandidateActiveAirMotion.Begin(height, support, checked((float)seconds),
            command.Glide ? (ushort)8 : (ushort)4, elapsed)
            with { Runtime = command.Runtime, SourceInstance = command.SourceInstance };
    }

    private bool ClearFlightEffects(CombatEffectEntity owner, CandidateActiveAirMotion motion)
    {
        if (motion.Runtime is not { } runtime || !runtime.CanPublishToScene(this)
            || !runtime.RegisteredOwners.Contains(owner)) return true;
        var ids = runtime.Snapshot(owner).Where(e => CandidateActiveAirMotion.IsFlightEffect(e.Definition))
            .Select(e => e.Definition.EffectId).Distinct().ToArray();
        if (ids.Length == 0) return true;
        var proposal = runtime.PrepareRemoval(owner, ids, elapsed);
        if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal)) return false;
        var notifications = PrepareCombatBuffPublication(proposal);
        if (!TryCommitCombatEffects(proposal, () => { }, mayCommitHealth: false)) return false;
        foreach (var affected in proposal.ProposedKnownStates.Keys)
            if (TryControlOwner(affected, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![affected];
        ApplyCommittedCombatEffectControls(proposal);
        ApplyCommittedCombatBuffs(notifications);
        return true;
    }

    private void AdvanceActiveAirMotion(Entry entry)
    {
        if (entry.ActiveAirMotion is not { } motion) return;
        var owner = new CombatEffectEntity(entry.Actor.ActorId, entry.Token ?? entry.Incarnation);
        var sourceRemoved = motion.SourceInstance is { } id && motion.Runtime is { } runtime
            && (!runtime.RegisteredOwners.Contains(owner) || !runtime.Snapshot(owner).Any(e => e.InstanceId == id));
        var interrupted = elapsed < entry.NativeFloatUntil || !MovementAllowed(entry.CombatControls);
        if (entry.Actor.IsAlive && elapsed < motion.Until && !sourceRemoved && !interrupted) return;
        if (!ClearFlightEffects(owner, motion)) return; // Same cleanup is retried; no fabricated success.
        // A cleanup can itself execute a qualified End command that replaces motion.
        if (!ReferenceEquals(entry.ActiveAirMotion, motion)) return;
        entry.ActiveAirMotion = null;
        entry.AirHeightReportedAt = null;
        // A newly committed victim-float already owns S47983. Its motion must
        // not be overwritten by a mode0 retirement from the old active flight.
        if (!motion.TrackOnly && elapsed >= entry.NativeFloatUntil)
            RecordWorldEffect(owner, owner, entry.Actor.Position, 0, 0, null,
                airMotion: new(motion.HeightAt(elapsed), 0, 0, 0));
        version++;
    }
}
