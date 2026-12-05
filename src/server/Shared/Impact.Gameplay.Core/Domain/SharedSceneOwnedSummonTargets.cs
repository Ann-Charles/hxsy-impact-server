namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private IReadOnlyList<CombatEffectEntity> ReadOwnedSummonAreaTargets(Entry source, Entry primary,
        CurrentTargetedSkillDefinition definition, ScenePoint origin, ScenePoint aim)
    {
        if (SceneMonsterSkillAction.IsOwnedCenteredUtilityDefinition(definition))
        {
            using var admission = teamMemberships.EnterAdmission();
            // The actual pet, not its owner's distant position, is this
            // mode3 cast's center. Only current living player leases qualify.
            return FriendlyRecipients(source, definition.AreaShapeExtent);
        }
        if (SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(definition))
            return ReadTriggeredAreaTargets(Entity(source), definition.AreaShapeExtent);
        if (!SceneMonsterSkillAction.IsOwnedTargetAreaDefinition(definition))
            throw new InvalidDataException("owned-summon-target-area-definition-unqualified");
        // Share the ordinary player geometry policy: target-centered circle,
        // source-to-primary line and sourced cone. No new per-skill dimensions.
        var area = new ScenePlayerTargetSkillAreaPolicy(definition.AreaShapeExtent,
            new Dictionary<uint, CandidatePlayerMeleeTarget>(), _ => true, "Owned summon current spell/common area policy")
        { ShapeMode = definition.AreaShapeMode, ForwardRange = definition.MaximumRange };
        return actors.Values.Where(victim => victim.Actor.Kind == SceneActorKind.Biology && victim.Actor.IsAlive
                && victim.Actor.IsOffensiveTarget && !victim.IsMovingInvulnerable && !MapActorRetiring(victim)
                && victim.Placement?.BodyRadius is { } body && victim.Placement.TargetCombatProfile is not null
                && victim.Placement.TargetTemplateAttribute is { NativeCode: <= 6 }
                && area.Contains(origin, aim, victim.Actor.Position, body))
            .OrderBy(victim => victim.Actor.ActorId).Select(Entity).ToArray();
    }
}
