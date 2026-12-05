using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current C_ItemCombo parser141212B20 and getter1412136E0 independently
// map source ordinals. Reuses the canonical source, not the generation pool.
public sealed class ClientEquipmentQualityComboCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<uint, EquipmentQualityComboDefinition> definitions = new();
    private readonly Lazy<ClientResourceSourceInfo> source = new(() =>
    {
        var info = resources.GetSourceInfo("C_ItemCombo.ini");
        return info is { ColumnCount: 26, Sha256.Length: 64 } ? info
            : throw new InvalidDataException("Missing hash-checked current C_ItemCombo source.");
    });

    public EquipmentQualityComboDefinition GetDefinition(uint id) => definitions.GetOrAdd(id, Load);

    private EquipmentQualityComboDefinition Load(uint id)
    {
        var info = source.Value;
        var rows = resources.GetByClientId("C_ItemCombo.ini", id);
        if (id == 0 || rows.Count != 1 || rows[0].Fields.Length != 26 || UInt(rows[0].Fields[0]) != id)
            throw new InvalidDataException($"Missing/ambiguous current equipment combo {id}.");
        var f = rows[0].Fields;
        var stats = Enumerable.Range(10, 6).Select(i => Int(f[i])).ToArray();
        // Original17..20 -> native indices15/6/7/9. Preserve their actual
        // values; the six-stat projection must never silently discard them.
        ushort[] indices = [15, 6, 7, 9];
        var additional = indices.Select((index, i) => (index, (int)checked((ushort)UInt(f[16 + i]))))
            .Where(entry => entry.Item2 != 0).ToArray();
        if (UInt(f[24]) != 0 || UInt(f[25]) != 0)
            throw new InvalidDataException($"Equipment combo {id} has unmapped original25/26 inputs.");
        return new(id, new(stats[0], stats[1], stats[2], stats[3], stats[4], stats[5]),
            Array.AsReadOnly(additional), UInt(f[21]), checked((ushort)UInt(f[20])),
            $"Impact58 C_ItemCombo.ini/{id}; SHA256={info.Sha256}; parser141212B20, getter1412136E0; " +
            "V15 per-slot f32 ratio/lroundf candidate; current1404BE550 independently confirms composition order");
    }

    private static int Int(string value) => string.IsNullOrWhiteSpace(value) ? 0
        : int.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    private static uint UInt(string value) => string.IsNullOrWhiteSpace(value) ? 0
        : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
