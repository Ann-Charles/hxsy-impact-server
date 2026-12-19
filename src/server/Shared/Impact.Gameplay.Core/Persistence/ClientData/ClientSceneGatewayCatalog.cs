using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.ClientData;

public sealed record SceneGateway(uint Id, ScenePoint Center, float Radius, uint EventId)
{
    public bool RequiresNativeActivation { get; init; }
    public bool FiresOnLeave { get; init; }
    public uint InteractionKeyRaw { get; init; }
    public uint SourceKindRaw { get; init; }
    public uint NativeReportId { get; init; }
    public bool MatchesNativeReport(uint id) => id == (NativeReportId == 0 ? EventId : NativeReportId);
    public bool Contains(ScenePoint point) => (point.X - Center.X) * (point.X - Center.X)
        + (point.Y - Center.Y) * (point.Y - Center.Y) <= Radius * Radius;
}
public sealed record SceneGatewayLookup(IReadOnlyList<SceneGateway> Gateways, IReadOnlyList<string> Diagnostics);

// Current resource layout and typed event-list lookup. Only the simple
// automatic enter/leave families qualify; other trigger modes retain diagnostics.
public sealed class ClientSceneGatewayCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<uint, SceneGatewayLookup> cache = new();
    public SceneGatewayLookup Get(uint map) => cache.GetOrAdd(map, Load);
    public SceneGateway QualifyNative(uint map, ScenePoint position, SceneGatewayActivation input,
        ClientQuestSceneEventCatalog events)
    {
        var candidates = Get(map).Gateways.Where(g => g.RequiresNativeActivation && g.MatchesNativeReport(input.RootEvent)
            && g.Contains(position)).ToArray();
        if (candidates.Length != 1 || input.ActivationKind != 0)
            throw new InvalidDataException("Native gateway activation lacks one canonical nearby interaction source.");
        var graph = events.GetForMap(map, candidates[0].EventId);
        if (graph.Graph is null) throw new InvalidDataException(graph.Diagnostic);
        var destinations = graph.Graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions)
            .OfType<ScenePlayerTransport>().Select(t => t.MapId).Distinct().ToArray();
        if (input.SelectedNode == 0 ? destinations.Length == 0 : !destinations.Contains((uint)input.SelectedNode))
            throw new InvalidDataException("Native gateway selected node is absent from its canonical transport graph.");
        return candidates[0];
    }
    private SceneGatewayLookup Load(uint map)
    {
        var result = new List<SceneGateway>(); var gaps = new List<string>();
        if (resources.GetSceneForMap(map) is not { } scene) return new(result, ["missing-current-map"]);
        var geometry = resources.GetSceneSection(scene, "event_area");
        foreach (var row in resources.GetSceneSection(scene, "gateway_area"))
        {
            var f = row.Fields;
            void Gap(string reason) => gaps.Add($"map={map},gateway={row.ClientKey}:{reason}");
            if (!ClientSceneGatewayEventSlots.TryRead(f, out var eventSlots))
            { Gap("unqualified-event-slots"); continue; }
            // Current two-slot layout preserves the source kind independently
            // of the event ID. Raw1 is the paired leave/stop family in current
            // canonical areas; it still references the scene event program.
            var scriptEvent = eventSlots.FirstOrDefault(slot => slot.SourceSlot == 0 && slot.Kind is 0 or 1);
            if (scriptEvent is null || scriptEvent.EventId == 0)
            { Gap("missing-supported-boundary-event"); continue; }
            var script = scriptEvent.EventId;
            var native = f.Length == 13 && uint.TryParse(f[6], NumberStyles.None, CultureInfo.InvariantCulture, out var interaction)
                && interaction > 0 && resources.GetByClientId("C_TextIndex.ini", interaction).Count == 1;
            if (f.Length != 13 || !uint.TryParse(row.ClientKey, out var id)
                || f[3] is not ("0" or "1") || native && f[3] != "0"
                // The current signed32 reader omits every non-positive event
                // ID. Both automatic and interactive families reuse that typed
                // absent second slot; a second positive event stays unsupported.
                || eventSlots.Any(slot => slot.SourceSlot == 1) || f[5] != "0"
                || !(f[6] == "-1" || native)
                || !uint.TryParse(f[7], NumberStyles.None, CultureInfo.InvariantCulture, out var nativeReport) || nativeReport == 0
                || f[9] != "1" || f[10] != "0" || f[11] != "0" || f[12] != "0")
            { Gap("unmapped-trigger-or-flags"); continue; }
            if (!uint.TryParse(f[ClientSceneCoreFieldEvidence.GatewayGeometryIndex], NumberStyles.None,
                CultureInfo.InvariantCulture, out var geometryId)) { Gap("invalid-geometry-reference"); continue; }
            var matches = geometry.Where(g => g.Fields.Length == 9
                && g.Fields[ClientSceneCoreFieldEvidence.AreaKindIndex] == "GATEWAY" && g.ClientId == geometryId).ToArray();
            if (matches.Length != 1 || matches[0].Fields is not { Length: 9 } g
                || !Number(g[1], out var x) || !Number(g[2], out var y)
                || !Number(g[4], out var radius) || radius <= 0
                || !LocalScenePoint(x, y)) { Gap("unqualified-geometry"); continue; }
            // Positive original7 is a separate interaction family. Its native
            // confirmation request is mandatory; never turn it into auto entry.
            result.Add(new(id, new(x, y), radius, script)
            { RequiresNativeActivation = native, FiresOnLeave = f[3] == "1",
                NativeReportId = nativeReport,
                SourceKindRaw = scriptEvent.Kind,
                InteractionKeyRaw = native ? uint.Parse(f[6], CultureInfo.InvariantCulture) : 0 });
        }
        return new(result.AsReadOnly(), gaps.AsReadOnly());
    }
    private static bool Number(string text, out float value) => float.TryParse(text,
        NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    private static bool LocalScenePoint(float x, float y) => x >= 0 && y >= 0
        && x <= ushort.MaxValue / 16f && y <= ushort.MaxValue / 16f;
}
