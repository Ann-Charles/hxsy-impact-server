namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    internal uint ReadGeneratedBiologySpellSource(CombatEffectEntity caster)
    {
        if (!TryControlOwner(caster, out var source) || source!.Actor.Kind != SceneActorKind.Biology
            || source.Summon is not null || source.Actor.OwnerActorId != 0 || !source.Actor.IsAlive
            || source.IsMovingInvulnerable || MapActorRetiring(source)
            || source.Placement?.MonsterSkills is null
            || source.Placement.TargetCombatProfile?.BiologyClientId != source.Actor.BiologyId
            || !BiologyCombatEffectsQualified(source, out _))
            throw new InvalidDataException("generated-biology-spell-current-npc-source-unavailable");
        return source.Actor.BiologyId;
    }

    internal IReadOnlyList<CombatEffectEntity> ReadGeneratedBiologySpellTargets(CombatEffectEntity caster,
        float radius, out ScenePoint center)
    {
        _ = ReadGeneratedBiologySpellSource(caster);
        if (!float.IsFinite(radius) || radius <= 0 || !TryControlOwner(caster, out var source))
            throw new InvalidDataException("generated-biology-spell-centered-radius-unqualified");
        center = source!.Actor.Position;
        var position = center;
        // Same published-player eligibility and sourced/local body-radius
        // policy as ordinary hostile biology skills; never substitute self.
        return actors.Values.Where(target => PlayerBusinessInterestEligible(target) && !target.IsMovingInvulnerable
                && ScenePlayerTargetSkillAreaPolicy.Contains(position, target.Actor.Position, radius, policy.PlayerAiRadius))
            .OrderBy(target => target.Actor.ActorId)
            .Select(target => new CombatEffectEntity(target.Actor.ActorId, target.Token!.Value)).ToArray();
    }

    internal CandidatePlayerTargetSkillDamageResult ResolveGeneratedBiologySpell(CurrentTargetedSkillDefinition spell,
        CombatEffectEntity caster, CombatEffectEntity target, PlayerBattleAttributeSnapshot sourceFrame,
        PlayerBattleAttributeSnapshot targetFrame, ICandidateOrdinaryMeleeRandom random,
        out uint hp, out uint maximum, out bool canReceiveDamage)
    {
        _ = ReadGeneratedBiologySpellSource(caster);
        if (!TryControlOwner(caster, out var source) || !TryControlOwner(target, out var victim)
            || !PlayerBusinessInterestEligible(victim!) || victim!.IsMovingInvulnerable
            || victim.CombatAuthority is not { MemoryOwnedHealth: true } || victim.CombatAuthorityFaulted
            || !EvaluateCombatQualification(victim.CombatAuthority.EffectsQualified)
            || sourceFrame is not { CanCalculateCombat: true, Core.Biology: { } biology }
            || targetFrame is not { CanCalculateCombat: true, Defensive: { } defensive, Core.MaxHp: > 0 })
            throw new InvalidDataException("generated-biology-spell-current-participants-or-frames-unqualified");
        hp = victim.Actor.CurrentHp;
        maximum = targetFrame.Core.MaxHp;
        canReceiveDamage = !victim.Actor.GmGodMode;
        var attacker = new CandidatePlayerSkillAttacker(checked((byte)source!.Actor.Level), checked((short)source.Actor.Level),
            biology.Attack, biology.Critical, biology.CriticalDamage, biology.HitRate, 0);
        return CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(attacker,
            new(checked((byte)defensive.Level), checked((short)defensive.Level), defensive.Defence, defensive.Dodge), spell.Damage,
            new(targetFrame, new(SkillElement: spell.Damage.Attribute, SkillGroup: spell.SpellGroup,
                AttackerCategory: source.Placement!.CombatClassification?.Category), epochUtc + elapsed),
            new(sourceFrame, new(SkillElement: spell.Damage.Attribute, SkillGroup: spell.SpellGroup,
                SkillWeaponMask: spell.WeaponMask, WeaponType: 0, TargetCategory: "hostile-player", TargetAttribute: 0),
                epochUtc + elapsed)), random);
    }

    private void RecordGeneratedBiologySpellCut(CandidateGeneratedBiologySpellCast cast,
        CandidateEffectAttackContext attack, SceneHealthChange health, uint castId)
    {
        if (attack.Outcome == CandidateOrdinaryMeleeOutcome.Critical
            && (health.ResolvedIncomingDamage ?? health.ActualDamage) > 0)
            QueueEquipmentCritical(cast.Caster, attack.Target, cast.Action.Definition.Damage.Attribute == 0);
        monsterSkillEvents.Enqueue(new(++monsterSkillSequence, elapsed, cast.Caster.ActorId, cast.Caster.Incarnation,
            new(attack.Target.ActorId, attack.Target.Incarnation), castId, cast.Action, cast.Aim,
            SceneOrdinaryCombatEventKind.CutCommitted, 0, attack.Outcome,
            checked((int)(health.ResolvedIncomingDamage ?? health.ActualDamage)), health));
        while (monsterSkillEvents.Count > CombatJournalLimit) monsterSkillEvents.Dequeue();
    }
}
