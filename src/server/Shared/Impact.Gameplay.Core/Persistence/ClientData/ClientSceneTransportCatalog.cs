using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record SceneTransportDestination(ushort MapId, string SceneKey, uint AreaId, ScenePoint Position, uint EntryEventId);
public sealed record SceneTransportLookup(SceneTransportDestination? Destination, string? Diagnostic);

// Current normal_area -> event_area association. A deterministic centre is an
// explicit local landing policy; neither a GM fallback nor a mission-ID override.
public sealed class ClientSceneTransportCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<(uint Map, uint Area), SceneTransportLookup> cache = new();
    public SceneTransportLookup Get(uint map, uint area) => cache.GetOrAdd((map, area), Load);
    private SceneTransportLookup Load((uint Map, uint Area) key)
    {
        SceneTransportLookup Reject(string reason) => new(null, $"map={key.Map},area={key.Area}:{reason}");
        if (key.Map is 0 or > ushort.MaxValue || key.Area == 0 || resources.GetSceneForMap(key.Map) is not { } scene)
            return Reject("missing-current-map");
        var areas = resources.GetSceneSection(scene, "normal_area")
            .Where(r => r.Fields.Length == 3 && uint.TryParse(r.Fields[ClientSceneCoreFieldEvidence.NormalAreaIdIndex],
                NumberStyles.None, CultureInfo.InvariantCulture, out var areaId) && areaId == key.Area).ToArray();
        if (areas.Length != 1 || !uint.TryParse(areas[0].Fields[ClientSceneCoreFieldEvidence.NormalAreaGeometryIndex],
            NumberStyles.None, CultureInfo.InvariantCulture, out var geometryId)) return Reject("missing-or-ambiguous-normal-area-reference");
        var geometry = resources.GetSceneSection(scene, "event_area").Where(r => r.Fields.Length == 9
            && r.Fields[ClientSceneCoreFieldEvidence.AreaKindIndex] == "NORMAL" && r.ClientId == geometryId).ToArray();
        if (geometry.Length != 1 || geometry[0].Fields.Length != 9 || geometry[0].Fields[ClientSceneCoreFieldEvidence.AreaKindIndex] != "NORMAL"
            || !Coordinate(geometry[0].Fields[ClientSceneCoreFieldEvidence.AreaXIndex], out var x)
            || !Coordinate(geometry[0].Fields[ClientSceneCoreFieldEvidence.AreaYIndex], out var y)) return Reject("missing-or-ambiguous-normal-area-geometry");
        // Current 1411FDB00 -> SceneData144 and 1403C63E0 match record4 as
        // area ID, then record8 as NORMAL geometry key. The editor row key is
        // not the entry event ID; Gateway owns event dispatch separately.
        return new(new((ushort)key.Map, scene, key.Area, new(x, y), 0), null);
    }
    private static bool Coordinate(string text, out float value) => float.TryParse(text,
        NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value)
        && value >= 0 && value <= ushort.MaxValue / 16f;
}
