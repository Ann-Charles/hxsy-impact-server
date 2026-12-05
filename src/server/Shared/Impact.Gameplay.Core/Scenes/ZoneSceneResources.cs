using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class ZoneSceneResources(ClientResourceCatalog resources, Action<string> log)
{
    public ClientSceneCatalog Scenes { get; } = new(resources);
    public ClientMonsterSkillCatalog MonsterSkills { get; } = new(resources, log);
    private readonly ClientSceneEntryCatalog entries = new(resources);

    public LocalSceneRegistry CreateRegistry(ushort defaultMapClientId,
        Func<SceneMapData, SceneActivityPolicy?> activities, Func<LocalScenePolicy> runtimePolicy)
        => new(defaultMapClientId, Scenes.GetMap, ResolveLanding, activities, log: log,
            monsterSkills: MonsterSkills.GetSceneProfile, runtimePolicy: runtimePolicy);

    private ScenePoint? ResolveLanding(SceneMapData map)
    {
        try { return entries.Resolve(map.MapClientId, map.SceneKey).Position; }
        catch (InvalidDataException error)
        {
            log($"Map landing unavailable: map={map.MapClientId}, scene={map.SceneKey}, reason={error.Message}; saved qualified coordinates remain usable.");
            return null;
        }
    }
}
