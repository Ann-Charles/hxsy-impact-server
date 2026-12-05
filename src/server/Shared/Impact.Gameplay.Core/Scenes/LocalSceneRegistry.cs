using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record LocalSceneWorld(ushort MapClientId, SceneMapData? Map, ZoneSceneDefinition Definition,
    ScenePoint? LandingPoint);

// Worlds are keyed by original map and explicit local instance identity.
// Ordinary travel uses shared instance0; AcceptTPA uses a character instance.
// Official party/channel admission remains a separate, unmapped policy.
public sealed class LocalSceneRegistry
{
    private readonly ConcurrentDictionary<(ushort Map, long Instance), Lazy<LocalSceneWorld>> worlds = new();
    private readonly Func<ushort, long, LocalSceneWorld> create;
    private readonly bool fixedWorld;
    private readonly object questRunGate = new();
    private readonly int maximumQuestRunInstances;
    private readonly Dictionary<(ushort Map, long Instance), (long Character, Guid? Source)> questRunSources = new();
    private PlayerTeamMemberships? teamMemberships;

    public void BindTeamMemberships(PlayerTeamMemberships memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        var existing = Interlocked.CompareExchange(ref teamMemberships, memberships, null);
        if (existing is not null && !ReferenceEquals(existing, memberships))
            throw new InvalidOperationException("Scene registry already has a team authority.");
        foreach (var world in Loaded) world.Definition.World.BindTeamMemberships(memberships);
    }
    public ushort DefaultMapClientId { get; }
    public IReadOnlyList<LocalSceneWorld> Loaded => worlds.Values.Where(v => v.IsValueCreated).Select(v => v.Value).ToArray();

