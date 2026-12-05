using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Impact58: 1404BA1C0 -> GameData virtual2368/1411DACC0 -> 141281650.
// Ordinary instances have no native generated-level override or feature190 level addition.
public sealed class ClientEquipmentLevelCatalog(ClientResourceCatalog resources)
{
    internal const string SourceSha256 = "39c919772bcb8fbf5698ee86a0d01fd110131cb2251a8877b988e8c6554f3bd6";
    private readonly ClientParameterCatalog parameters = new(resources);
    internal static readonly int[] Types = Enumerable.Range(7, 21).Concat(new[]
        { 1, 2, 4, 5, 3, 6, 37, 38, 39, 40, 42, 43, 44, 45, 99, 71, 110, 111 }).ToArray();

    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Types.Select((type, index) =>
        new ConfirmedResourceFieldName("C_EquipmentLevel.ini", SourceSha256, index + 3, $"type_{type}_attribute_budget_raw")).ToArray();

    internal static string? Evidence(string source, string hash, string game, string index, int ordinal)
        => source == "C_EquipmentLevel.ini" && hash == SourceSha256 && game == ClientLevelFieldEvidence.GameSha256
            && index == ClientLevelFieldEvidence.PackageIndexSha256 && ordinal is >= 2 and <= 40
            ? $"docs/history/implementation/character/development-profession-roster-20261012.md; MCP13336 game.bin SHA256={game}; "
                + $"row141280CD0 source column{ordinal + 1} -> type{Types[ordinal - 2]} float budget map; "
                + "getter141281650; consumer1404BA1C0; original source bytes and ordinals retained" : null;

    public EquipmentAttributeValues Normalize(ItemDefinition item, InventoryItem instance, EquipmentAttributeValues template)
    {
        if (item.HasUnmappedGrowthLevel) throw new InvalidDataException($"client_id={item.Id}: generated equipment level is not mapped.");
        ushort quality = instance.QualityCode is > 0 ? instance.QualityCode.Value : item.QualityCode;
        uint key = quality switch { 0 => 1240, 2 => 1242, 3 => 1244, 4 => 1241, 5 => 1243, 6 => 1245,
            _ => throw new InvalidDataException($"client_id={item.Id}: unknown normalized equipment quality {quality}.") };
        int level = checked(item.RequiredLevel + (int)parameters.GetNumericValue(key));
        int column = Array.IndexOf(Types, item.ItemType) + 2;
        if (column < 2 || resources.GetSourceInfo("C_EquipmentLevel.ini") is not { ColumnCount: 41, Sha256: SourceSha256 })
            throw new InvalidDataException($"client_id={item.Id}: current equipment budget source/type differs.");
        var rows = resources.GetByClientKey("C_EquipmentLevel.ini", level.ToString(CultureInfo.InvariantCulture));
        if (rows.Count != 1 || rows[0].Fields.Length != 41 || !float.TryParse(rows[0].Fields[column], NumberStyles.Float,
            CultureInfo.InvariantCulture, out var budget) || !float.IsFinite(budget) || budget <= 0)
            throw new InvalidDataException($"C_EquipmentLevel.ini key={level}, type={item.ItemType}: missing/invalid budget.");
        uint typeKey = item.ItemType switch { >= 7 and <= 27 => checked((uint)(item.ItemType + 1251)),
            1 => 1279, 2 => 1280, 3 => 1283, 4 => 1281, 5 => 1282, 6 => 1285,
            37 => 1284, 38 => 1286, 39 => 1287, _ => throw new InvalidDataException("Unmapped ordinary equipment coefficient.") };
        float exponentParameter = Parameter(1297);
        float total = (Parameter(typeKey) * 0.01f) * MathF.Pow(budget, exponentParameter == 0 ? 1f : 1f / exponentParameter);
        var coefficients = Enumerable.Range(1252, 6).Select(keyValue => Parameter(checked((uint)keyValue))).ToArray();
        for (var i = 0; i < coefficients.Length; i++) if (coefficients[i] == 0) coefficients[i] = 1;
        int[] raw = [template.Attack, template.Critical, template.Speed, template.MaxHp, template.Defence, template.Dodge];
        var weights = raw.Select((value, i) => value / coefficients[i]).ToArray();
        float sum = ((weights[5] + weights[4]) + weights[3]) + ((weights[2] + weights[0]) + weights[1]);
        if (!float.IsFinite(total) || total < 0 || !float.IsFinite(sum) || sum < 0) throw new InvalidDataException("Invalid normalized equipment budget.");
        var values = weights.Select((weight, i) => checked((int)MathF.Round(((sum == 0 ? 0 : (1f / sum) * weight) * total)
            * coefficients[i], MidpointRounding.AwayFromZero))).ToArray();
        return new(values[0], values[1], values[2], values[3], values[4], values[5]);
    }

    private float Parameter(uint key)
    {
        var value = (float)parameters.GetNumericValue(key);
        return float.IsFinite(value) && value >= 0 ? value : throw new InvalidDataException($"C_Parameter/{key}: invalid normalization parameter.");
    }
}
