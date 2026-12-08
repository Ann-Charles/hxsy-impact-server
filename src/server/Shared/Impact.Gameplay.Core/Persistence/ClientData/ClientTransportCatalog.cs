using System.Globalization;
using System.Text.RegularExpressions;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record RecallSkillDefinition(ushort SkillId, uint PreparationTenths, uint CooldownTenths);

public sealed record TransportNodeDefinition(
    ushort RequestMapId,
    string Name,
    ushort MinLevel,
    bool IsDungeon,
    ushort DestinationMapId,
    string DestinationSceneKey,
    uint DestinationAreaId,
    ScenePoint? FallbackPosition);

// Data-driven world-map transport catalog built from C_Node.ini, C_Biology.ini, and S*.ini.
// - General maps (type 1 or 2, flags & 0x80 == 0, non-empty world group col67):
//   lands at the nearest NORMAL [event_area] to the map's #6## transport crystal NPC (or the crystal position itself).
// - Dungeon maps (type 3, flags & 0x90 == 0, non-empty world group col67, Dungeon_TransferXXX in col59):
//   lands on the parent outdoor map at the nearest NORMAL [event_area] outside the dungeon's Event_Transport gateway.
public sealed class ClientTransportCatalog
{
    private sealed record SceneEventArea(uint Id, uint NormalAreaId, ScenePoint Position, float Radius, bool IsNormal);
    private sealed record SceneTransportLayout(
        IReadOnlyDictionary<uint, SceneEventArea> Areas,
        IReadOnlyList<(uint AreaId, uint EventId)> Gateways,
        IReadOnlyDictionary<uint, string> Events,
        IReadOnlyList<ScenePoint> TransportNpcs);

    private readonly IReadOnlyDictionary<ushort, TransportNodeDefinition> nodes;
    private readonly IReadOnlyDictionary<ushort, RecallSkillDefinition> recallSkills;
    public IReadOnlyList<ushort> UnlockedMapIds { get; }

    public ClientTransportCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var transportBios = LoadTransportBiologyIds(resources);
        var layouts = new Dictionary<string, SceneTransportLayout?>(StringComparer.OrdinalIgnoreCase);
        SceneTransportLayout? GetLayout(string sceneKey)
        {
            if (layouts.TryGetValue(sceneKey, out var cached)) return cached;
            var loaded = LoadSceneLayout(resources, sceneKey, transportBios);
            layouts[sceneKey] = loaded;
            return loaded;
        }

