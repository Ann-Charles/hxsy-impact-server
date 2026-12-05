using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Shared .58 item/effect layouts. Source IDs, never reference row IDs, are used throughout.
public sealed class ClientStrengtheningCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> items)
{
    private readonly ConcurrentDictionary<uint, Lazy<StrengthEquipmentDefinition?>> equipment = new();
    private readonly ConcurrentDictionary<uint, Lazy<StrengthMaterialDefinition?>> materials = new();
    public StrengthEquipmentDefinition? GetEquipment(uint id) => equipment.GetOrAdd(id,
        key => new(() => LoadEquipment(key))).Value;
    public StrengthMaterialDefinition? GetMaterial(uint id) => materials.GetOrAdd(id,
        key => new(() => LoadMaterial(key))).Value;

    private StrengthEquipmentDefinition? LoadEquipment(uint id)
    {
        // Require the actual strengthening table entry; its later sacred-energy columns
        // do not authorize costume, potion or other unrelated types to be strengthened.
        var rows = resources.GetByClientId("C_StrengthEnchant.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 16 || items(id) is not { } item) return null;
        var kind = item.ItemType switch
        {
            >= 1 and <= 5 => StrengthEquipmentKind.Armor,
            >= 7 and <= 27 or 71 => StrengthEquipmentKind.Weapon,
            6 or 37 or 38 or 39 => StrengthEquipmentKind.Accessory,
            _ => (StrengthEquipmentKind?)null
        };
        return kind is null ? null : new(id, kind.Value);
    }

    private StrengthMaterialDefinition? LoadMaterial(uint id)
    {
        if (items(id) is not { ItemType: 60, WireUsesDurability: false } item || item.EffectIds.Count != 1) return null;
        var effectId = item.EffectIds[0];
        var rows = resources.GetByClientId("C_ItemMallEnchant.ini", effectId);
        if (rows.Count == 0) rows = resources.GetByClientId("C_Enchant.ini", effectId);
        if (rows.Count != 1 || rows[0].Fields.Length != 63) return null;
        var fields = rows[0].Fields;
        try
        {
            // Only a single material macro is accepted; unimplemented secondary effects
            // must never silently disappear when the material is consumed.
            if (new[] { 16, 23, 30 }.Any(index => Number(fields[index]) != 0)) return null;
            var macro = Number(fields[9]);
            var category = fields[6].Contains("武器", StringComparison.Ordinal) ? StrengthEquipmentKind.Weapon :
                fields[6].Contains("防具", StringComparison.Ordinal) ? StrengthEquipmentKind.Armor :
                fields[6].Contains("飾品", StringComparison.Ordinal) || fields[6].Contains("饰品", StringComparison.Ordinal)
                    ? StrengthEquipmentKind.Accessory : (StrengthEquipmentKind?)null;
            // Category names come from the version-bound effect record. Macro parameter0
            // is NOT used as a universal category: current 63517/63520 contradict that guess.
            return macro switch
            {
                8004 when category is not null && Number(fields[14]) == 0 && Number(fields[15]) == 0 =>
                    Ordinary(id, category.Value, Number(fields[12]), Number(fields[13])),
                8002 when category is not null && Number(fields[13]) == 0 && Number(fields[14]) == 0 && Number(fields[15]) == 0 =>
                    Blessing(id, category.Value, Number(fields[11])),
                8038 when Number(fields[14]) == 0 && Number(fields[15]) == 0 =>
                    Apprentice(id, Number(fields[10]), Number(fields[12]), Number(fields[13])),
                // 8007 potential exchange semantics are not yet confirmed. Refuse it explicitly.
                _ => null
            };
        }
        catch (Exception error) when (error is FormatException or OverflowException) { return null; }
    }

    private static StrengthMaterialDefinition? Ordinary(uint id, StrengthEquipmentKind category, int minimum, int maximum) =>
        minimum >= 0 && minimum < maximum && maximum <= 39
            ? new(id, StrengthMaterialKind.Ordinary, category, minimum, maximum) : null;
    private static StrengthMaterialDefinition? Blessing(uint id, StrengthEquipmentKind category, int target) =>
        target is >= 1 and <= 30 ? new(id, StrengthMaterialKind.Blessing, category, 0, target - 1, target) : null;
    private static StrengthMaterialDefinition? Apprentice(uint id, int target, int minimum, int maximum) =>
        target is >= 1 and <= 30 && minimum > 0 && maximum >= minimum
            ? new(id, StrengthMaterialKind.Apprentice, StrengthEquipmentKind.Weapon, 0, target - 1,
                target, checked((uint)minimum), checked((uint)maximum)) : null;
    private static int Number(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        var value = decimal.Parse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (value != decimal.Truncate(value)) throw new FormatException("Expected an integral macro parameter.");
        return checked((int)value);
    }
}
