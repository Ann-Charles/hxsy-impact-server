using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record LocalSceneEntryPoint(uint NodeId, ScenePoint Position, string Provenance)
{
    public uint PositionKindCode { get; init; }
}

// Explicit local test entry policy. Current position keys/XY are resource data;
// choosing the first usable node is not an official born_area/gateway algorithm.
public sealed class ClientSceneEntryCatalog(ClientResourceCatalog resources)
{
    private readonly ClientScenePositionCatalog positions = new(resources);
    public LocalSceneEntryPoint Resolve(uint mapClientId, string sceneKey)
    {
        if (resources.GetSceneForMap(mapClientId) != sceneKey)
            throw new InvalidDataException($"Map {mapClientId}/{sceneKey}: entry resource identity differs.");
        var source = resources.GetSourceInfo(sceneKey + ".ini")
            ?? throw new InvalidDataException($"Map {mapClientId}/{sceneKey}: missing archived scene source.");
        var lookup = positions.Get(sceneKey);
        if (lookup.Positions.FirstOrDefault() is { } point)
            return new(point.Id, point.Position,
                $"local first-qualified-position policy; map={mapClientId}, {source.Name}, sha256={source.Sha256}, node={point.Id}, source_row={point.SourceRow}")
                { PositionKindCode = point.KindCode };
        throw new InvalidDataException($"Map {mapClientId}/{sceneKey}, source SHA256 {source.Sha256}: no qualified position; {string.Join(';', lookup.Diagnostics)}");
    }
}
