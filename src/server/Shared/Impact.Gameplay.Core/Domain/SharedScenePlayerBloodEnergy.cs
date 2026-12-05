namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private void ApplyPlayerBloodEnergyHits(CandidateCombatEffectExecution execution,
        ScenePlayerTargetSkillProfile profile, CombatEffectEntity caster, CombatEffectEntity target,
        CandidateEffectAttackContext attack)
        => ApplyPlayerBloodEnergyHits(execution, profile.Definition, profile.BloodEnergySpell, caster, target, attack);

    private void ApplyPlayerBloodEnergyHits(CandidateCombatEffectExecution execution,
        CurrentTargetedSkillDefinition definition, CandidateBloodEnergySpell? spell,
        CombatEffectEntity caster, CombatEffectEntity target, CandidateEffectAttackContext attack)
    {
        if (spell is null || attack.HpAfter == 0 || !attack.CanReceiveDamage
            || attack.Outcome == CandidateOrdinaryMeleeOutcome.Miss) return;
        var resource = execution.ProfessionResource(caster);
        if (resource is null || (resource.ClassMask & 131072) == 0)
            throw new InvalidDataException("blood-energy-hit-resource-owner-unavailable");
        if ((resource.Forms & 128) == 0) return;
        var level = execution.ReadPlayerAttributes(caster)?.Core?.Level
            ?? throw new InvalidDataException("blood-energy-hit-source-level-unavailable");
        var result = execution.ApplyBatch(spell.HitEffects.Select(choice =>
            new CandidateCombatEffectApplication(choice.EffectId, caster, target, checked((ushort)level), 1, choice.DurationTenths)
            { SpellSource = definition, AttackContext = attack }));
        if (!result.Accepted) throw new InvalidDataException(result.Reason ?? "blood-energy-hit-effect-unavailable");
    }
}
