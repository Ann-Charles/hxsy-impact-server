using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

namespace Impact.ClientData;

internal static class ServerDataCheck
{
    internal static object Read(ClientResourceCatalog resources)
    {
        var tables = new ClientDataCatalog(resources);
        var items = new ClientItemCatalog(tables, resources);
        var quest = new ClientQuestCatalog(resources).Get(3227)
            ?? throw new InvalidDataException("Initial mission is missing.");
        _ = items.GetItem(30274) ?? throw new InvalidDataException("Initial mission item is missing.");

        var zone = new ZoneSceneResources(resources, _ => { });
        zone.Scenes.PrepareSharedDefinitions();
        var world = zone.CreateRegistry(2, _ => null, () => new LocalScenePolicy()).Get(2);
        var map = world.Map ?? throw new InvalidDataException("Starting map is missing.");
        if (world.LandingPoint is null || map.Collision is null || map.Events.Count == 0 || map.Biology.Count == 0)
            throw new InvalidDataException($"Starting map Data is incomplete: {map.CollisionIssue}");
        var biologyId = map.Biology[0].BiologyClientId;
        if (!resources.GetMapsContainingBiology(biologyId).Contains(map.MapClientId))
            throw new InvalidDataException("Scene biology must link back to its original map.");
        var modelActions = resources.GetModelActions();
        var timings = new ClientCutsceneTimingCatalog(resources).Get("NewcutscenceEV_002_01");
        return new
        {
            Map = map.SceneKey, Placements = map.Biology.Count, Scenes = zone.Scenes.GetMapReferences().Count,
            Events = map.Events.Count, Quest = quest.Id, ModelActions = modelActions.Count(model => model.Lookup.Definition is not null),
            MallItems = items.ListableMallItems.Count, Cutscene = timings.Stem,
            FortuneSnapshots = new ClientFortuneBagCatalog(resources).GetSnapshots().Count
        };
    }
}