    public LocalSceneRegistry(ushort defaultMapClientId, Func<uint, SceneMapData?> load,
        Func<SceneMapData, ScenePoint?> landing, Func<SceneMapData, SceneActivityPolicy?>? activities = null,
        TimeProvider? clock = null, Action<string>? log = null,
        Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? monsterSkills = null,
        Func<LocalScenePolicy>? runtimePolicy = null, int maximumQuestRunInstances = 512)
    {
        if (defaultMapClientId == 0) throw new ArgumentOutOfRangeException(nameof(defaultMapClientId));
        if (maximumQuestRunInstances is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumQuestRunInstances));
        this.maximumQuestRunInstances = maximumQuestRunInstances;
        DefaultMapClientId = defaultMapClientId;
        create = (id, instance) =>
        {
            var map = load(id) ?? throw new InvalidDataException($"Map {id}: current canonical scene resource is unavailable.");
            if (map.MapClientId != id || string.IsNullOrWhiteSpace(map.SceneKey))
                throw new InvalidDataException($"Map {id}: catalog identity differs from the requested original map key.");
            var point = landing(map);
            if (point is { } p && !ValidPosition(p)) throw new InvalidDataException($"Map {id}/{map.SceneKey}: landing coordinates do not fit current movement wire.");
            var definition = SceneDefinitionFactory.CreateSharedScene(map, clock, activities: activities?.Invoke(map), monsterSkills: monsterSkills, runtimePolicy: runtimePolicy, instanceId: instance);
            log?.Invoke($"scene loaded: map={id}, scene={map.SceneKey}, placements={definition.PlacementCount}, actors={definition.World.Snapshot().Actors.Count}, generators={definition.World.CandidateGeneratorPlacementCount}, pendingHooks={definition.World.DeferredGeneratorHookCount}, deferred={definition.DeferredPlacementCount}");
            return new(id, map, definition, point);
        };
    }

    private LocalSceneRegistry(LocalSceneWorld world)
    {
        maximumQuestRunInstances = 512;
        DefaultMapClientId = world.MapClientId;
        fixedWorld = true;
        create = (id, instance) => id == world.MapClientId && instance == world.Definition.World.Key.InstanceId
            ? world : throw new InvalidDataException($"Map {id}/instance{instance}: no catalog-backed world resolver is configured.");
    }

    public static LocalSceneRegistry Fixed(SceneMapData? map, TimeProvider? clock, SceneActivityPolicy? activities) =>
        new(new(checked((ushort)(map?.MapClientId ?? 2)), map,
            SceneDefinitionFactory.CreateSharedScene(map, clock, activities: activities),
            map is null or { MapClientId: 2 } ? new(466.198f, 437.207f) : null)); // Existing isolated local landing policy.

    public LocalSceneWorld Get(ushort mapClientId, long instanceId = 0)
    {
        if (mapClientId == 0) throw new InvalidDataException("Map 0 is not a current map identity.");
        if (instanceId < 0) throw new InvalidDataException("Invalid local scene instance.");
        if (ClientQuestSceneEventCatalog.IsQuestRunInstance(instanceId))
            lock (questRunGate)
            {
                // Retain the current run for a normal saved-instance relog.
                // There is no TTL/poll or silent replacement by an older room.
                // Until complete cold-world eviction is defined, fail explicitly
                // at this bounded cache rather than accumulating worlds forever.
                RequireQuestRunCapacity((mapClientId, instanceId));
                return GetCore(mapClientId, instanceId);
            }
        return GetCore(mapClientId, instanceId);
    }

    // The compact numeric namespace is never itself an ownership proof.
    // Every actual new transport retains its full source/owner alongside it.
    // A saved checkpoint without an outbox may restore its owner, but a later
    // transport cannot claim that unknown old source or a hash collision.
    public void BindQuestRunSource(ushort map, long instance, long character, Guid? source)
    {
        if (!ClientQuestSceneEventCatalog.IsQuestRunInstance(instance)) return;
        if (map == 0 || character <= 0 || source == Guid.Empty)
            throw new InvalidDataException("Quest script run binding lost its exact owner/source.");
        lock (questRunGate)
        {
            var key = (map, instance);
            if (questRunSources.TryGetValue(key, out var prior))
            {
                if (prior.Character != character || source is { } actual && prior.Source != actual)
                    throw new InvalidDataException("Quest script run compact namespace collided with another fixed owner/source.");
                return;
            }
            RequireQuestRunCapacity(key);
            questRunSources.Add(key, (character, source));
        }
    }

    private void RequireQuestRunCapacity((ushort Map, long Instance) key)
    {
        if (!worlds.ContainsKey(key) && !questRunSources.ContainsKey(key)
            && worlds.Keys.Where(value => ClientQuestSceneEventCatalog.IsQuestRunInstance(value.Instance))
                .Concat(questRunSources.Keys).Distinct().Count() >= maximumQuestRunInstances)
            throw new IOException($"Quest script run scene cache capacity reached ({maximumQuestRunInstances}); original source must remain pending.");
    }

    private LocalSceneWorld GetCore(ushort mapClientId, long instanceId)
    {
        var key = (mapClientId, instanceId);
        var lazy = worlds.GetOrAdd(key, id => new(() => create(id.Map, id.Instance), LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            var world = lazy.Value;
            if (teamMemberships is { } memberships) world.Definition.World.BindTeamMemberships(memberships);
            return world;
        }
        catch
        {
            // A failed load is diagnostic and retryable; no partially built world is published.
            ((ICollection<KeyValuePair<(ushort Map, long Instance), Lazy<LocalSceneWorld>>>)worlds).Remove(new(key, lazy));
            throw;
        }
    }

    public LocalSceneWorld Select(CharacterLocation? saved)
    {
        if (saved is null || fixedWorld) return Get(DefaultMapClientId);
        saved.Validate();
        var world = Get(saved.MapClientId, saved.InstanceId);
        if (!saved.BelongsTo(world.MapClientId, world.Definition.World.Key) || !ValidPosition(saved.Position))
            throw new InvalidDataException($"Saved map {saved.MapClientId}/{saved.SceneKey}/instance{saved.InstanceId}: no matching admitted local world or valid coordinates.");
        return world;
    }

    public static bool ValidPosition(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y)
        && point.X >= 0 && point.Y >= 0 && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;
}
