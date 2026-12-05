namespace Impact.Server.Domain;

public sealed record CandidateEffectHealthResolution(uint Before, uint After, uint Damage, uint Healing, uint ProtectionEffectId = 0)
{
    internal Guid StepId { get; init; }
}
public sealed record CandidateEffectDeathProtectionState(Guid InstanceId, uint EffectId,
    CandidateEffectDeathProtectionCommand Command, int RemainingHits, long Sequence);
internal sealed record CandidateHealthPreparation(CandidateEffectHealthResolution Health, CandidateEffectBatchProposal Proposal);

public sealed partial class CandidateCombatEffectRuntime
{
    public IReadOnlyList<CandidateEffectDeathProtectionState> DeathProtectionSnapshot(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var owner) ? owner.DeathProtections.Values.ToArray() : [];

    private void RegisterDeathProtections(Owner owner, CandidateCombatEffectInstance instance, CandidateCombatEffectProgram program)
    {
        foreach (var command in program.DeathProtections)
        {
            if (command.ChildId != 0)
            {
                var child = programs(command.ChildId);
                if (child.Program is null || (command.DurationTenths == -1 ? child.Program.DirectGaps ?? child.Program.Gaps : child.Program.Gaps).Count != 0)
                    throw new Gap($"death-protection-child-unqualified/{command.ChildId}");
            }
            owner.DeathProtections.TryAdd((instance.InstanceId, command.SourceSlot),
                new(instance.InstanceId, instance.Definition.EffectId, command, command.Hits, checked(++owner.DeathProtectionSequence)));
        }
    }

    private CandidateEffectHealthResolution ResolveHealthChange(Work work, CombatEffectEntity target, uint current, uint maximum, long delta,
        CandidateIncomingDamageContext? incoming = null)
    {
        if (delta < 0 && incoming is not null)
            return ResolveIncomingDamage(work, target, current, maximum, checked((uint)-delta), incoming);
        return RecordHealthCut(work, target, current, maximum, ResolveHealthChangeCore(work, target, current, maximum, delta), incoming);
    }

    private CandidateEffectHealthResolution ResolveHealthChangeCore(Work work, CombatEffectEntity target, uint current, uint maximum, long delta)
    {
        if (maximum == 0) throw new Gap("effect-health-maximum-unavailable");
        var before = work.PreparedHealth.GetValueOrDefault(target, current);
        if (before == 0) return new(0, 0, 0, 0);
        if (delta >= 0)
        {
            var healed = checked((uint)Math.Min((long)uint.MaxValue, delta));
            var after = CombatHealthMath.Heal(before, maximum, healed).CurrentHp;
            work.PreparedHealth[target] = after;
            return new(before, after, 0, after > before ? after - before : 0);
        }
        var damage = AbsorbShieldDamage(work, target, checked((uint)-delta));
        damage = LimitHealthDamage(work, target, before, maximum, damage);
        var owner = work.Owners[target];
        foreach (var external in owner.External.Stacks.Where(p => p.Value != 0))
            if (owner.External.Program(external.Key, programs) is { DeathProtections.Count: > 0 })
                throw new Gap($"death-protection-external-counter-owner-unavailable/{external.Key}");
        var protection = owner.DeathProtections.Values.Where(s => s.RemainingHits > 0)
            .OrderByDescending(s => s.Sequence).FirstOrDefault();
        uint effect = 0;
        uint hp;
        // Local lethal-boundary policy includes exact lethal damage. V15's
        // A3D87A uses strict overkill; current tooltip promises one prevented death.
        if (damage >= before && protection is not null)
        {
            owner = work.Write(target);
            owner.DeathProtections[(protection.InstanceId, protection.Command.SourceSlot)] = protection with
                { RemainingHits = protection.RemainingHits - 1 };
            hp = Math.Max(1, checked((uint)((ulong)maximum * protection.Command.RecoveryPercent / 100)));
            effect = protection.EffectId;
            work.PreparedHealth[target] = hp;
            work.ShieldTransitionsStart ??= work.Changes.Count;
            if (protection.Command.ChildId != 0)
            {
                var child = ApplyRoot(work, new(protection.Command.ChildId, target, target, 1, 1,
                    protection.Command.DurationTenths), work.Now);
                if (!child.Accepted && !child.Suppressed) throw new Gap(child.Reason ?? "death-protection-child-refused");
            }
            if (protection.RemainingHits == 1)
                Cleanup(work, target, owner, owner.Effects.RemoveInstance(protection.InstanceId));
        }
        else hp = damage >= before ? 0 : before - damage;
        work.PreparedHealth[target] = hp;
        return new(before, hp, effect == 0 ? damage : hp < before ? before - hp : 0,
            hp > before ? hp - before : 0, effect);
    }

    private static void AddResolvedHealth(Work work, CombatEffectEntity caster, CombatEffectEntity target,
        int slot, uint effect, CandidateEffectHealthResolution health, CandidateEffectAttackContext? attack = null)
        => work.WorldActions.Add(new(health.Healing > 0 ? target : caster, target,
            new CandidateEffectResolvedHealthChange(slot, health.ProtectionEffectId == 0 ? effect : health.ProtectionEffectId,
                checked((int)((long)health.After - health.Before))) { CommittedAttack = attack, Resolution = health }));
}
