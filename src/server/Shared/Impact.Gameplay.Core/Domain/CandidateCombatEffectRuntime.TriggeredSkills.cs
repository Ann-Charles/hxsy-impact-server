namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private static bool IsExpectedTriggeredRootRefusal(CandidateEffectMutation mutation)
        => mutation.Suppressed || mutation.Reason is "spell-root-probability-not-passed" or "spell-root-refused-after-roll"
            or "effect-level-below-existing" or "effect-definition-rejects-repeat" or "effect-conflict-has-higher-priority-or-level";

    private CandidateEffectAttackContext ExecuteTriggeredPlayerAttack(Work work, SharedSceneInstance scene,
        CurrentTargetedSkillDefinition spell, CombatEffectEntity caster, CombatEffectEntity target, int slot,
        PlayerBattleAttributeSnapshot sourceFrame)
    {
        var inheritedHp = work.AttackContext?.Target == target ? work.AttackContext.HpAfter : (uint?)null;
        var knownHp = work.AttackHealth.GetValueOrDefault(target, inheritedHp ?? uint.MaxValue);
        if (knownHp == 0) return new(caster, target, 0, CandidateOrdinaryMeleeOutcome.Hit, 0);
        var targetState = work.Owners[target];
        var targetFrame = scene.PreviewCombatAttributes(target, AttributeSources(targetState))
            ?? throw new Gap("triggered-player-target-frame-unavailable");
        var damage = scene.ResolveTriggeredPlayerSkill(spell, caster, target, sourceFrame, targetFrame,
            AttributeState(targetState), new EffectDamageRandom(Draw), out var liveHp, out var canReceiveDamage);
        var hp = Math.Min(liveHp, knownHp);
        var amount = !canReceiveDamage || damage.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? 0 : damage.ResolvedDamage;
        var health = ResolveHealthChange(work, target, hp, targetFrame.Core?.MaxHp ?? scene.ReadEffectHealth(target).Maximum, -(long)amount,
            new(caster, spell.SkillId, slot));
        hp = health.After;
        work.AttackHealth[target] = hp;
        // Common prepared HP action: damage and shield decisions are already
        // frozen. The scene publishes this cut together with marker removal,
        // linked effects and any 2215/1031 hits, without another RNG draw.
        var attack = new CandidateEffectAttackContext(caster, target, damage.ResolvedDamage, damage.Outcome, hp)
        {
            CanReceiveDamage = canReceiveDamage, ActualDamage = checked((int)health.Damage),
            SpellSource = spell, SkillOrigin = work.SkillOrigin ?? CandidateEffectSkillOrigin.From(work.SpellSource),
            ReferenceLevel = spell.FormulaKey, OutgoingProcDepth = work.AttackContext?.OutgoingProcDepth ?? 0
        };
        AddResolvedHealth(work, caster, target, slot, spell.SkillId, health, attack);
        return attack;
    }
}
