namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public IReadOnlyList<CombatEffectEntity> WeaponClassChangeEffectParticipants(ScenePlayerLease source)
    {
        lock (gate)
        {
            var caster = new CombatEffectEntity(source.ActorId, source.Token);
            return combatEffectOwners.TryGetValue(caster, out var runtime)
                ? runtime.WeaponClassChangeRecipients(caster).Where(entity => TryControlOwner(entity, out _)).ToArray() : [caster];
        }
    }

    private IReadOnlyList<CombatEffectEntity> PartyBuffEffectParticipants(ScenePlayerLease source,
        CurrentTargetedSkillDefinition definition)
    {
        if (!CandidateEffectSkillOrigin.IsExclusivePartyBuff(definition)) return [];
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        return combatEffectOwners.TryGetValue(caster, out var runtime)
            ? runtime.PartyBuffRecipients(caster).Where(entity => TryControlOwner(entity, out _)).ToArray() : [];
    }

    public SceneMapPreparedEffects PrepareMapWeaponClassEffects(SceneMapActionReservation reservation,
        uint previousMask, uint currentMask)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                RequireMapBusinessOwner(reservation.Source, out _);
                var caster = new CombatEffectEntity(reservation.Source.ActorId, reservation.Source.Token);
                if (!combatEffectOwners.TryGetValue(caster, out var runtime))
                    throw new InvalidDataException("weapon-class-effect-runtime-unavailable");
                var proposal = runtime.PrepareWeaponClassChange(caster, previousMask, currentMask, elapsed);
                if (!proposal.Result.Accepted)
                    throw new InvalidDataException(proposal.Result.Reason ?? "weapon-class-effect-preparation-refused");
                return PrepareMapEffectBatch(reservation, proposal);
            }
        });

    public void InstallMapWeaponClassEffects(ScenePlayerLease source, SceneMapPreparedEffects effects)
    {
        lock (gate)
        {
            RequireMapBusinessOwner(source, out _);
            InstallMapEffectBatch(effects);
            StopPlayerActions(source);
            CancelPartyBuffFollowUps(new(source.ActorId, source.Token));
        }
    }

    private void CancelPartyBuffFollowUps(CombatEffectEntity caster)
    {
        var keep = pendingAreaChildren.Where(p => p.Application.Caster != caster
            || !(p.Application.SkillOrigin?.ExclusivePartyBuff == true
                || p.Application.SpellSource is { } spell && CandidateEffectSkillOrigin.IsExclusivePartyBuff(spell))).ToArray();
        pendingAreaChildren.Clear();
        foreach (var pending in keep) pendingAreaChildren.Enqueue(pending);
    }

    private bool TryRetirePartyBuffSource(ScenePlayerLease source)
    {
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        if (!combatEffectOwners.TryGetValue(caster, out var runtime) || runtime.PartyBuffRecipients(caster).Count == 0) return true;
        // Retire these source-owned positive party buffs before a transfer or
        // reconnect changes incarnation. Ordinary DOT/HOT lifetimes are untouched.
        if (runtime.PartyBuffRecipients(caster).Append(caster)
            .Any(entity => TryControlOwner(entity, out var entry) && ActorClockReserved(entry!))) return false;
        var proposal = runtime.PreparePartyBuffSourceRemoval(caster, elapsed);
        if (!proposal.Result.Accepted) throw new InvalidDataException(proposal.Result.Reason);
        if (!TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) return false;
        CancelPartyBuffFollowUps(caster);
        return true;
    }

    public void SynchronizePlayerProfession(ScenePlayerLease source, uint mask)
    {
        lock (gate)
        {
            var entity = new CombatEffectEntity(source.ActorId, source.Token);
            if (TryPlayer(source, out var player) && combatEffectOwners.TryGetValue(entity, out var runtime))
            {
                runtime.RegisterProfession(entity, mask);
                runtime.UpdatePassiveMarkers(entity, player.Actor.Attributes);
            }
        }
    }
}
