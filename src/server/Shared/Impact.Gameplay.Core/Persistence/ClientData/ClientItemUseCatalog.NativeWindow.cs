using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    // Current item description + effect macro9022/6 + the existing transport
    // window codec. This is a local business mapping, not a new wire protocol.
    private uint? ReadNativeWindow(uint itemId)
    {
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, itemId);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, itemId); }
        if (rows.Count != 1 || rows[0].Fields.Length != 69) return null;
        var f = rows[0].Fields;
        if (f[8] != "57" || !ulong.TryParse(f[10], out var flags) || (flags & 3) != 1
            || f[11] is not ("1" or "2") || !Zero(f[18]) || !Zero(f[20])
            || Enumerable.Range(33, 4).Any(i => !Zero(f[i]))) return null;
        var ids = f[22].Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length != 1 || !uint.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var effect)) return null;
        var effects = ResolveUseEffect(source, effect);
        if (effects.Count != 1 || effects[0].Fields.Length != 63) return null;
        var e = effects[0].Fields;
        if (e[7] != "1" || !Zero(e[8]) || e[9] != "9022" || e[10] != "6"
            || Enumerable.Range(11, 26).Any(i => !Zero(e[i]))
            || !Zero(e[37]) || !Zero(e[38])) return null;
        return 6;

        static bool Zero(string value) => string.IsNullOrWhiteSpace(value) || value == "0";
    }
}
