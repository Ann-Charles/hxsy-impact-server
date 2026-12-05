using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// One canonical Node source, never a task/monster whitelist or a second data
// file. Layout/reference identity is known; server entry meaning is candidate.
public sealed class ClientMapPlayerEffectCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<uint, SceneMapPlayerEffectSource> entries = new();
    public SceneMapPlayerEffectSource Get(uint mapId) => entries.Get(mapId, Load);

    public static SceneMapPlayerEffectPlan Qualify(SceneMapPlayerEffectSource source,
        Func<uint, CandidateCombatEffectProgramLookup> resolve)
    {
        if (source.Diagnostic is not null || source.SourceSha256 != ClientNodeFieldEvidence.SourceSha256
            || source.MapClientId == 0 || source.EffectIds.Count > 128)
            throw new InvalidDataException($"map-entry-effects/map{source.MapClientId}/original43: {source.Diagnostic ?? "source identity unavailable"}");
        var flags = new Dictionary<uint, SceneMapPlayerEffectFlags>();
        foreach (var id in source.EffectIds)
        {
            var root = resolve(id).Program ?? throw new InvalidDataException($"map-entry-effects/map{source.MapClientId}/effect{id}: current definition unavailable");
            if (root.Definition.EffectId != id)
                throw new InvalidDataException($"map-entry-effects/map{source.MapClientId}/effect{id}: source identity changed");
            if (root.Definition.Kind is not (1 or 2))
                throw new InvalidDataException($"map-entry-effects/map{source.MapClientId}/effect{id}: ordinary lifetime kind unavailable");
            try
            {
                foreach (var program in CandidateSceneEffectEventClosure.Inspect(root, resolve).Programs)
                    flags.TryAdd(program.Definition.EffectId, new(program.Definition.EffectId,
                        program.Definition.Flags, program.Definition.SourceSha256));
            }
            catch (InvalidDataException error)
            { throw new InvalidDataException($"map-entry-effects/map{source.MapClientId}/effect{id}: {error.Message}", error); }
        }
        // These are retained raw inputs, not new flag mappings. In particular
        // a textual invulnerability claim is not implemented by guessing a bit.
        return new(source, flags.Values.OrderBy(value => value.EffectId).ToArray());
    }

    private SceneMapPlayerEffectSource Load(uint mapId)
    {
        var source = resources.GetSourceInfo("C_Node.ini");
        var rows = resources.GetByClientId("C_Node.ini", mapId);
        SceneMapPlayerEffectSource Reject(string reason) => new(mapId, rows.Count == 1 ? rows[0].SourceRow : 0,
            source?.Sha256 ?? "", source?.ResourceHash ?? "", "", "", [], reason);
        if (source is not { ColumnCount: 89, Sha256: ClientNodeFieldEvidence.SourceSha256 }
            || rows.Count != 1 || rows[0].Fields.Length != 89)
            return Reject("node-player-effects-current-source-layout-or-identity-unavailable");
        var row = rows[0];
        var raw = row.Fields[42];
        var ids = new List<uint>();
        if (raw.Length != 0)
            foreach (var token in raw.Split(';'))
            {
                if (!uint.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                    || id is 0 or > int.MaxValue || ids.Count >= 128)
                    return new(mapId, row.SourceRow, source.Sha256, source.ResourceHash, row.Fields[41], raw, [],
                        "node-player-effects-original43-invalid-token-or-vector-budget");
                ids.Add(id);
            }
        return new(mapId, row.SourceRow, source.Sha256, source.ResourceHash, row.Fields[41], raw,
            Array.AsReadOnly(ids.ToArray()));
    }
}
