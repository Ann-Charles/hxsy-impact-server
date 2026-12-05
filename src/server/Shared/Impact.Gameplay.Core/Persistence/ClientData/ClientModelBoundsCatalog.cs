using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public enum ModelBoundsIssueKind
{
    MissingSource,
    UnsupportedLayout,
    SourceHashMismatch,
    InvalidSourceIdentity,
    InvalidModelKey,
    MissingDefinition,
    AmbiguousDefinition,
    InvalidRecord,
    InvalidCandidateRadius
}

public sealed record ClientModelBoundsLookup(CandidateModelBoundsDefinition? Definition,
    ModelBoundsIssueKind? IssueKind, string? Detail);

// Only a query index over the existing read-only, client-identity-checked resource
// catalog. Current .58 0x1411F1C20 accepts lowercase m/n/r; r has its own tree.
public sealed class ClientModelBoundsCatalog
{
    private const string SourceName = "BoundInfo.ini";
    private readonly ClientResourceSourceInfo? source;
    private readonly ClientModelBoundsLookup? sourceFailure;
    private readonly Dictionary<string, ClientResourceRow[]> byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<(ModelBoundsKind Kind, uint PictureId), ClientResourceRow[]> byModel = new();

    public ClientModelBoundsCatalog(ClientResourceCatalog resources, string? expectedSourceSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(resources);
        if (expectedSourceSha256 is not null && !Hex(expectedSourceSha256, 64))
            throw new ArgumentException("Expected source SHA-256 must contain 64 hexadecimal characters.", nameof(expectedSourceSha256));
        source = resources.GetSourceInfo(SourceName);
        if (source is null)
        {
            sourceFailure = Missing(ModelBoundsIssueKind.MissingSource, "BoundInfo.ini is absent from the client reference database.");
            return;
        }
        if (!Hex(source.Sha256, 64) || !Hex(source.ResourceHash, 16))
        {
            sourceFailure = Missing(ModelBoundsIssueKind.InvalidSourceIdentity, "BoundInfo.ini source hashes have an invalid format.");
            return;
        }
        if (expectedSourceSha256 is not null && !string.Equals(source.Sha256, expectedSourceSha256, StringComparison.OrdinalIgnoreCase))
        {
            sourceFailure = Missing(ModelBoundsIssueKind.SourceHashMismatch,
                $"BoundInfo.ini SHA-256 {source.Sha256} differs from expected {expectedSourceSha256}.");
            return;
        }
        if (source.Version != "ini" || source.ColumnCount != 9)
        {
            sourceFailure = Missing(ModelBoundsIssueKind.UnsupportedLayout,
                $"BoundInfo.ini layout {source.Version}/{source.ColumnCount} is unsupported; expected the current ini/9-column source.");
            return;
        }
        var rows = resources.GetAll(SourceName);
        byKey = rows.GroupBy(row => row.ClientKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        byModel = rows.Where(row => TryModelKey(row.ClientKey, out _, out _))
            .GroupBy(row => ModelKey(row.ClientKey)).ToDictionary(group => group.Key, group => group.ToArray());
    }

    // The caller must supply the picture ID selected for this actor. No model
    // selection, scale multiplication, numeric client_id or SQLite row ID is used.
    public ClientModelBoundsLookup Get(uint pictureId)
    {
        if (pictureId == 0)
            return Missing(ModelBoundsIssueKind.InvalidModelKey, "A biology picture ID must be greater than zero.");
        if (sourceFailure is not null) return sourceFailure;
        return byModel.TryGetValue((ModelBoundsKind.Biology, pictureId), out var rows)
            ? Resolve(rows, pictureId, ModelBoundsKind.Biology)
            : Missing(ModelBoundsIssueKind.MissingDefinition, $"BoundInfo.ini has no m/n record for selected biology picture ID {pictureId}.");
    }

    // Exact original source key; lowercase r is available for reference queries,
    // with Kind=Ride, and never enters Get(pictureId)'s biology registry.
    public ClientModelBoundsLookup GetByClientKey(string rawKey)
    {
        if (!TryModelKey(rawKey, out var kind, out var pictureId))
            return Missing(ModelBoundsIssueKind.InvalidModelKey,
                $"BoundInfo.ini key '{rawKey}' is not a supported lowercase m/n/r key with an unsigned decimal suffix.");
        if (sourceFailure is not null) return sourceFailure;
        if (!byKey.TryGetValue(rawKey, out var exact))
            return Missing(ModelBoundsIssueKind.MissingDefinition, $"BoundInfo.ini has no original key '{rawKey}'.");
        if (exact.Length != 1) return Resolve(exact, pictureId, kind);
        // Different original spellings can collide in the native numeric tree.
        // Do not silently choose one through the string-key API either.
        return Resolve(byModel[(kind, pictureId)], pictureId, kind);
    }

    private ClientModelBoundsLookup Resolve(ClientResourceRow[] rows, uint pictureId, ModelBoundsKind kind)
    {
        if (rows.Length != 1)
            return Missing(ModelBoundsIssueKind.AmbiguousDefinition,
                $"BoundInfo.ini {kind} model {pictureId} matches {rows.Length} source rows: "
                + string.Join(", ", rows.Select(row => $"'{row.ClientKey}' at {row.SourceRow}")) + ".");
        var row = rows[0];
        if (row.Fields.Length != 9 || row.Fields[0] != row.ClientKey || string.IsNullOrEmpty(row.Fields[1]))
            return Missing(ModelBoundsIssueKind.InvalidRecord,
                $"BoundInfo.ini key '{row.ClientKey}', source row {row.SourceRow}, requires nine source fields, an unchanged original key and a model file.");
        var nativeValues = new float[7];
        for (var index = 0; index < nativeValues.Length; index++)
        {
            var raw = row.Fields[index + 2];
            if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out nativeValues[index])
                || !float.IsFinite(nativeValues[index]))
                return Missing(index == 5 ? ModelBoundsIssueKind.InvalidCandidateRadius : ModelBoundsIssueKind.InvalidRecord,
                    $"BoundInfo.ini key '{row.ClientKey}', source row {row.SourceRow}, column {index + 3} ('{raw}') requires a finite float; no size fallback was invented.");
        }
        if (nativeValues[5] < 0)
            return Missing(ModelBoundsIssueKind.InvalidCandidateRadius,
                $"BoundInfo.ini key '{row.ClientKey}', source row {row.SourceRow}, candidate radius in column 8 ('{row.Fields[7]}') must be nonnegative.");
        return new(new(pictureId, kind, row.ClientKey, row.Fields[1], Array.AsReadOnly(nativeValues), nativeValues[5],
            row.SourceRow, source!.Name, source.Version, source.Sha256, source.ResourceHash,
            Array.AsReadOnly(row.Fields.ToArray())), null, null);
    }

    private static (ModelBoundsKind Kind, uint PictureId) ModelKey(string key)
    {
        _ = TryModelKey(key, out var kind, out var pictureId);
        return (kind, pictureId);
    }

    private static bool TryModelKey(string? key, out ModelBoundsKind kind, out uint pictureId)
    {
        kind = ModelBoundsKind.Biology;
        pictureId = 0;
        if (key is null || key.Length < 2 || key[0] is not ('m' or 'n' or 'r')
            || key.Skip(1).Any(character => character is < '0' or > '9')
            || !int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return false;
        kind = key[0] == 'r' ? ModelBoundsKind.Ride : ModelBoundsKind.Biology;
        pictureId = (uint)number + (key[0] == 'n' ? 1_000_000u : 0);
        // r uses another native registry. Its raw reference lookup does not
        // assert a biology definition; Get(0) is independently forbidden.
        return kind == ModelBoundsKind.Ride || pictureId != 0;
    }

    private static bool Hex(string value, int length) =>
        value.Length == length && value.All(character => char.IsAsciiHexDigit(character));

    private static ClientModelBoundsLookup Missing(ModelBoundsIssueKind kind, string detail) => new(null, kind, detail);
}
