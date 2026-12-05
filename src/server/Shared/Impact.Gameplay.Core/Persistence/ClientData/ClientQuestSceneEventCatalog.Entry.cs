using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientQuestSceneEventCatalog
{
    // Admission owns the landing it will actually publish. Unrelated gateways
    // qualify when their exact crossing is produced, not before entering a map.
    public IReadOnlyList<SceneGateway> QualifyMissionEntry(uint mapId, ScenePoint landing,
        IReadOnlyDictionary<uint, SceneGeneratorState> generators)
    {
        var entries = Gateways.Get(mapId).Gateways.Where(gateway => !gateway.RequiresNativeActivation && gateway.Contains(landing)).ToArray();
        foreach (var gateway in entries)
        {
            var lookup = GetForMap(mapId, gateway.EventId);
            var graph = lookup.Graph ?? throw new InvalidDataException(
                $"Map destination entry event is unqualified: map={mapId},gateway={gateway.Id}: {lookup.Diagnostic}");
            var required = graph.Events.Values.SelectMany(program => program.Branches).SelectMany(SceneEventDependencies.Generators)
                .Distinct().Where(id => !generators.ContainsKey(id)).Order().ToArray();
            if (required.Length != 0)
                throw new InvalidDataException($"Map destination entry generator owners are unqualified: map={mapId},gateway={gateway.Id},placements={string.Join(',',required)}.");
        }
        return Array.AsReadOnly(entries);
    }
}
