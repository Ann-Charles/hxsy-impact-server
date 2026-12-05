using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<string, IReadOnlyList<LocalScenePlacement>> activityPlacements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> activityOpen = new(StringComparer.Ordinal);
    private SceneActivityPolicy? activityPolicy;
    public int ActivityManagedPlacementCount => activityPlacements.Values.Sum(placements => placements.Count);
    public int InactiveActivityPlacementCount
    {
        get
        {
            lock (gate)
                return activityPlacements.Where(pair => !activityOpen.GetValueOrDefault(pair.Key)).Sum(pair => pair.Value.Count);
        }
    }

    // Called once by the scene compiler before a connection can register players.
    // Deferred activities have definitions but create no actors, AI or generators.
    public void ConfigureActivities(SceneActivityPolicy policy, IEnumerable<SceneActivityPlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(placements);
        var compiled = placements.ToArray();
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (activityPolicy is not null || actors.Values.Any(entry => entry.Actor.Kind == SceneActorKind.Player))
                throw new InvalidOperationException("Activity definitions must be configured once before the scene admits players.");
            if (compiled.Any(entry => !policy.ActivityKeys.Contains(entry.ActivityKey, StringComparer.Ordinal)
                || entry.Placement.BiologyId == 0 || !Finite(entry.Placement.Position))
                || compiled.Select(entry => entry.Placement.PlacementId).Distinct().Count() != compiled.Length
                || compiled.Any(entry => actors.Values.Any(actor => actor.Actor.PlacementId == entry.Placement.PlacementId)))
                throw new InvalidDataException("An activity placement is invalid, ambiguous or already registered as unconditional.");
            foreach (var group in compiled.GroupBy(entry => entry.ActivityKey, StringComparer.Ordinal))
                activityPlacements.Add(group.Key, Array.AsReadOnly(group.Select(entry => entry.Placement with
                {
                    PatrolPoints = entry.Placement.PatrolPoints is { } points ? Array.AsReadOnly(points.ToArray()) : null,
                    PatrolRoute = entry.Placement.PatrolRoute is { } route
                        ? route with { Slots = Array.AsReadOnly(route.Slots.ToArray()) } : null
                }).ToArray()));
            activityPolicy = policy;
            AdvanceActivities();
        }
    }

    public IReadOnlyDictionary<string, bool> ReadActivityStates()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            return new ReadOnlyDictionary<string, bool>(new Dictionary<string, bool>(activityOpen, StringComparer.Ordinal));
        }
    }

    private void AdvanceActivities()
    {
        if (activityPolicy is null) return;
        var current = activityPolicy.ReadOpenStates(timeProvider.GetUtcNow());
        foreach (var (key, placements) in activityPlacements)
        {
            var open = current.GetValueOrDefault(key);
            if (activityOpen.TryGetValue(key, out var previous) && previous == open) continue;
            activityOpen[key] = open;
            if (open)
            {
                foreach (var placement in placements)
                {
                    if (placement.GeneratorProfile is not null) { InitializeGenerator(placement); continue; }
                    var hp = placement.InitialMaxHp is > 0 ? placement.InitialMaxHp.Value : 1u;
                    var level = SceneBiologyDefinition.SupportsTemplateLevel(placement.BiologyId)
                        && placement.InitialLevel is > 0 ? (ushort)placement.InitialLevel.Value : (ushort)1;
                    var ai = placement.AiProfile is { } profile ? new SceneOrdinaryAiController(placement, profile, this.policy) : null;
                    var patrol = ai is null && placement.PatrolEnabled ? new ScenePatrolController(placement, this.policy) : null;
                    AddBiology(placement, level, hp, ai, patrol);
                }
            }
            else
            {
                var ids = placements.Select(placement => placement.PlacementId).ToHashSet();
                foreach (var id in ids)
                    if (generators.Remove(id, out var generator)) generator.Controller.Suspend();
                foreach (var entry in actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology
                    && ids.Contains(entry.Actor.PlacementId)).ToArray())
                {
                    entry.PendingAttack = null;
                    entry.PendingCleanup = null;
                    entry.Threats.Clear();
                    RemoveBiologyActor(entry);
                    biologyDeaths.Remove(entry.Actor.ActorId);
                }
                // Target plans bind incarnations and are pruned against this same registry.
                // AOI diff publishes the normal current Remove message on the next scene tick.
                version++;
            }
        }
    }
}
