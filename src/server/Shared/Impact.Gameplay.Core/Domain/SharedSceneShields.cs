namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    internal (uint Hp, uint Maximum) ReadEffectHealth(CombatEffectEntity entity)
    {
        lock (gate)
            return TryControlOwner(entity, out var entry) ? (entry!.Actor.CurrentHp, entry.Actor.MaxHp)
                : throw new InvalidDataException("effect-health-exact-owner-unavailable");
    }
    private HealthAmount PreviewCombatDamage(Entry target, uint damage)
    {
        if (target.Actor.GmGodMode || !target.Actor.IsAlive || target.IsMovingInvulnerable)
            return CombatHealthMath.Damage(target.Actor, 0) with { PreparedDamage = 0 };
        var entity = new CombatEffectEntity(target.Actor.ActorId, target.Token ?? target.Incarnation);
        if (combatEffectOwners.TryGetValue(entity, out var runtime))
        {
            damage = runtime.PreviewTransferredDamage(entity, damage, elapsed);
            damage = runtime.PreviewShieldDamage(entity, damage);
            damage = runtime.PreviewHealthFloor(entity, target.Actor.CurrentHp, target.Actor.MaxHp, damage);
            if (damage >= target.Actor.CurrentHp && target.Actor.CurrentHp > 0
                && runtime.DeathProtectionSnapshot(entity).OrderByDescending(p => p.Sequence).FirstOrDefault(p => p.RemainingHits > 0) is { } protection)
                return new(Math.Max(1, checked((uint)((ulong)target.Actor.MaxHp * protection.Command.RecoveryPercent / 100))), 0);
        }
        return CombatHealthMath.Damage(target.Actor, damage);
    }
    private HealthAmount PrepareCombatDamage(Entry target, uint damage, ref CandidateEffectBatchProposal? proposal,
        CandidateIncomingDamageContext? incoming = null)
    {
        if (!target.Actor.IsAlive)
            return CombatHealthMath.Damage(target.Actor, 0) with { PreparedDamage = 0 };
        if (target.Actor.GmGodMode || target.IsMovingInvulnerable) damage = 0;
        var entity = new CombatEffectEntity(target.Actor.ActorId, target.Token ?? target.Incarnation);
        combatEffectOwners.TryGetValue(entity, out var runtime);
        if (incoming is null && runtime?.HasDamageTransfer(entity) == true)
            throw new InvalidDataException("incoming-damage-transfer-source-context-unavailable");
        if (proposal is not null)
        {
            if (runtime is not null && !ReferenceEquals(runtime, proposal.Runtime)
                && (runtime.ShieldSnapshot(entity).Count != 0 || runtime.DeathProtectionSnapshot(entity).Count != 0
                    || runtime.HasHealthFloor(entity) || runtime.HasDamageTransfer(entity)))
                throw new InvalidDataException("times-shield-damage-runtime-owner-mismatch");
            if (proposal.ProposedKnownStates.ContainsKey(entity))
            {
                var health = proposal.ResolveHealthChange(entity, target.Actor.CurrentHp, target.Actor.MaxHp, -(long)damage, incoming);
                return new(health.After, health.Damage) { PreparedDamage = health.Damage, Resolution = health };
            }
        }
        else if (runtime is not null && (runtime.HasDamageTransferParticipants || runtime.ShieldSnapshot(entity).Count > 0
            || runtime.DeathProtectionSnapshot(entity).Count > 0 || runtime.HasHealthFloor(entity)))
        {
            proposal = runtime.PrepareBatch([], elapsed);
            var health = proposal.ResolveHealthChange(entity, target.Actor.CurrentHp, target.Actor.MaxHp, -(long)damage, incoming);
            return new(health.After, health.Damage) { PreparedDamage = health.Damage, Resolution = health };
        }
        return CombatHealthMath.Damage(target.Actor, damage) with { PreparedDamage = damage };
    }

    private HealthAmount PrepareCombatDamage(Entry target, uint damage, CandidateCombatEffectExecution execution,
        CandidateIncomingDamageContext? incoming = null)
    {
        var entity = new CombatEffectEntity(target.Actor.ActorId, target.Token ?? target.Incarnation);
        if (!target.Actor.IsAlive)
            return CombatHealthMath.Damage(target.Actor, 0) with { PreparedDamage = 0 };
        if (target.Actor.GmGodMode || target.IsMovingInvulnerable) damage = 0;
        var resolved = execution.ResolveHealthChange(entity, target.Actor.CurrentHp, target.Actor.MaxHp, -(long)damage, incoming);
        return new(resolved.After, resolved.Damage) { PreparedDamage = resolved.Damage, Resolution = resolved };
    }

    private bool TryCommitPreparedDamage(CandidateEffectBatchProposal? proposal, Action commit,
        IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)>? rewardHealth = null, Action? beforeJointHealth = null)
    {
        if (rewardHealth is not null && rewardHealth.Any(value => actors.TryGetValue(value.ActorId, out var actor)
            && ActorReserved(actor))) return false;
        if (proposal is null) { commit(); return true; }
        var notifications = PrepareCombatBuffPublication(proposal);
        if (!TryCommitCombatEffects(proposal, commit, rewardHealth: rewardHealth, beforeJointHealth: beforeJointHealth)) return false;
        foreach (var entity in proposal.ProposedKnownStates.Keys)
            if (TryControlOwner(entity, out var entry) && proposal.CommittedKnownStates!.TryGetValue(entity, out var known))
                entry!.KnownEnchants = known;
        ApplyCommittedCombatEffectControls(proposal); ApplyCommittedCombatBuffs(notifications);
        return true;
    }
}
