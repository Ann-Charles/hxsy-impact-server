using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientMountCatalog(ClientResourceCatalog resources, ClientCombatEffectProgramCatalog effects)
{
    private readonly ClientDefinitionCache<uint, MountDefinition> definitions = new();
    private readonly ClientDefinitionCache<uint, uint> nodeTypes = new();
    private readonly ClientDeferredDefinition<IReadOnlyDictionary<uint, ClientResourceRow>> models = new(() =>
    {
        RequireSource(resources, "RideList.ini", 13, "78ffcecdd6f71a5553a4c086371736bbb5a064767a9ed2fbd904f888e4f9db8d");
        var result = new Dictionary<uint, ClientResourceRow>();
        foreach (var row in resources.GetAll("RideList.ini").Where(row => row.Fields.Length == 13))
        {
            var reference = row.Fields[1];
            if (!reference.StartsWith('r') || !uint.TryParse(reference.AsSpan(1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var pic) || pic == 0 || !result.TryAdd(pic, row))
                throw new InvalidDataException($"mount-model/{row.ClientKey}: invalid-or-duplicate-picture");
        }
        return result;
    });

    public MountDefinition Get(uint template) => definitions.Get(template, Load);
    private MountDefinition Load(uint template)
    {
        var source = "C_Item.ini";
        var rows = resources.GetByClientId(source, template);
        if (rows.Count == 0) { source = "C_ItemMall.ini"; rows = resources.GetByClientId(source, template); }
        var hash = source == "C_Item.ini" ? "9b85412a4848bfc2ca30806ec82d946a95d4dea4e13eda179c7d879c91435f7e"
            : "fe3007da9123a5a15dd939ed92303b11e25ac2beb1d4094b1e2d7d898fb326be";
        RequireSource(resources, source, 69, hash);
        if (rows.Count != 1 || rows[0].Fields.Length != 69) throw Missing("missing-or-ambiguous-item");
        var f = rows[0].Fields;
        if (Number(f[8]) != 41 || Number(f[9]) != 16 || !string.IsNullOrEmpty(f[35]) || !string.IsNullOrEmpty(f[36])
            || !string.IsNullOrEmpty(f[22])) throw Missing("not-equipped-ride-family-or-extra-effects");
        var effect = Number(f[33]);
        var program = effects.Get(effect).Program;
        if (effect == 0 || program is null || program.Gaps.Count != 0 || program.Rides.Count != 1
            || program.Definition.Kind != 1 || program.Definition.SourceSha256 is not
                ("6281aec39d102ba62db971b1e291718b6917b343f490356a56828d969e9afb17" or
                 "b52b6915bcbb5977d57b2ee920bb10496f10dadfeeab7abaa66041a9a41b1428")
            || program.Definition.EventMacroSlots.Count != 0
            || program.Definition.Macros.Any(m => m.Kind is not (2134 or 2051)))
            throw Missing($"effect={effect}:incomplete-ride-program:{string.Join(';', program?.Gaps ?? [])}");
        var ride = program.Rides[0];
        if (!models.Value.TryGetValue(ride.PictureId, out var model) || string.IsNullOrEmpty(model.Fields[2]))
            throw Missing($"pic={ride.PictureId}:missing-ride-model");
        RequireSource(resources, "C_RideStep.ini", 6, "9e238a36b23396f9c8e097122772579b251daef617267c2124c2f4910a2bd512");
        var steps = resources.GetByClientKey("C_RideStep.ini", "R" + (ride.PictureId / 1000).ToString("D3", CultureInfo.InvariantCulture));
        if (steps.Count != 1 || steps[0].Fields.Length != 6) throw Missing($"pic={ride.PictureId}:missing-or-ambiguous-ride-step");
        var restrictions = f[34].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        if (restrictions.Any(value => value is < 1 or > 9)) throw Missing("unknown-ride-restriction");
        return new(template, effect, ride, Array.AsReadOnly(restrictions), $"{source}/{rows[0].ClientKey}/row{rows[0].SourceRow}/{hash}; V15 equipped ride candidate");
        InvalidDataException Missing(string reason) => new($"mount/item={template},source={source}:{reason}");
    }

    // Current parser1411E8D50 original11 ->DWORD+112; CD690 reads this
    // current Node category. Numeric category comparisons are version-bound.
    public uint NodeType(uint map) => nodeTypes.Get(map, LoadNodeType);
    private uint LoadNodeType(uint map)
    {
        RequireSource(resources, "C_Node.ini", 89, ClientNodeFieldEvidence.SourceSha256);
        var rows = resources.GetByClientId("C_Node.ini", map);
        if (rows.Count != 1 || rows[0].Fields.Length != 89) throw new InvalidDataException($"mount/map={map}:node-unavailable");
        return Number(rows[0].Fields[10]);
    }
    private static uint Number(string raw) => raw.Length == 0 ? 0 : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static void RequireSource(ClientResourceCatalog resources, string source, int columns, string hash)
    {
        if (resources.GetSourceInfo(source) is not { } info || info.ColumnCount != columns || info.Sha256 != hash)
            throw new InvalidDataException($"mount/source={source}:identity-or-layout-differs");
    }
}
