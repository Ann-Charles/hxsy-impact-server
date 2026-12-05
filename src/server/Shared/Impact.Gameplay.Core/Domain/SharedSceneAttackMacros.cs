namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Queue<(CandidateEffectAttackContext Attack, bool IncomingOnly, bool SourceTransitionsOnly)> attackMacroHits = new();

    private void QueueAttackMacros(CombatEffectEntity source, CombatEffectEntity target, int damage,
        CandidateOrdinaryMeleeOutcome outcome, SceneHealthChange? health, CandidateEffectAttackContext? origin = null)
    {
        if (processingEquipmentEvents || health is null || damage <= 0 || !combatEffectOwners.ContainsKey(source)) return;
        if (!TryControlOwner(target, out var victim)) return;
        if (origin is not null && (origin.Caster != source || origin.Target != target || origin.OutgoingProcDepth < 0))
            throw new InvalidDataException("committed-attack-origin-participants-unqualified");
        var attack = (origin ?? new CandidateEffectAttackContext(source, target, damage, outcome, victim!.Actor.CurrentHp))
            with { HpAfter = victim!.Actor.CurrentHp, CanReceiveDamage = !victim.Actor.GmGodMode,
                ActualDamage = checked((int)health.ActualDamage) };
        // HP commit queued the exact equipment hit before this result hook.
        // Enrich that receipt, without another trigger roll or another hit.
        var equipmentHit = equipmentHits.LastOrDefault(hit => hit.Source == source && hit.Target == target
            && hit.Damage > 0 && hit.AttackContext is null);
        if (equipmentHit is not null) equipmentHit.AttackContext = attack;
        attackMacroHits.Enqueue((attack, attack.OutgoingProcDepth > 0, false));
    }

    private void AdvanceAttackMacros(ScenePlayerLease? retiringOwner = null)
    {
        var pending = attackMacroHits.Count;
        while (pending-- > 0 && attackMacroHits.TryDequeue(out var queued))
        {
            var hit = queued.Attack;
            if (retiringOwner is { } owner && !MapRetirementIncludes(owner, hit.Caster, hit.Target))
            { attackMacroHits.Enqueue(queued); continue; }
            if (!TryControlOwner(hit.Caster, out var source) || !TryControlOwner(hit.Target, out var target)) continue;
            if (MapActorRetiring(source!) || MapActorRetiring(target!)) continue;
            if (ActorReserved(source!) || ActorReserved(target!)) { attackMacroHits.Enqueue(queued); continue; }
            if (DamageTransferParticipantsBlocked(source!) || DamageTransferParticipantsBlocked(target!))
            { attackMacroHits.Enqueue(queued); continue; }
            if (!combatEffectOwners.TryGetValue(queued.IncomingOnly ? hit.Target : hit.Caster, out var runtime)
                || !TryEnsureCombatEffectOwners(runtime, [hit.Caster, hit.Target])) continue;
            CandidateEffectBatchProposal proposal;
            try { proposal = runtime.PrepareAttackMacros(hit, elapsed, queued.IncomingOnly, queued.SourceTransitionsOnly); }
            catch (DamageTransferDeferredException) { attackMacroHits.Enqueue(queued); continue; }
            if (!proposal.Result.Accepted)
            {
                RejectCombatEffectCommit(proposal, false, "attack-macro: " + proposal.Result.Reason, hit.Caster, hit.Target);
                continue;
            }
            _ = TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false);
        }
    }
}
