using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Canonical C_Biology original27 -> WORD+0x124, current reader
// 0x14120FF5B/0x14120FF65; actor fallback getter 0x14045DB40.
// This is a template input, not the complete live actor attribute and not
// the live override. V15882F60 now establishes that the against-target
// selector reads this immutable template input, while the matching/reduction
// selector reads the separate live override/fallback. See the unified combat record.
public sealed class ClientBiologyAttributeCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ClientResourceSourceInfo source;
    private readonly ClientDefinitionCache<uint, CurrentBiologyTemplateAttributeLookup> cache = new();

    public ClientBiologyAttributeCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        this.resources = resources;
        source = resources.GetSourceInfo("C_Biology.ini")
            ?? throw new InvalidDataException("Current biology source is missing.");
        if (source.Version != "V.11" || source.ColumnCount != 71)
            throw new InvalidDataException("Current biology attribute layout differs from Impact .58.");
    }

    // The parser retains raw source evidence for diagnostics and format tests.
    // Combat admission additionally requires the exact current sample/source.
    public bool IsCurrentSample => resources.GameSha256 == ClientPlayerAttributeCatalog.CurrentGameSha256
        && resources.PackageIndexSha256 == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
        && source.Sha256 == ClientBiologyFieldEvidence.SourceSha256;

    public CurrentBiologyTemplateAttributeLookup Get(uint clientId) => cache.Get(clientId, Load);

    public IReadOnlyList<CurrentBiologyTemplateAttributeLookup> ReadAll()
    {
        var rows = resources.GetAll("C_Biology.ini");
        var counts = rows.Where(row => row.ClientId.HasValue).GroupBy(row => row.ClientId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        return Array.AsReadOnly(rows.Select(row => row.ClientId is not { } id || counts[id] != 1
            ? new CurrentBiologyTemplateAttributeLookup(null, "missing-or-ambiguous-biology-attribute")
            : Parse(id, row)).ToArray());
    }

    private CurrentBiologyTemplateAttributeLookup Load(uint clientId)
    {
        var rows = resources.GetByClientId("C_Biology.ini", clientId);
        return rows.Count == 1 ? Parse(clientId, rows[0])
            : new(null, "missing-or-ambiguous-biology-attribute");
    }

    private CurrentBiologyTemplateAttributeLookup Parse(uint clientId, ClientResourceRow row)
    {
        if (clientId == 0 || row.Fields.Length != 71)
            return new(null, "invalid-biology-attribute-identity-or-layout");
        var raw = row.Fields[26];
        ushort code = 0;
        if (raw.Length != 0 && !ushort.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out code))
            return new(null, "invalid-biology-attribute-input");
        return new(new(clientId, code, raw.Length == 0, row.ClientKey, row.SourceRow,
            source.Version, source.Sha256, source.ResourceHash), null);
    }
}
