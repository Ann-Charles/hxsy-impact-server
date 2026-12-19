using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record KeyCombineDefinition(uint Recipe, uint Material, int Count, uint Product, int ProductCount, ushort Level, ushort CastTenths);

public sealed class ClientKeyCombineCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> items)
{
    public KeyCombineDefinition Get(uint item)
    {
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, item);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, item); }
        if (rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].Fields[8] != "63")
            throw new InvalidDataException("key-combine-material-definition-unavailable");
        var f = rows[0].Fields;
        uint N(string value) => value.Length == 0 ? 0 : uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? n : throw new InvalidDataException("key-combine-field-outside-supported-range");
        var recipe = N(f[33]); var table = resources.GetSourceInfo("C_Combine.ini");
        var recipes = resources.GetByClientId("C_Combine.ini", recipe);
        if (table is not { Version: "V.3", ColumnCount: 30 } || recipes.Count != 1 || recipes[0].Fields.Length != 30)
            throw new InvalidDataException("key-combine-recipe-unavailable");
        var r = recipes[0].Fields;
        // Current single-material guaranteed key family. Extra controls and
        // additional ingredients require their complete generic recipe executor.
        if (!ulong.TryParse(f[10], NumberStyles.None, CultureInfo.InvariantCulture, out var flags)
            || (flags & 3) != 1 || N(f[11]) != 2 || N(f[18]) != 0 || N(f[21]) != 0
            || f.Skip(34).Take(3).Any(v => N(v) != 0) || r[9] != "100" || N(r[3]) != 0
            || N(r[10]) != item || N(r[12]) == 0 || N(r[8]) == 0
            || new[] { 1,13,15,16,18,19,21,23,24,25,26,27,28,29 }.Any(i => N(r[i]) != 0)
            || N(r[4]) is 0 or > 600 || new ClientEidolonCatalog(resources).GetKey(N(r[6])) is null)
            throw new InvalidDataException("key-combine-recipe-capability-unavailable");
        _ = items(N(r[6])) ?? throw new InvalidDataException("key-combine-product-unavailable");
        // Original5 is an explicit local cast-tenths mapping, not an official
        // timing claim. Original6 remains raw; no production XP is invented.
        return new(recipe, item, checked((int)N(r[12])), N(r[6]), checked((int)N(r[8])), checked((ushort)N(r[2])), checked((ushort)N(r[4])));
    }
}
