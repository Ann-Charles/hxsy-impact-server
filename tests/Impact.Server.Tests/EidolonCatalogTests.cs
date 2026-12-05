using System.Text;
using Impact.Server.Persistence.ClientData;

internal static class EidolonCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "eidolon-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        static string[] Fields(int count, uint id)
        {
            var fields = Enumerable.Repeat("", count).ToArray();
            fields[0] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return fields;
        }
        static string[] Item(uint id, string type, string target)
        {
            var fields = Fields(69, id);
            fields[8] = type;
            fields[10] = "1";
            fields[11] = "2";
            fields[13] = "25";
            fields[33] = target;
            fields[68] = "4";
            return fields;
        }
        var partner = Fields(137, 2);
        partner[3] = "初始源神";
        partner[4] = "亚当";
        var badTarget = Item(201, "70", "999");
        var malformed = Item(202, "70", "not-an-id");
        var noUse = Item(203, "70", "2");
        noUse[10] = "0";
        var overridden = Item(200, "70", "2");
        var dataset = new ClientResourceDataset("synthetic-eidolon", new string('a', 64), new string('b', 64), "{}",
            [Source("C_Partner.ini", 137, [partner], 1),
                Source("C_Item.ini", 69, [Item(11151, "70", "2"), overridden, badTarget, malformed, noUse, Item(204, "57", "2")], 2),
                Source("C_ItemMall.ini", 69, [Item(200, "70", "999"), Item(40457, "83", "1"), Item(40464, "83", "4"), Item(205, "83", "5")], 3)], []);
        ClientResourceImporter.Publish(path, dataset);
        var hash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var catalog = new ClientEidolonCatalog(new(path, dataset.GameSha256, dataset.PackageIndexSha256));
        Require(catalog.GetEidolon(2)?.Name == "亚当" && catalog.GetEidolon(999) is null, "Partner lookup used a generated row ID.");
        Require(catalog.GetKey(11151) is { PartnerClientId: 2, RequiredLevel: 25, ClassMask: 4 }, "Key lookup lost source requirements or target.");
        foreach (var id in new uint[] { 200, 201, 202, 203, 204, 999 })
            Require(catalog.GetKey(id) is null, "Unsupported key became usable, or ItemMall precedence was ignored.");
        Require(catalog.GetWash(40457)?.Star == 1 && catalog.GetWash(40464)?.Star == 4 && catalog.GetWash(205) is null && catalog.GetWash(11151) is null,
            "Guardian scroll star mapping or type boundary is wrong.");
        Require(hash == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Catalog modified the reference database.");
        try { new ClientEidolonCatalog(new(path, new string('c', 64), dataset.PackageIndexSha256)).GetKey(11151); }
        catch (InvalidDataException)
        {
            // When the current local DB is present, also exercise the exact startup lookups.
            var localPath = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
            if (File.Exists(localPath))
            {
                var actual = new ClientEidolonCatalog(new(localPath,
                    "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
                    "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"));
                Require(actual.GetKey(11151)?.PartnerClientId == 2 && actual.GetEidolon(2) is not null &&
                    actual.GetKey(42103) is null && actual.GetWash(40457)?.Star == 1 && actual.GetWash(40464)?.Star == 4,
                    "Current .58 reference differs from the researched key/scroll associations.");
            }
            return Task.CompletedTask;
        }
        throw new InvalidOperationException("Mismatched client sample was accepted.");
    }
    private static ClientResourceSource Source(string name, int count, IReadOnlyList<string[]> rows, int hash)
    {
        var payload = Encoding.UTF8.GetBytes("V.1|" + count + "|" + string.Join('|', rows.SelectMany(row => row)) + "|");
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload), "utf-8-sig", null,
            payload, ClientResourceDatasetLoader.Parse(name, "data", payload));
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
