namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private sealed class EffectDamageRandom(Func<int, int> draw) : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int upperBound) => draw(upperBound);
    }

    private void ExecuteMultiStroke(Work work, CandidateEffectMultiStrokeCommand command,
        CombatEffectEntity caster, CombatEffectEntity target, CandidateCombatEffectInstance? parent)
    {
        if (publishingScene is null) throw new Gap("multi-stroke-scene-owner-unavailable");
        var attack = work.AttackContext ?? throw new Gap("multi-stroke-attack-context-unavailable");
        if (attack.Caster != caster || attack.Target != target)
            throw new Gap("multi-stroke-attack-context-participant-mismatch");
        if (!attack.CanReceiveDamage || attack.Outcome == CandidateOrdinaryMeleeOutcome.Miss || attack.HpAfter == 0) return;
        var amounts = CombatDamageCalculator.Resolve(new MultiStrokeDamageRequest(attack.ResolvedDamage,
            parent?.Stack ?? 1, command.Parts), new EffectDamageRandom(Draw));
        var hp = Math.Min(attack.HpAfter, work.AttackHealth.GetValueOrDefault(target, attack.HpAfter));
        foreach (var amount in amounts)
        {
            var maximum = publishingScene is SharedSceneInstance scene ? scene.ReadEffectHealth(target).Maximum
                : throw new Gap("multi-stroke-health-scene-unavailable");
            var health = ResolveHealthChange(work, target, hp, maximum, -(long)amount, new(caster, command.EffectId, command.SourceSlot, false));
            hp = health.After;
            AddResolvedHealth(work, caster, target, command.SourceSlot, command.EffectId, health);
        }
        work.AttackHealth[target] = hp;
    }
}
