using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientBagExpansionCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<ushort> slots = new(() =>
    {
        // Current 14081F240: max(6, parameter890+1), UI slots start at one.
        var value = new ClientParameterCatalog(resources).GetNumericValue(890);
        if (value < 0 || value >= short.MaxValue - 1 || value != Math.Truncate(value))
            throw new InvalidDataException("C_Parameter/890: expansion slot count is outside the native domain.");
        return checked((ushort)Math.Max(5, value));
    });
    public InventoryContainer Container => BagExpansionInventory.Container(slots.Value);

    internal static ushort Capacity(string[] fields)
    {
        if (fields[8] != "56" || fields[9] != "13") return 0;
        // This capability owns capacity only. Do not silently ignore a future
        // level/body/class/score gate or an additional effect producer.
        if (fields[12] is not ("-1" or "65535" or "4294967295")
            || fields.Skip(13).Take(4).Any(v => v.Length != 0 && v != "0")
            || fields[68].Length != 0 && fields[68] != "0"
            || fields[27] is not ("" or "0" or "1")) return 0;
        var values = fields[33].Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != 1 || !ushort.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var capacity)
            || capacity is 0 or > (ushort)short.MaxValue
            || fields.Skip(34).Take(3).Any(f => f.Split(';', StringSplitOptions.RemoveEmptyEntries).Any(v => v != "0"))
            || fields[22].Split(';', StringSplitOptions.RemoveEmptyEntries).Any(v => v != "0")) return 0;
        return capacity;
    }
}
