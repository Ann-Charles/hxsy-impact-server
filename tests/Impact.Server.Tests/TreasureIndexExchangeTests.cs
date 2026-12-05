using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class TreasureIndexExchangeTests
{
    internal static Task Run()
    {
        var request = TreasureIndexRequests.Read(new PacketReader(new PacketWriter(0).U32(123).U32(2).Build()[2..]));
        Require(request == new TreasureIndexExchangeRequest(123, 2), "Exchange wire order changed.");
        Reject(() => TreasureIndexRequests.Read(new PacketReader(new byte[8])));
        Reject(() => TreasureIndexRequests.Read(new PacketReader(new byte[7])));
        Reject(() => TreasureIndexRequests.Read(new PacketReader(new byte[9])));
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var catalog = new ClientTreasureIndexCatalog(resources, _ => null);
        var keys = new HashSet<ushort>();
        foreach (var row in resources.GetAll("C_TreasureIndex.ini"))
        {
            var f = row.Fields;
            var golden = Number(f[20]); var normal = Number(f[13]);
            if (f[17] != "1" || golden == 0 && normal == 0) continue;
            var entry = catalog.Get(row.ClientId!.Value);
            Require(entry.ItemId == Number(f[7]) && entry.OutputQuantity == Number(f[18]), "Output is not the source quantity.");
            Require(entry.CurrencyKey == (golden != 0 ? 18 : 11)
                && entry.UnitCost == (golden != 0 ? golden : normal), "Golden/normal priority changed.");
            Require(entry.MaterialItemId == Number(f[14]) && entry.MaterialQuantity == Number(f[16]), "Material requirement changed.");
            keys.Add(entry.CurrencyKey);
        }
        Require(keys.SetEquals(new ushort[] { 11, 18 }), "Both current currency families must be covered.");
        var disabled = resources.GetAll("C_TreasureIndex.ini").First(row => row.Fields[17] != "1");
        Reject(() => catalog.Get(disabled.ClientId!.Value));
        Reject(() => catalog.Get(uint.MaxValue));
        return Task.CompletedTask;
    }

    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : uint.Parse(raw);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid exchange accepted.");
    }
}
