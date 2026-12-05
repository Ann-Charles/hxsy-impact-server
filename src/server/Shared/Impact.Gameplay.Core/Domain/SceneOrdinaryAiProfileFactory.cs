namespace Impact.Server.Domain;

// Current source types/ordinals are independently mapped. Category/flag predicates
// below explicitly reuse V15 business meanings, not current wire bits or confirmed
// Impact server rules. The current local world has no MonsterGroup business.
public static class SceneOrdinaryAiProfileFactory
{
    public static SceneOrdinaryAiProfile? CreateForPlacement(SceneBiologyPlacement placement, bool skillPursuit = false)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var route = LocalScenePatrol.ReadRoute(placement.Patrol);
        // A malformed or unknown-mode route cannot become an ordinary actor.
        var explicitlyNoRoute = placement.Patrol is null && placement.PatrolClientKey is "" or "0" or "-1";
        if (!explicitlyNoRoute && !LocalScenePatrol.SupportsPatrol(route)) return null;
        if (route?.Slots.Any(slot => !Movable(slot.Position)) == true) return null;
        return Create(placement.Definition, skillPursuit);
    }

    public static SceneOrdinaryAiProfile? Create(SceneBiologyDefinition definition, bool skillPursuit = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (LocalSceneInteraction.FromDefinition(definition).Type is not (4 or 5)
            || !SceneBiologyDefinition.SupportsTemplateLevel(definition.ClientId)
            || definition.CandidateAiMovement is not { Runtime: { } runtime } movement
            || definition.TemplateCategory is not { } category
            || definition.TemplateFlags is not { } flags
            || definition.TemplateAttackRange is not { } range
            || definition.CandidateModelBounds is not { Kind: ModelBoundsKind.Biology } bounds)
            return null;
        // Keep-distance uses the shared V15 candidate controller and current collision map.
        // Special skills still need their independent execution qualification.
        var candidateFlags = new SceneOrdinaryAiCandidateFlags(
            DisableGuard: (flags & 0x4UL) != 0,
            GuardFromBirth: (flags & 0x800000000UL) != 0,
            NoAttack: (flags & 0x200UL) != 0,
            NoMeleeAttack: (flags & 0x8000000000UL) != 0,
            SkipReturnRecovery: (flags & 0x4000000000000UL) != 0);
        return new(movement.WalkSpeed, movement.RunSpeed, range, bounds.CandidateRadius,
            runtime.GuardRadius, category is 4 or 11 ? SceneOrdinaryAiGuardDefault.V15Boss75
                : SceneOrdinaryAiGuardDefault.V15Ordinary45,
            SceneOrdinaryAiReturnPolicy.GroupNoneBirth, candidateFlags)
        { KeepDistanceChance = runtime.KeepDistanceChance, KeepDistanceHpThresholds = runtime.PhaseHpThresholds };
    }

    private static bool Movable(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y)
        && point.X >= 0 && point.Y >= 0 && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;
}
