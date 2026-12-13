namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<ScenePlayerLease, long> skillSourceChanges = new();
    private long skillSourceRevision;

    public IReadOnlyList<ushort> ReadMapSceneSkillBar(ScenePlayerLease owner)
    {
        lock (gate)
            return TryPlayer(owner, out _) && combatEffectOwners.TryGetValue(new(owner.ActorId, owner.Token), out var runtime)
                ? runtime.SceneSkillBar(new(owner.ActorId, owner.Token)) : [];
    }

    public IReadOnlyDictionary<ushort, ushort> ReadMapTemporarySkills(ScenePlayerLease owner,
        IReadOnlyDictionary<ushort, ushort>? permanent = null)
    {
        lock (gate)
        {
            if (!TryPlayer(owner, out _) || !combatEffectOwners.TryGetValue(new(owner.ActorId, owner.Token), out var runtime))
                return new Dictionary<ushort, ushort>();
            var entity = new CombatEffectEntity(owner.ActorId, owner.Token);
            var grants = runtime.TemporarySkills(entity);
            return permanent is null ? grants : CandidateTemporarySkillOverlay.Create(permanent, grants, runtime.TemporarySkillReplacements(entity));
        }
    }
    public bool HasMapSkillSourceChanges(ScenePlayerLease owner)
    { lock (gate) return skillSourceChanges.ContainsKey(owner); }

    public bool TryQualifyMapTemporarySkillUse(ScenePlayerLease owner, ushort skill, out CandidateLimitedSkillSource? source)
    {
        lock (gate)
        {
            source = null;
            if (!TryPlayer(owner, out _) || !combatEffectOwners.TryGetValue(new(owner.ActorId, owner.Token), out var runtime)
                || !runtime.TryQualifyTemporarySkillUse(new(owner.ActorId, owner.Token), skill, elapsed, out source)) return false;
            if (source is not null) source = source with { QualifiedAt = elapsed,
                AdmissionOperationId = mapActorReservations.GetValueOrDefault(source.Owner) == executingMapReservation
                    ? executingMapReservation : Guid.Empty };
            return true;
        }
    }

    public void CaptureMapSkillSourceChanges(ScenePlayerLease owner, SceneMapActionReservation reservation)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(owner, out _);
            if (reservation.Source != owner || reservation.OperationId != executingMapReservation || reservation.IsObservation)
                throw new InvalidDataException("Skill-source publication requires its original exclusive Map reservation.");
            if (!skillSourceChanges.TryGetValue(owner, out var captured)) return;
            reservation.RetainUntilSettlement(completed =>
            {
                lock (gate)
                    if (completed && skillSourceChanges.GetValueOrDefault(owner) == captured) skillSourceChanges.Remove(owner);
            });
        }
    }
    private void MarkSkillSourcesChanged(CandidateEffectBatchProposal proposal)
    {
        // Skill ownership follows committed graph transitions, including a
        // source which deliberately has no native Buff presentation binding.
        foreach (var owner in proposal.Result.Transitions.Where(transition =>
                     transition.Change.Before.Definition.Macros.Any(m => m.Kind is 2301 or 2304 or 2006)
                     || transition.Change.After?.Definition.Macros.Any(m => m.Kind is 2301 or 2304 or 2006) == true)
                 .Select(transition => transition.Owner).Concat(proposal.Result.SkillSourceChanges).Distinct())
            if (TryControlOwner(owner, out var player) && player!.Token is { } token)
                skillSourceChanges[new(owner.ActorId, token)] = checked(++skillSourceRevision);
    }

    private bool TryConsumeTemporarySkillUse(PendingPlayerTargetSkill pending)
    {
        if (pending.TemporarySkillUseCommitted) return true;
        if (pending.Plan.Profile.LimitedSkillSource is not { } source)
        { pending.TemporarySkillUseCommitted = true; return true; }
        var owner = new CombatEffectEntity(pending.Plan.Source.ActorId, pending.Plan.Source.Token);
        if (source.Owner != owner || source.SkillId != pending.Plan.Profile.Definition.SkillId
            || !combatEffectOwners.TryGetValue(owner, out var runtime)) return false;
        var proposal = runtime.PrepareTemporarySkillUse(source, pending.TriggerToken, LimitedSkillQualificationClock(source));
        if (!proposal.CanCommit || !TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) return false;
        pending.TemporarySkillUseCommitted = true;
        return true;
    }

    private TimeSpan LimitedSkillQualificationClock(CandidateLimitedSkillSource source)
        => source.AdmissionOperationId != Guid.Empty && source.AdmissionOperationId == executingMapReservation
            && mapActorReservations.GetValueOrDefault(source.Owner) == source.AdmissionOperationId
                ? source.QualifiedAt : elapsed;
}
