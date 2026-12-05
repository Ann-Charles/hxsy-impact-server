using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientCharacterAppearanceCatalog
{
    private readonly IReadOnlyDictionary<uint, byte> counts;
    public ClientCharacterAppearanceCatalog(ClientResourceCatalog resources)
    {
        // .58 FaceChange ctor14088F510 reads parameter keys33..37 for all four body families.
        if (resources.GetSourceInfo("C_Parameter.ini") is not { ColumnCount: 3 } source
            || source.Sha256 != "6013d971fe4310af761288dc54af56c84d255d7d0c310a35f9643f27a9d3d8d7")
            throw new InvalidDataException("appearance-catalog/current-parameter-source-missing");
        var loaded = new Dictionary<uint, byte>();
        for (uint key = 33; key <= 37; key++)
        {
            var rows = resources.GetByClientId("C_Parameter.ini", key);
            if (rows.Count != 1 || rows[0].Fields.Length != 3
                || !double.TryParse(rows[0].Fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || !double.IsFinite(value) || value != Math.Truncate(value) || value is < 1 or > 64)
                throw new InvalidDataException($"appearance-catalog/C_Parameter.ini/{key}/invalid-count");
            loaded.Add(key, checked((byte)value));
        }
        counts = loaded;
        foreach (var path in new[] { "char/g.kfm", "char/b.kfm", "char/l.kfm", "char/s.kfm" })
            if (resources.GetModelResource(path) is null)
                throw new InvalidDataException($"appearance-catalog/model-missing/{path}");
    }

    public void Validate(CharacterAppearanceSelection selection)
    {
        selection.ValidateLayout();
        ValidateIndex(34, selection.Face);
        ValidateIndex(33, selection.Hair);
        ValidateIndex(35, selection.HairColor);
        ValidateIndex(36, selection.SkinColor);
        ValidateIndex(37, selection.EyeColor);
    }

    private void ValidateIndex(uint parameter, byte value)
    {
        if (value >= counts[parameter])
            throw new InvalidDataException($"appearance-selection/C_Parameter.ini/{parameter}/index={value}/count={counts[parameter]}");
    }
}
