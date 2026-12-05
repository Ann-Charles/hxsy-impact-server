using System.Globalization;

namespace Impact.Server.Domain;

// Source ordinals are mapped by the Impact .58 V8 scene reader at 0x1411FE550.
// Business meanings below are V15 candidates, not recovered Impact scheduling.
public sealed record SceneSpawnDefinition(int? SceneVersion, int SourceFieldCount,
    int? MaximumAmount, int? RebornSeconds, int? TimedLifetimeSeconds, int? InitialActivation,
    IReadOnlyList<int> UnsupportedEligibilityColumns, bool HasEventHooks)
{
    public bool SupportsLayout => (SceneVersion is 6 or 7 && SourceFieldCount == 29)
        || (SceneVersion == 8 && SourceFieldCount == 30);

    public static SceneSpawnDefinition FromSource(IReadOnlyList<string> fields, int? sceneVersion)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (!((sceneVersion is 6 or 7 && fields.Count == 29) || (sceneVersion == 8 && fields.Count == 30)))
            return new(sceneVersion, fields.Count, null, null, null, null, [], false);
        // Eligibility parameters are unimplemented, so nonzero or malformed values
        // cannot become unconditional actors. Event hooks (28/29) are independent:
        // they may run on interaction and do not by themselves disable basic birth.
        int[] eligibilityColumns = fields.Count == 30 ? [17, 18, 19, 20, 21, 22, 30] : [17, 18, 19, 20, 21, 22];
        var unsupported = eligibilityColumns.Where(column => Integer(fields[column - 1]) != 0).ToArray();
        return new(sceneVersion, fields.Count, Integer(fields[3]), Integer(fields[4]),
            Integer(fields[12]), Integer(fields[13]), Array.AsReadOnly(unsupported),
            fields[27] is not ("" or "0") || Integer(fields[28]) != 0);
    }

    private static int? Integer(string raw) => int.TryParse(raw, NumberStyles.AllowLeadingSign,
        CultureInfo.InvariantCulture, out var value) ? value : null;
}

public enum SceneSpawnDisposition
{
    BasicPlacement,
    UnsupportedLayout,
    InvalidDefinition,
    InitiallyInactive,
    TimedLifetimeUnimplemented,
    EligibilityConditionUnimplemented
}

public enum ScenePatrolDisposition
{
    CandidateMonsterPatrol,
    SpawnSuppressed,
    StaticInteractionType,
    UnknownInteractionType,
    NoSupportedRoute
}

public sealed record ScenePlacementDecision(bool SpawnEligible, bool PatrolEligible,
    SceneSpawnDisposition SpawnDisposition, ScenePatrolDisposition PatrolDisposition, string Detail);

public static class ScenePlacementPolicy
{
    public static ScenePlacementDecision Evaluate(SceneBiologyPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var spawn = placement.SpawnDefinition;
        if (spawn is null || !spawn.SupportsLayout)
            return Suppress(SceneSpawnDisposition.UnsupportedLayout,
                "Birth eligibility requires a mapped Impact V6/V7 (29 columns) or V8 (30 columns) definition.");
        if (spawn.MaximumAmount is not > 0 || spawn.RebornSeconds is not >= 0
            || spawn.TimedLifetimeSeconds is not >= 0 || spawn.InitialActivation is not (0 or 1))
            return Suppress(SceneSpawnDisposition.InvalidDefinition,
                "Birth quantity, rebirth delay, lifetime or initial activation is invalid or unsupported.");
        if (spawn.InitialActivation == 0)
            return Suppress(SceneSpawnDisposition.InitiallyInactive,
                "Source column 14 is zero; local initial activation is withheld pending an explicit event/scheduler.");
        if (spawn.UnsupportedEligibilityColumns.Count > 0)
            return Suppress(SceneSpawnDisposition.EligibilityConditionUnimplemented,
                "Unimplemented eligibility parameters in source columns "
                + string.Join(',', spawn.UnsupportedEligibilityColumns) + ".");
        if (spawn.TimedLifetimeSeconds > 0)
            return Suppress(SceneSpawnDisposition.TimedLifetimeUnimplemented,
                "Source column 13 requires a timed lifetime consumer; it cannot become a permanent actor.");

        var interaction = LocalSceneInteraction.FromDefinition(placement.Definition);
        if (interaction.Type == 0 || interaction.Type > 13)
            return new(true, false, SceneSpawnDisposition.BasicPlacement,
                ScenePatrolDisposition.UnknownInteractionType, "Unknown interaction type remains stationary.");
        // type2 is attackable object data; an offensive-target flag never starts AI.
        // Current type5 mapping plus a supported route is a limited local candidate.
        // NPC routes also serve player map lookup and do not prove NPC AI activation.
        if (interaction.Type != 5)
            return new(true, false, SceneSpawnDisposition.BasicPlacement,
                ScenePatrolDisposition.StaticInteractionType,
                "Interaction type " + interaction.Type + " has no mapped autonomous patrol activation.");
        var route = LocalScenePatrol.ReadRoute(placement.Patrol);
        if (!LocalScenePatrol.SupportsPatrol(route))
            return new(true, false, SceneSpawnDisposition.BasicPlacement,
                ScenePatrolDisposition.NoSupportedRoute,
                route is { Slots.Count: > 0 }
                    ? "Route mode " + route.Mode + " is outside the mapped 0..6 control flows or has invalid fields."
                    : "No valid current route slots are available.");
        return new(true, true, SceneSpawnDisposition.BasicPlacement,
            ScenePatrolDisposition.CandidateMonsterPatrol,
            "Mapped monster type and mode " + route!.Mode + " enable the local patrol candidate; events remain pending external mapping.");
    }

    private static ScenePlacementDecision Suppress(SceneSpawnDisposition reason, string detail) =>
        new(false, false, reason, ScenePatrolDisposition.SpawnSuppressed, detail);
}
