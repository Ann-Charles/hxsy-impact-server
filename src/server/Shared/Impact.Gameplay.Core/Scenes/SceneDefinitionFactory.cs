using System.Collections.ObjectModel;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// One source for catalog-backed scene construction; applications own their instances.
public static class SceneDefinitionFactory
{
    public static ZoneSceneDefinition CreateSharedScene(SceneMapData? map, TimeProvider? timeProvider = null,
        LocalScenePolicy? policy = null, ICandidateOrdinaryMeleeRandom? combatRandom = null,
        SceneActivityPolicy? activities = null, Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? monsterSkills = null,
        Func<LocalScenePolicy>? runtimePolicy = null, long instanceId = 0)
    {
        var effectivePolicy = policy ?? new LocalScenePolicy();
        var placements = new List<LocalScenePlacement>();
        var activityPlacements = new List<SceneActivityPlacement>();
        var appearances = new Dictionary<uint, ZoneScenePresentation>();
        var decisions = new List<ScenePlacementDecision>();
        var patrolPlacementCount = 0;
        var sources = map?.Biology ?? [];
        var lifecycles = map is null ? new Dictionary<uint, SceneGeneratorLifecycle>() : CandidateSceneGeneratorLifecycle.QualifyPopulation(map);
        var ambiguous = sources.Where(row => row.ClientId is not null)
            .GroupBy(row => row.ClientId!.Value).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        foreach (var source in sources)
        {
            if (source.ClientId is not { } key || ambiguous.Contains(key)
                || source.BiologyClientId is 0 or > ushort.MaxValue
                || LocalSceneAppearance.SelectModel(source.Definition) is not { } model)
                continue;
            var decision = ScenePlacementPolicy.Evaluate(source);
            decisions.Add(decision);
            var lifecycle = lifecycles.GetValueOrDefault(key);
            if (!decision.SpawnEligible && lifecycle is null) continue;
            var route = SceneEntityPackets.SupportsMovement ? lifecycle?.Patrol
                ?? (decision.PatrolEligible ? LocalScenePatrol.ReadRoute(source.Patrol) : null) : null;
            // The movement message has unsigned 1/16-unit coordinates; unsupported routes remain static.
            if (!Movable(new(source.X, source.Y)) || route?.Slots.Any(slot => !Movable(slot.Position)) == true) route = null;
            var interaction = LocalSceneInteraction.FromDefinition(source.Definition);
            var patrolEnabled = (decision.PatrolEligible || lifecycle?.Patrol is not null) && route is { Slots.Count: > 0 };
            if (patrolEnabled) patrolPlacementCount++;
            var skillProfile = monsterSkills?.Invoke(source.Definition);
            var placement = CreateBiologyPlacement(source, key, route, patrolEnabled, lifecycle, skillProfile);
            if (activities?.GetBinding(source) is { } activity)
                activityPlacements.Add(new(activity.ActivityKey, placement));
            else placements.Add(placement);
            appearances.Add(key, new(model.PictureId, interaction, patrolEnabled, placement.DeathCleanupProfile is not null)
                { BirthPresentation = lifecycle?.BirthPresentation, IdleMotion = lifecycle?.IdleMotion, ModelScale = model.Scale });
        }
        var world = new SharedSceneInstance(new(map?.SceneKey ?? "S002", instanceId), placements, timeProvider, effectivePolicy, combatRandom,
            map?.Collision, map?.CollisionIssue, runtimePolicy);
        if (map is not null) world.ConfigureSceneScripts(map);
        if (activities is not null) world.ConfigureActivities(activities, activityPlacements);
        var definition = new ZoneSceneDefinition(world, effectivePolicy, new ReadOnlyDictionary<uint, ZoneScenePresentation>(appearances),
            sources.Count - placements.Count - activityPlacements.Count, patrolPlacementCount, decisions, monsterSkills, runtimePolicy);
        foreach (var source in sources) definition.RegisterDefinition(source.Definition);
        return definition;
    }

    internal static LocalScenePlacement CreateBiologyPlacement(SceneBiologyPlacement source, uint key,
        ScenePatrolRoute? route, bool patrolEnabled, SceneGeneratorLifecycle? lifecycle, SceneMonsterSkillProfile? skillProfile)
    {
        var aiProfile = Movable(new(source.X, source.Y))
            ? SceneOrdinaryAiProfileFactory.CreateForPlacement(source, skillPursuit: skillProfile?.Actions.Count > 0) : null;
        var cleanup = SceneBiologyDeathCleanupProfile.Create(source.Definition, allowToolTargets: true)
            ?? (lifecycle?.NonCombatScriptActor == true ? new SceneBiologyDeathCleanupProfile(false) : null);
        return new(key, source.BiologyClientId, new(source.X, source.Y),
            route is null ? null : Array.AsReadOnly(route.Slots.Select(slot => slot.Position).ToArray()),
            LocalSceneInteraction.FromDefinition(source.Definition).IsOffensiveTarget,
            source.Definition.TemplateMaxHp, source.Definition.TemplateLevel,
            PatrolEnabled: patrolEnabled, PatrolRoute: route,
            WalkSpeed: source.Definition.CandidateAiMovement?.WalkSpeed,
            RunSpeed: source.Definition.CandidateAiMovement?.RunSpeed,
            AiProfile: aiProfile, DeathCleanupProfile: cleanup,
            AutomaticCombatProfile: SceneAutomaticOrdinaryAttackProfile.Create(source.Definition, aiProfile),
            GeneratorProfile: source.ClientId is null || cleanup is null ? null : CandidateSceneGeneratorProfile.Create(source, allowToolTargets: true, lifecycle: lifecycle),
            BodyRadius: SceneBiologyPlayerCombatProfile.GetBodyRadius(source.Definition),
            CombatClassification: SceneBiologyCombatClassification.Create(source.Definition),
            TargetTemplateAttribute: source.Definition.TemplateAttribute)
        { GeneratorLifecycle = lifecycle, MonsterSkills = skillProfile,
            TargetCombatProfile = SceneBiologyPlayerCombatProfile.TryCreate(source.Definition, out var combat, out _) ? combat : null,
            // V15 ISpell AA2BE6/AA2BED consumes template flags bit18. Current
            // original12 is uint64; no category or individual biology whitelist.
            Gatherable = LocalSceneInteraction.IsGatherable(source.Definition) };
    }


    private static bool Movable(ScenePoint point) => point.X >= 0 && point.Y >= 0
        && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;
}
