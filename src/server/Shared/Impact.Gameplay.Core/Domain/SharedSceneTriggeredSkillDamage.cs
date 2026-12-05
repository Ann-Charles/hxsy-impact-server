namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    internal IReadOnlyList<CombatEffectEntity> ReadTriggeredAreaTargets(CombatEffectEntity caster, float radius)
    {
        if (!TryControlOwner(caster, out var source) || !float.IsFinite(radius) || radius <= 0)
            throw new InvalidDataException("triggered-area-source-or-radius-unqualified");
        return actors.Values.Where(victim => victim.Actor.Kind == SceneActorKind.Biology && victim.Actor.IsAlive
            && victim.Actor.IsOffensiveTarget && !victim.IsMovingInvulnerable && !MapActorRetiring(victim)
            && victim.Placement?.BodyRadius is { } body && victim.Placement.TargetCombatProfile is not null
            && victim.Placement.TargetTemplateAttribute is { NativeCode: <= 6 }
            && ScenePlayerTargetSkillAreaPolicy.Contains(source!.Actor.Position, victim.Actor.Position, radius, body))
            .OrderBy(victim => victim.Actor.ActorId).Select(victim => new CombatEffectEntity(victim.Actor.ActorId, victim.Incarnation)).ToArray();
    }
    // 1999 linked player damage uses the same calculator as admitted casts and
    // fields. Exact staged frames and RNG belong to the caller's Runtime work.
    internal CandidatePlayerTargetSkillDamageResult ResolveTriggeredPlayerSkill(CurrentTargetedSkillDefinition spell,
        CombatEffectEntity caster, CombatEffectEntity target, PlayerBattleAttributeSnapshot sourceFrame,
        PlayerBattleAttributeSnapshot targetFrame, CandidateEffectAttributeSnapshot nativeTarget,
        ICandidateOrdinaryMeleeRandom random, out uint hp, out bool canReceiveDamage)
    {
        if (!TryControlOwner(caster, out var source) || !TryControlOwner(target, out var victim)
            || source!.Actor.Kind != SceneActorKind.Player || victim!.Actor.Kind != SceneActorKind.Biology
            || !source.Actor.IsAlive || !victim.Actor.IsAlive || !victim.Actor.IsOffensiveTarget || victim.IsMovingInvulnerable
            || victim.Placement?.TargetCombatProfile is not { } combat
            || victim.Placement.TargetTemplateAttribute is not { NativeCode: <= 6 } template
            || sourceFrame is not { CanCalculateCombat: true, Core.MainSkillAttack: not null }
            || targetFrame is not { CanCalculateCombat: true }
            || spell.TargetMode is not (0 or 4) || spell.AreaShapeMode != 0 || spell.Damage.Attribute is < 0 or > 6)
            throw new InvalidDataException("triggered-player-skill-current-participants-or-frames-unqualified");
        var core = sourceFrame.Core!;
        var code = nativeTarget.Qualified
            ? nativeTarget.Resolve(new(ushort.MaxValue, false, null, true, template.NativeCode)).Code : template.NativeCode;
        hp = victim.Actor.CurrentHp; canReceiveDamage = !victim.Actor.GmGodMode;
        var damage = spell.Damage with { BackAttack = CandidateBackAttack.Qualify(spell,
            source.Actor.Position, victim.Actor.Position, HeadingDirection(victim, victim.Actor.Position)),
            ElementModifiers = new(false, 20, 0, 0, 300, 0, 0, 0,
            spell.Damage.Attribute != 0 && code == spell.Damage.Attribute, 25, 0, 0,
            "Current1999 target spell and template; local ordinary-element/V15 damage candidate") };
        return CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(
            new(checked((byte)source.Actor.Level), checked((short)source.Actor.Level), core.MainSkillAttack!.Value,
                core.Offensive!.Critical, checked((int)core.CriticalDamagePercent!), checked((int)core.HitRatePercent!), 0),
            combat.Attributes, damage, CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new(sourceFrame, new(SkillElement: damage.Attribute, SkillGroup: spell.SpellGroup,
                SkillWeaponMask: spell.WeaponMask, WeaponType: core.MainWeaponType,
                TargetCategory: victim.Placement.CombatClassification?.Category, TargetAttribute: template.NativeCode), epochUtc + elapsed),
            new(targetFrame, new(SkillElement: damage.Attribute, SkillGroup: spell.SpellGroup,
                AttackerCategory: "hostile-player"), epochUtc + elapsed)), random);
    }
}
