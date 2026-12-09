using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientPlayerReviveCatalog(ClientResourceCatalog resources)
{
    public PlayerRevivePoint Resolve(CharacterInitialProfile profile, ushort mapId, SceneInstanceKey scene)
    {
        var key = resources.GetSceneForMap(mapId);
        if (key is null || key != scene.MapId)
            throw new InvalidDataException("Revive map does not match the current resource scene.");
        return ResolveSources(profile, mapId, key, resources.GetSceneSection(key, "revive_area"),
            resources.GetSceneSection(key, "event_area"));
    }

    public PlayerRevivePoint ResolveNearest(ushort mapId, SceneInstanceKey scene, ScenePoint currentPosition)
    {
        var key = resources.GetSceneForMap(mapId);
        if (key is null || key != scene.MapId)
            throw new InvalidDataException("Revive map does not match the current resource scene.");
        var areas = resources.GetSceneSection(key, "revive_area");
        var geometry = resources.GetSceneSection(key, "event_area");
        var qualified = new List<(uint LogicalId, uint GeometryId)>();
        foreach (var row in areas.OrderBy(row => row.SourceRow))
        {
            if (row.Fields.Length != 3 || row.ClientId is not > 0
                || !PositiveId(row.Fields[1], out var logicalId) || !PositiveId(row.Fields[2], out var geometryId))
                continue;
            qualified.Add((logicalId, geometryId));
        }
        PlayerRevivePoint? best = null;
        var bestDistSq = float.MaxValue;
        foreach (var group in qualified.GroupBy(item => item.LogicalId))
        {
            if (group.Count() != 1) continue;
            var reference = group.First();
            var matches = geometry.Where(row => row.ClientId == reference.GeometryId
                && row.Fields.Length > ClientSceneCoreFieldEvidence.AreaKindIndex
                && row.Fields[ClientSceneCoreFieldEvidence.AreaKindIndex] == "REVIVE").ToArray();
            if (matches.Length != 1 || matches[0].Fields.Length != 9
                || !Coordinate(matches[0].Fields[ClientSceneCoreFieldEvidence.AreaXIndex], out var x)
                || !Coordinate(matches[0].Fields[ClientSceneCoreFieldEvidence.AreaYIndex], out var y))
                continue;
            var dx = x - currentPosition.X;
            var dy = y - currentPosition.Y;
            var distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = new(mapId, key, reference.LogicalId, new(x, y),
                    $"Impact58 nearest revive_area original2={reference.LogicalId},original3={reference.GeometryId}->event_area/REVIVE");
            }
        }
        return best ?? throw new InvalidDataException($"map={mapId},scene={key}:no-qualified-revive-point");
    }

    // Current revive_area has the same three-column association shape as
    // normal_area: editor row, logical point, kind-specific geometry. Original2
    // is not a position row ID (S002 position11 is an unrelated effect point).
    // The server mapping is a current-data local candidate; these two unknown
    // source columns stay unverified. Never fall back from a broken explicit
    // REVIVE reference to a coincidentally equal position/GATEWAY/NORMAL key.
    internal static PlayerRevivePoint ResolveSources(CharacterInitialProfile profile, ushort mapId, string scene,
        IReadOnlyList<ClientResourceRow> areas, IReadOnlyList<ClientResourceRow> geometry)
    {
        var qualified = new List<(uint LogicalId, uint GeometryId, ClientResourceRow Row)>();
        var diagnostics = new List<string>();
        foreach (var row in areas.OrderBy(row => row.SourceRow))
        {
            if (row.Fields.Length != 3 || row.ClientId is not > 0
                || !PositiveId(row.Fields[1], out var logicalId) || !PositiveId(row.Fields[2], out var geometryId))
            {
                diagnostics.Add($"revive_area={row.ClientKey},row={row.SourceRow}:unqualified-reference-layout");
                continue;
            }
            qualified.Add((logicalId, geometryId, row));
        }
        var saved = profile.QuestRevivePoint;
        if (saved is not null && saved.MapClientId == mapId)
        {
            var requested = areas.Where(row => row.Fields.Length > 1 && PositiveId(row.Fields[1], out var id)
                && id == saved.NodeId).ToArray();
            if (requested.Length == 0)
                throw new InvalidDataException($"map={mapId},scene={scene},revive={saved.NodeId}:missing-saved-revive-reference");
            if (qualified.Count(row => row.LogicalId == saved.NodeId) != requested.Length)
                throw new InvalidDataException($"map={mapId},scene={scene},revive={saved.NodeId}:saved-revive-reference-unqualified");
            return ResolveLogical(saved.NodeId);
        }
        foreach (var logicalId in qualified.Select(row => row.LogicalId).Distinct())
        {
            try { return ResolveLogical(logicalId); }
            catch (InvalidDataException error) { diagnostics.Add(error.Message); }
        }
        throw new InvalidDataException($"map={mapId},scene={scene}:no-qualified-revive-point;" + string.Join(';', diagnostics));

        PlayerRevivePoint ResolveLogical(uint selected)
        {
            var references = qualified.Where(row => row.LogicalId == selected).ToArray();
            if (references.Length != 1)
                throw new InvalidDataException($"map={mapId},scene={scene},revive={selected}:ambiguous-revive-reference");
            var reference = references[0];
            var matches = geometry.Where(row => row.ClientId == reference.GeometryId
                && row.Fields.Length > ClientSceneCoreFieldEvidence.AreaKindIndex
                && row.Fields[ClientSceneCoreFieldEvidence.AreaKindIndex] == "REVIVE").ToArray();
            if (matches.Length != 1 || matches[0].Fields.Length != 9
                || !Coordinate(matches[0].Fields[ClientSceneCoreFieldEvidence.AreaXIndex], out var x)
                || !Coordinate(matches[0].Fields[ClientSceneCoreFieldEvidence.AreaYIndex], out var y))
                throw new InvalidDataException($"map={mapId},scene={scene},revive={selected},geometry={reference.GeometryId}:"
                    + "missing-or-ambiguous-revive-geometry-or-XY");
            return new(mapId, scene, selected, new(x, y),
                $"Impact58 revive_area original2={selected},original3={reference.GeometryId}->event_area/REVIVE;"
                + " current-data local mapping; saved logical point or source-order first-qualified default; centre landing policy");
        }
    }

    private static bool PositiveId(string raw, out uint id) => uint.TryParse(raw, NumberStyles.None,
        CultureInfo.InvariantCulture, out id) && id > 0;
    private static bool Coordinate(string raw, out float value) => float.TryParse(raw, NumberStyles.Float,
        CultureInfo.InvariantCulture, out value) && float.IsFinite(value) && value >= 0 && value <= ushort.MaxValue / 16f;
}
