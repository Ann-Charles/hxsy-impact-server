using System.Collections.Concurrent;
using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

// .58 loader141240620 -> row1412405A0; key getter1411DC180.
public sealed class ClientParameterCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<uint, double> values = new();

    public double GetNumericValue(uint key) => values.GetOrAdd(key, id =>
    {
        var source = resources.GetSourceInfo("C_Parameter.ini");
        if (source is not { ColumnCount: 3, Sha256: "6013d971fe4310af761288dc54af56c84d255d7d0c310a35f9643f27a9d3d8d7" })
            throw new InvalidDataException("C_Parameter.ini differs from the mapped current source.");
        var rows = resources.GetByClientId("C_Parameter.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 3 || rows[0].ClientId != id ||
            !uint.TryParse(rows[0].Fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rowKey) || rowKey != id ||
            !double.TryParse(rows[0].Fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new InvalidDataException($"C_Parameter.ini client_key={id}: missing, ambiguous or invalid numeric_value_raw.");
        return value;
    });
}
