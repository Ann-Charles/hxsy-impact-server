using System.Globalization;
using System.Text;
using Impact.Server.Persistence.ClientData;

internal static class ClientItemUseCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "item-use-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var items = new List<string[]>();
        void Item(uint id, string effect, Action<string[]>? change = null)
        {
            var fields = Fields(69, id);
            fields[8] = "57";
            fields[10] = "1";
            fields[11] = "2";
            fields[19] = "1";
            fields[20] = "60";
            fields[21] = "1";
            fields[22] = effect;
            change?.Invoke(fields);
            items.Add(fields);
        }
        Item(900001, "800001");
        Item(900002, "800001");
        Item(900003, "800001;800002");
        Item(900004, "800001;800001");
        Item(900005, "800001", f => f[18] = "1");
        Item(900006, "800001", f => f[10] = "0");
        Item(900007, "800003");
        Item(900008, "899999");
        Item(900009, "800004");
        Item(900010, "800005");
        Item(900011, "800001", f => f[10] = "34359738369");
        Item(900012, "800001");
        Item(900012, "800001");
        Item(900013, "800007");
        Item(900014, "800001", f => f[21] = "0");
        Item(900015, "800001", f => f[20] = "not-a-number");
        Item(900016, "800001", f => f[19] = "2");
        Item(900017, "800001", f => { f[19] = "5"; f[20] = "365"; });
        Item(900018, "800001", f => { f[13] = "40"; f[68] = "16384"; });
        Item(900019, "800001", f => f[8] = "58");
        Item(900020, "0");
        Item(900021, "800001", f => f[19] = "9");
        Item(900022, "800001;800006");
        Item(900023, "800008");
        Item(900024, "800009");
        Item(900025, "800001", f => f[11] = "5");
        Item(900026, "4294967295");
        var mall = items[1].ToArray();
        mall[22] = "800006";
        var effects = new List<string[]>();
        void Effect(uint id, string amount, Action<string[]>? change = null)
        {
            var fields = Fields(63, id);
            fields[9] = "3002";
            fields[10] = fields[11] = amount;
            fields[37] = "10";
            change?.Invoke(fields);
            effects.Add(fields);
        }
        Effect(800001, "50.0");
        Effect(800002, "10", f => f[9] = "2085");
        Effect(800003, "50", f => f[16] = "2211");
        Effect(800004, "50", f => f[37] = "3601");
        Effect(800005, "50", f => f[11] = "60");
        Effect(800006, "80");
        Effect(800007, "50");
        Effect(800007, "50");
        Effect(800008, "50", f => f[13] = "1");
        Effect(800009, "NaN");
        var dataset = new ClientResourceDataset("synthetic-use-family", new string('a', 64), new string('b', 64),
            "{}", [Source("C_Item.ini", 69, items, 1),
                Source("C_ItemMall.ini", 69, [mall], 2),
                Source("C_Enchant.ini", 63, effects, 3)], []);
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var catalog = new ClientItemUseCatalog(resources);
        var oldCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var basic = catalog.GetByClientId(900001) ?? throw new InvalidOperationException("Supported family is missing.");
            Require(basic.ItemId == 900001 && basic.CooldownGroup == 1 && basic.CooldownMilliseconds == 6000 &&
                basic.RecoveryEffects.Single() is { EffectId: 800001, HpPerTick: 50, TickCount: 10, TickIntervalMilliseconds: 1000 },
                "Client IDs, data-driven decisecond cooldown or one-second HoT schedule changed.");
            Require(resources.GetByClientId("C_Item.ini", 900001).Single().Id != basic.ItemId,
                "Synthetic source no longer distinguishes client IDs from reference row IDs.");
            Require(catalog.GetByClientId(900002)?.RecoveryEffects.Single().HpPerTick == 80,
                "Shared item layout did not preserve C_ItemMall override precedence.");
            Require(catalog.GetByClientId(900011) is not null, "A 64-bit use flag was truncated or interpreted as a signed integer.");
            Require(catalog.GetByClientId(900016)?.CooldownMilliseconds == 60000,
                "Native cooldown seconds unit was treated as deciseconds.");
            Require(catalog.GetByClientId(900018) is { RequiredLevel: 40, ClassMask: 16384 },
                "Required level or class mask was not read from the original item columns.");
            Require(catalog.GetByClientId(900022)?.RecoveryEffects.Count == 2,
                "A complete list of independently supported effects was truncated.");
            Require(ReferenceEquals(catalog.Lookup(900001), catalog.Lookup(900001)), "Validated lookup was not cached.");
            Check(catalog, 999999, "missing-item");
            Check(catalog, 900003, "unsupported-effect-macro");
            Check(catalog, 900004, "duplicate-effect");
            Check(catalog, 900005, "unsupported-cast-time");
            Check(catalog, 900006, "missing-use-flag");
            Check(catalog, 900007, "unsupported-additional-effect-parameter");
            Check(catalog, 900008, "missing-effect-definition");
            Check(catalog, 900009, "unsupported-effect-duration");
            Check(catalog, 900010, "unsupported-recovery-amount");
            Check(catalog, 900012, "ambiguous-item");
            Check(catalog, 900013, "ambiguous-effect-definition");
            Check(catalog, 900014, "unsupported-cooldown-group");
            Check(catalog, 900015, "malformed-item-field");
            Check(catalog, 900017, "malformed-item-field");
            Check(catalog, 900019, "unconfirmed-item-type");
            Check(catalog, 900020, "missing-effect");
            Check(catalog, 900021, "unconfirmed-cooldown-unit");
            Check(catalog, 900023, "unsupported-additional-effect-parameter");
            Check(catalog, 900024, "malformed-effect-field");
            Check(catalog, 900025, "unconfirmed-target-kind");
            Check(catalog, 900026, "unconfirmed-effect-identity");
        }
        finally { CultureInfo.CurrentCulture = oldCulture; }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Support marking modified the source reference database.");
        return Task.CompletedTask;
    }

    private static void Check(ClientItemUseCatalog catalog, uint id, string reason)
    {
        var result = catalog.Lookup(id);
        Require(!result.Supported && result.Definition is null && result.UnsupportedReason == reason &&
            catalog.GetByClientId(id) is null, $"Unsupported item {id} lost its diagnostic or became usable.");
    }

    private static string[] Fields(int count, uint id)
    {
        var fields = Enumerable.Repeat("", count).ToArray();
        fields[0] = id.ToString(CultureInfo.InvariantCulture);
        return fields;
    }

    private static ClientResourceSource Source(string name, int count, IReadOnlyList<string[]> rows, int hash)
    {
        var payload = Encoding.UTF8.GetBytes("V.1|" + count + "|" +
            string.Join('|', rows.SelectMany(row => row)) + "|");
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "data", payload));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
