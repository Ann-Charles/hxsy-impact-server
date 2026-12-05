using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ScenePositionDefinition(uint Id, ScenePoint Position, float Height, uint KindCode, int SourceRow);
public sealed record ScenePositionLookup(IReadOnlyList<ScenePositionDefinition> Positions, IReadOnlyList<string> Diagnostics)
{
    public IReadOnlyList<ScenePositionDefinition> ForKind(uint kind)
        => Array.AsReadOnly(Positions.Where(p => p.KindCode == kind).ToArray());
}

// One current position reader shared by entry/revive. Kind is a lookup key,
// not permission to choose an official birth/respawn policy.
public sealed class ClientScenePositionCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<string, ScenePositionLookup> cache = new(StringComparer.Ordinal);
    public ScenePositionLookup Get(string scene) => cache.GetOrAdd(scene, Load);

    private ScenePositionLookup Load(string scene)
    {
        var result = new List<ScenePositionDefinition>(); var gaps = new List<string>();
        foreach (var group in resources.GetSceneSection(scene, "position").GroupBy(r => r.ClientId))
        {
            var rows = group.ToArray();
            if (group.Key is not > 0 || rows.Length != 1)
            { gaps.Add($"scene={scene},position={group.Key}:missing-or-ambiguous-original-id"); continue; }
            var row = rows[0]; var f = row.Fields;
            uint kind = 0;
            if (f.Length != 9 || !Coordinate(f[1], out var x) || !Coordinate(f[2], out var y)
                || !NativeFloat(f[3], out var z)
                || f[ClientSceneCoreFieldEvidence.PositionKindIndex].Length != 0
                    && !uint.TryParse(f[ClientSceneCoreFieldEvidence.PositionKindIndex], NumberStyles.None,
                        CultureInfo.InvariantCulture, out kind))
            { gaps.Add($"scene={scene},position={row.ClientKey},row={row.SourceRow}:unqualified-XYZ-or-kind"); continue; }
            result.Add(new(group.Key.Value, new(x, y), z, kind, row.SourceRow));
        }
        return new(Array.AsReadOnly(result.OrderBy(p => p.SourceRow).ToArray()), gaps.AsReadOnly());
    }

    private static bool Coordinate(string raw, out float value) => NativeFloat(raw, out value)
        && value >= 0 && value <= ushort.MaxValue / 16f;
    private static bool NativeFloat(string raw, out float value)
    {
        value = 0;
        return raw.Length == 0 || float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    }
}
