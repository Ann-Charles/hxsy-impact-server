using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current .58 1404BE87B..1404BE9C1 -> GameData virtual1528/1411E27F0.
// The selected formula row is independent of both affixes and actor level.
public sealed class ClientAccessoryStrengtheningCatalog(ClientResourceCatalog resources)
{
    public const string FormulaSourceSha256 = "8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc";
    private readonly ConcurrentDictionary<int, (int Attack, int Hp)> bases = new();
    private readonly ConcurrentDictionary<uint, double> parameters = new();

    public EquipmentAttributeValues Increment(ItemDefinition definition, InventoryItem instance, StrengtheningAttributeFactors factors)
    {
        if (factors.Level == 0 || factors.AdditionPercent == 0) return EquipmentAttributeValues.Zero;
        uint coefficientKey = definition.ItemType switch
        {
            6 => 725, 37 => 723, 38 => 724, 39 => 726,
            _ => throw new InvalidDataException($"client_id={definition.Id}: unmapped accessory type {definition.ItemType}.")
        };
        ushort quality = instance.QualityCode is > 0 ? instance.QualityCode.Value : definition.QualityCode;
        uint offsetKey = quality switch { 2 => 698, 3 => 699, 5 => 701, 6 => 700, _ => 0 };
        // This instance model contains ordinary templates without native generated
        // level overrides. BuildItem already rejects growth/normalization gaps.
        int level = checked(definition.RequiredLevel + (offsetKey == 0 ? 0 : (int)Parameter(offsetKey)));
        var basis = bases.GetOrAdd(level, LoadBasis);
        short coefficient = unchecked((short)(int)(float)Parameter(coefficientKey));
        return factors.AccessoryIncrement(basis.Attack, basis.Hp, coefficient);
    }

    private (int Attack, int Hp) LoadBasis(int level)
    {
        if (resources.GetSourceInfo("C_SpellFormula.ini") is not { ColumnCount: 22 } source || source.Sha256 != FormulaSourceSha256)
            throw new InvalidDataException("Accessory strengthening needs the current C_SpellFormula.ini hash/layout.");
        var rows = resources.GetByClientKey("C_SpellFormula.ini", level.ToString(CultureInfo.InvariantCulture));
        if (rows.Count != 1 || rows[0].Fields.Length != 22)
            throw new InvalidDataException($"C_SpellFormula.ini client_key={level}: missing/ambiguous accessory basis.");
        var fields = rows[0].Fields;
        return (Parse(fields[20]), Parse(fields[21]));
    }

    private double Parameter(uint key) => parameters.GetOrAdd(key, id =>
    {
        if (resources.GetSourceInfo("C_Parameter.ini") is not { ColumnCount: 3 } source
            || source.Sha256 != "6013d971fe4310af761288dc54af56c84d255d7d0c310a35f9643f27a9d3d8d7")
            throw new InvalidDataException("Accessory strengthening needs the current parameter source.");
        var rows = resources.GetByClientId("C_Parameter.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 3
            || !double.TryParse(rows[0].Fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value) || value is < int.MinValue or > int.MaxValue)
            throw new InvalidDataException($"C_Parameter.ini client_id={id}: invalid accessory parameter.");
        return value;
    });

    private static int Parse(string raw) => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0
        ? value : throw new InvalidDataException("Invalid accessory formula basis.");
}
