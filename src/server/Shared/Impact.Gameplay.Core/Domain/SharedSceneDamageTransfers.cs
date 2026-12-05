namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private bool damageTransferAdmissionDeferred;
    private Dictionary<Guid, SceneHealthChange>? jointHealthReceipts;
    private bool installingJointHealth;
    private sealed record JointHealthCut(CandidatePreparedHealthCut Cut, Entry Target, PlayerBattleAttributeSnapshot? Frame);

    private uint? IncomingDamageKiller(CandidateIncomingDamageContext? incoming)
    {
        if (incoming is null) return null;
        if (incoming.RetiredOwnedSource is { } retired && incoming.Attacker == retired.Source
            && retiredOwnedPeriodics.TryGetValue((retired.Runtime, retired.Target, retired.Instance.InstanceId), out var captured)
            && ReferenceEquals(captured.Proof, retired) && RetiredOwnedPeriodicCurrent(captured, elapsed))
            return retired.Owner.ActorId;
        return TryControlOwner(incoming.Attacker, out var source) && source!.Summon is { } summon
            ? summon.Owner.ActorId : incoming.Attacker.ActorId;
    }

    internal bool TryReadDamageTransferReceiver(CombatEffectEntity protectedTarget, CombatEffectEntity protector,
        CandidateCombatEffectRuntime runtime, out (uint Hp, uint Maximum, bool ReceivesDamage) value)
    {
        value = default;
        // A dead/departed source disables this old relation; it never binds a
        // same-number replacement or discards the original target's share.
        if (!TryControlOwner(protectedTarget, out var beneficiary) || !beneficiary!.Actor.IsAlive
            || !TryControlOwner(protector, out var source) || !source!.Actor.IsAlive || MapActorRetiring(source)) return false;
        foreach (var entry in new[] { beneficiary, source })
        {
            var entity = Entity(entry);
            if (ActorReserved(entry) || targetHealthReservations.ContainsKey(entity)
                || entry.Token is { } token && PlayerResourcesPending(new(entity.ActorId, token))
                || runtime.IsOwnerReserved(entity))
                throw new DamageTransferDeferredException($"damage-transfer-participant-reservation-deferred/0x{entity.ActorId:X8}/{entity.Incarnation:N}");
            if (combatEffectOwners.GetValueOrDefault(entity) != runtime || !runtime.ContainsOwner(entity))
                throw new InvalidDataException("damage-transfer-exact-runtime-owner-unavailable");
            if (entry.Actor.Kind == SceneActorKind.Player
                ? entry.CombatAuthority?.MemoryOwnedHealth != true || entry.CharacterId is null
                : entry.Actor.Attributes?.Core?.Biology is null)
                throw new InvalidDataException("damage-transfer-combined-memory-health-owner-unavailable");
        }
        value = (source.Actor.CurrentHp, source.Actor.MaxHp, !source.Actor.GmGodMode && !source.IsMovingInvulnerable);
        return true;
    }

    private bool DamageTransferParticipantsBlocked(Entry target)
    {
        var entity = Entity(target);
        if (!combatEffectOwners.TryGetValue(entity, out var runtime)) return false;
        try
        {
            foreach (var relation in runtime.DamageTransferSnapshot(entity, elapsed))
                if (relation.Instance.Caster != entity
                    && TryReadDamageTransferReceiver(entity, relation.Instance.Caster, runtime, out _)) break;
            return false;
        }
        catch (DamageTransferDeferredException) { return true; }
    }

    private IReadOnlyList<JointHealthCut>? PrepareJointHealth(CandidateEffectBatchProposal proposal,
        IReadOnlyList<PreparedPeriodicHealth> periodic, IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)> leading)
    {
        if (proposal.TransferredHealth.Count == 0) return null;
        _ = CandidateDamageTransferMath.ValidateSequence(proposal.HealthCuts);
        if (leading.Any(value => !proposal.HealthCuts.Any(cut => cut.Target.ActorId == value.ActorId
                && cut.Resolution.After == value.Hp)) || periodic.Any(value => value.Change != 0 && value.Resolution is null))
            throw new InvalidDataException("damage-transfer-joint-health-unprepared-leading-or-effect-cut");
        var cuts = new List<JointHealthCut>();
        foreach (var group in proposal.HealthCuts.GroupBy(cut => cut.Target))
        {
            if (!TryControlOwner(group.Key, out var target) || MapActorRetiring(target!))
                throw new InvalidDataException("damage-transfer-joint-health-incarnation-unavailable");
            if (ActorReserved(target!) || targetHealthReservations.ContainsKey(group.Key)
                || target!.Token is { } token && PlayerResourcesPending(new(group.Key.ActorId, token)))
                throw new DamageTransferDeferredException("damage-transfer-joint-health-participant-reserved");
            if (target!.Actor.CurrentHp != group.First().BaselineHp)
                throw new InvalidDataException("damage-transfer-joint-health-baseline-changed");
            if (target.Actor.Kind == SceneActorKind.Player && (target.CombatAuthority?.MemoryOwnedHealth != true || target.CharacterId is null))
                throw new InvalidDataException("damage-transfer-combined-memory-health-owner-required");
            var frame = proposal.ProposedAttributeSources.TryGetValue(group.Key, out var states)
                ? PreviewCombatAttributes(group.Key, states) : target.Actor.Attributes;
            var final = group.Last();
            if (target.Actor.Kind == SceneActorKind.Player)
            {
                var before = target.Actor with { MaxHp = final.Maximum, CurrentHp = Math.Min(target.Actor.CurrentHp, final.Maximum), Attributes = frame };
                ScenePersistedHealth<bool> validated;
                healthTransactionInProgress = true;
                try { validated = target.CombatAuthority!.PersistForActor(target.CharacterId!.Value, before, final.Resolution.After); }
                finally { healthTransactionInProgress = false; }
                if (validated.CurrentHp != final.Resolution.After || validated.MaxHp != final.Maximum)
                    throw new InvalidDataException("damage-transfer-joint-health-authority-mismatch");
            }
            cuts.AddRange(group.Select(cut => new JointHealthCut(cut, target, frame)));
        }
        var byId = cuts.ToDictionary(cut => cut.Cut.Resolution.StepId);
        var ordered = proposal.HealthCuts.Select(cut => byId[cut.Resolution.StepId]).ToArray();
        foreach (var value in ordered)
        {
            if (value.Target.Actor.Kind == SceneActorKind.Player && value.Frame?.Core?.MaxHp != value.Cut.Maximum)
                throw new InvalidDataException("damage-transfer-joint-health-sequence-unqualified");
        }
        return ordered;
    }

    private void CommitJointHealth(IReadOnlyList<JointHealthCut> cuts)
    {
        if (jointHealthReceipts is not null) throw new InvalidDataException("nested-joint-health-commit");
        jointHealthReceipts = new(); installingJointHealth = true;
        try
        {
            foreach (var item in cuts)
            {
                if (item.Target.Actor.CurrentHp != item.Cut.Resolution.Before)
                    throw new InvalidDataException("damage-transfer-joint-health-step-mismatch");
                if (item.Target.Actor.Kind == SceneActorKind.Player && item.Frame is { } frame)
                    item.Target.Actor = item.Target.Actor with { Attributes = frame };
                var change = CommitHealth(item.Target, item.Cut.Resolution.After, item.Cut.Maximum,
                    IncomingDamageKiller(item.Cut.Incoming), triggerEquipment: item.Cut.Incoming?.TriggerEquipment == true,
                    resolvedIncomingDamage: item.Cut.Resolution.Damage);
                jointHealthReceipts.Add(item.Cut.Resolution.StepId, change);
            }
        }
        finally { installingJointHealth = false; }
    }
}