        var map = new Dictionary<ushort, TransportNodeDefinition>();
        foreach (var row in resources.GetAll("C_Node.ini"))
        {
            var fields = row.Fields;
            if (fields.Length <= 66) continue;
            if (!uint.TryParse(fields[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var rawMapId)
                || rawMapId == 0 || rawMapId > ushort.MaxValue) continue;
            if (!uint.TryParse(fields[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var flags)) flags = 0;
            if (!uint.TryParse(fields[10].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var nodeType)) continue;
            var worldGroup = fields[66].Trim();
            if (string.IsNullOrWhiteSpace(worldGroup)) continue;
            if (!ushort.TryParse(fields[8].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minLevel)) minLevel = 1;
            var mapId = (ushort)rawMapId;
            var name = fields[1].Trim();

            if (nodeType is 1 or 2)
            {
                if ((flags & 0x80u) != 0) continue;
                var sceneKey = resources.GetSceneForMap(rawMapId);
                if (string.IsNullOrWhiteSpace(sceneKey) || resources.GetSourceInfo(sceneKey + ".ini") is null) continue;
                var (areaId, fallbackPos) = ResolveGeneralLanding(GetLayout(sceneKey));
                map[mapId] = new(mapId, name, minLevel, false, mapId, sceneKey, areaId, fallbackPos);
            }
            else if (nodeType == 3)
            {
                if ((flags & 0x90u) != 0) continue;
                var parentMapId = ParseTrailingMapId(fields[58]);
                if (parentMapId == 0) continue;
                var parentSceneKey = resources.GetSceneForMap(parentMapId);
                if (string.IsNullOrWhiteSpace(parentSceneKey) || resources.GetSourceInfo(parentSceneKey + ".ini") is null) continue;
                var (areaId, fallbackPos) = ResolveDungeonLanding(GetLayout(parentSceneKey), mapId);
                if (areaId == 0 && fallbackPos is null) continue;
                map[mapId] = new(mapId, name, minLevel, true, parentMapId, parentSceneKey, areaId, fallbackPos);
            }
        }
        nodes = map;
        UnlockedMapIds = map.Keys.Order().ToArray();
        recallSkills = LoadRecallSkills(resources);
    }

    public TransportNodeDefinition? Get(ushort mapId) => nodes.GetValueOrDefault(mapId);
    public RecallSkillDefinition? GetRecallSkill(ushort skillId) => recallSkills.GetValueOrDefault(skillId);

    // Data-driven lookup for self-recall spells (C_Enchant col10 == 1801, col11 == 10:
    // teleport to nearest revive point on current scene, e.g. 62047 啟源傳送術).
    private static Dictionary<ushort, RecallSkillDefinition> LoadRecallSkills(ClientResourceCatalog resources)
    {
        var recallEnchants = new HashSet<uint>();
        foreach (var row in resources.GetAll("C_Enchant.ini"))
        {
            var f = row.Fields;
            if (f.Length > 10 && f[9].Trim() == "1801" && f[10].Trim() == "10"
                && uint.TryParse(f[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var eid) && eid > 0)
                recallEnchants.Add(eid);
        }
        var result = new Dictionary<ushort, RecallSkillDefinition>();
        if (recallEnchants.Count == 0) return result;
        foreach (var row in resources.GetAll("C_Spell.ini"))
        {
            var f = row.Fields;
            if (f.Length <= 62) continue;
            if (!ushort.TryParse(f[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var skillId) || skillId == 0) continue;
            if (!uint.TryParse(f[62].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var enchantId)
                || !recallEnchants.Contains(enchantId)) continue;
            if (!uint.TryParse(f[36].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var prepTenths)) prepTenths = 0;
            if (!uint.TryParse(f[37].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var cdTenths)) cdTenths = 0;
            result[skillId] = new(skillId, prepTenths, cdTenths);
        }
        return result;
    }

    private static HashSet<uint> LoadTransportBiologyIds(ClientResourceCatalog resources)
    {
        var ids = new HashSet<uint>();
        foreach (var row in resources.GetAll("C_Biology.ini"))
        {
            var fields = row.Fields;
            if (fields.Length == 71 && fields[10] == "3" && fields[48].Trim() == "#6##"
                && uint.TryParse(fields[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
                ids.Add(id);
        }
        return ids;
    }

    private static SceneTransportLayout? LoadSceneLayout(ClientResourceCatalog resources, string sceneKey, HashSet<uint> transportBios)
    {
        if (resources.GetSourceInfo(sceneKey + ".ini") is null) return null;
        var normalByGeometry = new Dictionary<uint, uint>();
        foreach (var row in resources.GetSceneSection(sceneKey, "normal_area"))
        {
            var f = row.Fields;
            if (f.Length != 3) continue;
            if (uint.TryParse(f[ClientSceneCoreFieldEvidence.NormalAreaIdIndex].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var normalId)
                && uint.TryParse(f[ClientSceneCoreFieldEvidence.NormalAreaGeometryIndex].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var geomId)
                && normalId > 0 && geomId > 0)
                normalByGeometry.TryAdd(geomId, normalId);
        }

        var areas = new Dictionary<uint, SceneEventArea>();
        foreach (var row in resources.GetSceneSection(sceneKey, "event_area"))
        {
            var f = row.Fields;
            if (f.Length < 7) continue;
            if (!uint.TryParse(f[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0) continue;
            if (!float.TryParse(f[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !float.TryParse(f[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                || !float.IsFinite(x) || !float.IsFinite(y)) continue;
            if (!float.TryParse(f[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) || !float.IsFinite(radius))
                radius = 0;
            var isNormal = string.Equals(f[6].Trim(), "NORMAL", StringComparison.OrdinalIgnoreCase);
            var normalAreaId = isNormal ? normalByGeometry.GetValueOrDefault(id) : 0u;
            areas[id] = new(id, normalAreaId, new(x, y), MathF.Max(0, radius), isNormal);
        }

        var gateways = new List<(uint AreaId, uint EventId)>();
        foreach (var row in resources.GetSceneSection(sceneKey, "gateway_area"))
        {
            var f = row.Fields;
            if (f.Length < 3) continue;
            if (uint.TryParse(f[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var areaId)
                && uint.TryParse(f[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var eventId)
                && areaId > 0 && eventId > 0)
                gateways.Add((areaId, eventId));
        }

        var events = new Dictionary<uint, string>();
        foreach (var row in resources.GetSceneSection(sceneKey, "event"))
        {
            var f = row.Fields;
            if (f.Length < 4) continue;
            if (uint.TryParse(f[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var eventId) && eventId > 0)
                events[eventId] = string.Join(',', f.Skip(3));
        }

        var npcs = new List<ScenePoint>();
        foreach (var row in resources.GetSceneSection(sceneKey, "biology"))
        {
            var f = row.Fields;
            if (f.Length < 7) continue;
            if (!uint.TryParse(f[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bioId)
                || !transportBios.Contains(bioId)) continue;
            if (float.TryParse(f[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && float.TryParse(f[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && float.IsFinite(x) && float.IsFinite(y))
                npcs.Add(new(x, y));
        }
        return new(areas, gateways, events, npcs);
    }

    private static (uint AreaId, ScenePoint? Position) ResolveGeneralLanding(SceneTransportLayout? layout)
    {
        if (layout is null || layout.TransportNpcs.Count == 0) return (0, null);
        var crystal = layout.TransportNpcs[0];
        SceneEventArea? best = null;
        var bestDistance = float.MaxValue;
        foreach (var area in layout.Areas.Values)
        {
            if (!area.IsNormal || area.NormalAreaId == 0) continue;
            var d = Distance(crystal, area.Position);
            if (d <= 35f && d < bestDistance) { best = area; bestDistance = d; }
        }
        return best is not null ? (best.NormalAreaId, best.Position) : (0, crystal);
    }

    private static (uint AreaId, ScenePoint? Position) ResolveDungeonLanding(SceneTransportLayout? layout, ushort dungeonMapId)
    {
        if (layout is null) return (0, null);
        var pattern = new Regex($@"\bEvent_Transport\s+{dungeonMapId}\b", RegexOptions.CultureInvariant);
        SceneEventArea? gateway = null;
        foreach (var (areaId, eventId) in layout.Gateways)
        {
            if (layout.Events.TryGetValue(eventId, out var body) && pattern.IsMatch(body)
                && layout.Areas.TryGetValue(areaId, out var area))
            {
                gateway = area;
                break;
            }
        }
        if (gateway is null) return (0, null);
        SceneEventArea? best = null;
        var bestDistance = float.MaxValue;
        foreach (var area in layout.Areas.Values)
        {
            if (!area.IsNormal || area.NormalAreaId == 0) continue;
            var d = Distance(gateway.Position, area.Position);
            if (d > gateway.Radius && d <= 80f && d < bestDistance) { best = area; bestDistance = d; }
        }
        return best is not null ? (best.NormalAreaId, best.Position) : (0, null);
    }

    private static ushort ParseTrailingMapId(string value)
    {
        var match = Regex.Match(value.Trim(), @"(\d+)$");
        return match.Success && ushort.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id : (ushort)0;
    }

    private static float Distance(ScenePoint a, ScenePoint b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
