namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class MapAdmissionPreflightComplete : Exception { }

    public IReadOnlyList<CombatEffectEntity> MapSkillAcceptanceParticipants(ScenePlayerLease source,
        SceneBiologyCombatTarget? target, ScenePlayerTargetSkillProfile profile)
    {
        lock (gate)
        {
            var affected = new List<CombatEffectEntity>(PartyBuffEffectParticipants(source, profile.Definition));
            if (target is not null) affected.Add(new(target.Actor.ActorId, target.Incarnation));
            if (profile.FriendlyTarget is { } friendly) affected.Add(friendly);
            if (profile.TraceAirSkill is { } trace) affected.Add(trace.Capture.Selection.Target);
            if (profile.EidolonCombo is { } combo) affected.Add(new(combo.Eidolon.ActorId, combo.Eidolon.Incarnation));
            // Only current public mode3/team selection can involve another
            // player. An enemy area definition is not a player dependency.
            if (profile.Definition.TargetMode == 3)
                affected.AddRange(SelectCenteredFriendlySpellTargets(source, profile.Definition));
            // TryBegin applies the Shuriken partner effect during acceptance,
            // before the later pure-Map impact. Protect these actual pets now.
            if (profile.ShurikenPartnerEffect != 0)
                affected.AddRange(actors.Values.Where(entry => entry.Actor.IsAlive && entry.Summon?.Owner == source).Select(Entity));
            return affected.Distinct().ToArray();
        }
    }

    // Reuse the actual native eligibility path through its resource boundary.
    // The private exception stops the original geometry/gate path before
    // resource acceptance. Only then qualify the complete profession/rider
    // proposal, retaining its RNG decisions for this exact Map operation.
    public ScenePlayerTargetSkillError? PreflightMapTargetSkill(SceneMapActionReservation reservation,
        SceneBiologyCombatTarget? target, CandidatePlayerMeleeTarget? targetAttributes,
        ScenePlayerTargetSkillProfile profile, int furyDelta)
    {
        try
        {
            var error = reservation.Inspect(() => target is null
                ? TryBeginPlayerCenteredSkill(reservation.Source, profile,
                    () => throw new MapAdmissionPreflightComplete(), out _, furyDelta)
                : TryBeginPlayerTargetSkill(reservation.Source, target, targetAttributes!, profile,
                    () => throw new MapAdmissionPreflightComplete(), out _, furyDelta));
            if (error is not null) return error;
        }
        catch (MapAdmissionPreflightComplete) { }
        return reservation.Inspect<ScenePlayerTargetSkillError?>(() =>
        {
            lock (gate)
            {
                if (TryPreparePlayerSkillAdditionalRoots(profile,
                    new(reservation.Source.ActorId, reservation.Source.Token), out _, out var reason)) return null;
                Console.WriteLine($"[{DateTimeOffset.Now:O}] Map skill domain preparation refused: "
                    + $"operation={reservation.OperationId:N}; source=0x{reservation.Source.ActorId:X8}/{reservation.Source.Token:N}; "
                    + $"skill={profile.Definition.SkillId}; reason={reason}");
                return ScenePlayerTargetSkillError.ResourceRejected;
            }
        });
    }
    public ScenePlayerOrdinaryAttackError? PreflightMapOrdinary(SceneMapActionReservation reservation,
        SceneBiologyCombatTarget target, CandidatePlayerMeleeTarget targetAttributes,
        ScenePlayerOrdinaryAttackProfile profile)
    {
        TimeSpan? before;
        lock (gate) before = playerOrdinaryDeadlines.TryGetValue(reservation.Source, out var priorDeadline) ? priorDeadline : null;
        try
        {
            return reservation.Inspect(() => TryBeginPlayerOrdinaryAttack(reservation.Source, target, targetAttributes,
                profile, () => throw new MapAdmissionPreflightComplete(), out _));
        }
        catch (MapAdmissionPreflightComplete) { return null; }
        finally
        {
            lock (gate)
                if (before is { } deadline) playerOrdinaryDeadlines[reservation.Source] = deadline;
                else playerOrdinaryDeadlines.Remove(reservation.Source);
        }
    }
    public IReadOnlyList<CombatEffectEntity> MapOrdinaryTriggerParticipants(ScenePlayerLease source,
        SceneBiologyCombatTarget target)
    {
        lock (gate)
        {
            var participants = new List<CombatEffectEntity> { new(target.Actor.ActorId, target.Incarnation) };
            if (TryPlayer(source, out var player) && playerFury.TryGetValue(source, out var fury)
                && fury.Authority.Definition.Tiers.SingleOrDefault(value => value.EffectId == fury.CommittedTier)?.OnAttack is { } hit)
                participants.AddRange(actors.Values.Where(victim => victim.Actor.Kind == SceneActorKind.Biology
                    && victim.Actor.IsAlive && victim.Actor.IsOffensiveTarget && victim.Placement is not null
                    && fury.Authority.BiologyTargets.ContainsKey(victim.Actor.BiologyId)
                    && CandidateFuryAreaTargetPolicy.WithinRadius(player.Actor.Position, victim.Actor.Position, hit.Radius)).Select(Entity));
            return participants.Distinct().ToArray();
        }
    }
    public SceneMapOrdinaryTrigger PrepareMapOrdinaryTrigger(SceneMapActionReservation reservation)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                var trigger = new SceneMapOrdinaryTrigger(this, reservation.Source, reservation.OperationId);
                if (!playerFury.TryGetValue(reservation.Source, out var owner) || owner.PendingUpdate is not null || owner.Faulted)
                    return trigger;
                var prepared = owner.Resources.PrepareOutgoingAttack(reservation.OperationId, elapsed, combatRandom);
                if (prepared is null) return trigger;
                if (owner.Authority.ExecuteAttackEffect is not { } execute)
                    throw new InvalidDataException("Map Fury proposal requires its actual attack consumer.");
                if (preparingMapFury is not null) throw new InvalidOperationException("Nested Map Fury preparation is invalid.");
                preparingMapFury = reservation; preparedMapFuryBatches.Clear();
                try
                {
                    if (!execute(prepared.Request)) return trigger;
                    var batches = preparedMapFuryBatches.ToArray();
                    trigger.KilledTargets = batches.SelectMany(batch => batch.Health).Where(value => value.Hp == 0)
                        .Select(value => value.ActorId).ToHashSet();
                    trigger.Install = () => owner.Resources.CommitOutgoingAttack(prepared, _ =>
                    {
                        foreach (var batch in batches)
                            if (!batch.Install()) throw new InvalidDataException("Fixed Map Fury cut failed installation.");
                        return true;
                    });
                    return trigger;
                }
                finally { preparingMapFury = null; preparedMapFuryBatches.Clear(); }
            }
        });
    public void CommitMapOrdinaryTrigger(SceneMapOrdinaryTrigger trigger)
    {
        lock (gate)
        {
            if (trigger.Scene != this || trigger.OperationId != executingMapReservation || trigger.Installed)
                throw new InvalidDataException("Map Fury install requires its original retained action.");
            trigger.Installed = true; trigger.Install?.Invoke();
        }
    }
}

public sealed class SceneMapOrdinaryTrigger
{
    internal SharedSceneInstance Scene { get; }
    public ScenePlayerLease Source { get; }
    public Guid OperationId { get; }
    internal Func<bool>? Install { get; set; }
    internal bool Installed { get; set; }
    internal IReadOnlySet<uint> KilledTargets { get; set; } = new HashSet<uint>();
    public bool KillsTarget(uint actorId) => KilledTargets.Contains(actorId);
    internal SceneMapOrdinaryTrigger(SharedSceneInstance scene, ScenePlayerLease source, Guid operation)
    { Scene = scene; Source = source; OperationId = operation; }
}
