using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientSceneCollisionCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<string, (SceneCollisionMap? Map, string? Reason)> cache = new(StringComparer.OrdinalIgnoreCase);
    public (SceneCollisionMap? Map, string? Reason) Get(string sceneKey) => cache.Get(sceneKey, Load);
    private (SceneCollisionMap? Map, string? Reason) Load(string sceneKey)
    {
        (SceneCollisionMap?, string?) result;
        try
        {
            var rows = resources.GetSceneSection(sceneKey, "globe_data");
            if (rows.Count != 1 || rows[0].Fields.Length < 4)
                return (null, $"collision-scene-globe-layout-unavailable: {sceneKey}");
            var row = rows[0];
            var name = row.Fields.Length >= 5 && row.Fields[4].Length != 0 ? row.Fields[4]
                : Path.GetFileNameWithoutExtension(row.Fields[0]) + ".smp";
            var primary = resources.GetSceneCollisionResource(name);
            var auxiliaryName = Path.GetFileNameWithoutExtension(name) + ".fsmp";
            var auxiliary = resources.GetSceneCollisionResource(auxiliaryName);
            string? candidate = null;
            if (primary is null && auxiliary is null)
            {
                // Explicit server candidate: variants may reference an absent
                // collision pair while retaining the exact base NIF and bounds.
                // Reuse only that model's own complete archived pair, with its
                // original scene declaration and exact dimensions confirmed.
                // Never select a neighbouring map ID or an internal SMP label.
                var modelScene = Path.GetFileNameWithoutExtension(row.Fields[0]);
                var baseRows = resources.GetSceneSection(modelScene, "globe_data");
                if (baseRows.Count == 1 && baseRows[0].Fields.Length >= 5
                    && string.Equals(baseRows[0].Fields[0], row.Fields[0], StringComparison.OrdinalIgnoreCase)
                    && baseRows[0].Fields[1] == row.Fields[1] && baseRows[0].Fields[2] == row.Fields[2]
                    && string.Equals(baseRows[0].Fields[4], modelScene + ".smp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, modelScene + ".smp", StringComparison.OrdinalIgnoreCase)
                    && ushort.TryParse(row.Fields[1], out var width) && ushort.TryParse(row.Fields[2], out var height))
                {
                    var modelPrimary = resources.GetSceneCollisionResource(modelScene + ".smp");
                    var modelAuxiliary = resources.GetSceneCollisionResource(modelScene + ".fsmp");
                    if (modelPrimary is not null && modelAuxiliary is not null
                        && modelPrimary.Definition.Width == width && modelPrimary.Definition.Height == height
                        && modelAuxiliary.Definition.Width == width && modelAuxiliary.Definition.Height == height
                        && modelPrimary.Definition.OriginX == modelAuxiliary.Definition.OriginX
                        && modelPrimary.Definition.OriginY == modelAuxiliary.Definition.OriginY)
                    {
                        primary = modelPrimary; auxiliary = modelAuxiliary;
                        candidate = $"collision-model-pair-candidate: {sceneKey}/{name} -> {modelScene}; exact model/bounds; requested pair absent";
                    }
                }
            }
            if (primary is null) return (null, $"collision-resource-missing: {sceneKey}/{name}");
            var patches = ParsePatches(resources.GetSceneSection(sceneKey, "dynamic_block"));
            // Until scene gate events own the active set, declared mask cells
            // stay blocked. This conservative candidate affects only those
            // cells, while ordinary static map collision remains usable.
            if (auxiliary is null) return (null, $"collision-auxiliary-resource-missing: {sceneKey}/{name}");
            if (patches.Length != 0 && (primary.Definition.OriginX != 0 || primary.Definition.OriginY != 0))
                return (null, $"collision-dynamic-origin-unavailable: {sceneKey}/{name}");
            result = (new(primary.Definition.CreateGrid(primary.Input.Payload, 0x40),
                auxiliary?.Definition.CreateGrid(auxiliary.Input.Payload, 0x80), patches),
                patches.Length == 0 ? candidate : string.Join("; ", new[] { candidate,
                    $"collision-dynamic-patches-conservative: {sceneKey}/{patches.Length}" }.Where(value => value is not null)));
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or FormatException)
        { result = (null, $"collision-resource-invalid: {sceneKey}: {error.Message}"); }
        return result;
    }
    private static SceneCollisionPatch[] ParsePatches(IReadOnlyList<ClientResourceRow> rows)
    {
        // The native text stream consumes comma-separated words across line
        // boundaries. A long mask's continuation is not another patch header.
        var words = rows.SelectMany(row => row.Fields.Select(value => (Value: value, Row: row.SourceRow))).ToArray();
        var result = new List<SceneCollisionPatch>(); var at = 0; var keys = new HashSet<uint>();
        int Number() => int.Parse(words[at++].Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
        while (at < words.Length)
        {
            var row = words[at].Row;
            if (words.Length - at < 5) throw new InvalidDataException($"collision-dynamic-prefix-unavailable: row{row}");
            var id = checked((uint)Number()); var x = Number(); var maxX = Number(); var y = Number(); var maxY = Number();
            var width = checked(maxX - x); var height = checked(maxY - y); var count = checked(width * height);
            if (width < 0 || height < 0 || count > words.Length - at || !keys.Add(id))
                throw new InvalidDataException($"collision-dynamic-cells-or-key-unavailable: row{row}/id{id}");
            var cells = new bool[count]; for (var i = 0; i < count; i++) cells[i] = Number() != 0;
            result.Add(new(id, x, y, width, height, cells));
        }
        return result.ToArray();
    }
}
