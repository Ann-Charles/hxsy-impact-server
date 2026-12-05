using System.Text;
using Impact.Server.Persistence.ClientData;

internal static class ClientItemBrowseTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "item-browse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var sources = new[]
        {
            Source("C_Item.ini", Items(Item("0010067", "原始盔甲", "2", "0005"),
                Item("10070", "斧", "9", "0"), Item("text-key", "保留异常定义", "not-a-type", "")), 1),
            Source("T_Item_cn.ini", "V.1|3|1|8|9|10067|中文盔甲|按描述搜索的标记|10070|中文斧||", 2),
            Source("C_ItemMall.ini", Items(Item("10067", "商城头饰", "32", "1"),
                Item("40001", "源神测试包", "57", "999")), 3),
            Source("T_ItemMall_cn.ini", "V.1|3|1|8|9|10067|商城中文头饰|<script>原文保留</script>|40001|源神经验测试包|商城描述|", 4),
            Source("C_Enchant.ini", Effects(), 5),
            Source("T_Enchant_cn.ini", "V.1|6|1|2|3|4|5|6|63001|固定装备效果|<script>暴伤原文</script>||||", 6),
            Source("C_ItemCombo.ini", Combos(), 7),
            Source("T_ItemCombo_cn.ini", "V.1|2|1|3|20001|火焰|20002|重击|", 8)
        };
        var dataset = new ClientResourceDataset("synthetic-gm-items", new string('a', 64), new string('b', 64), "{}", sources, []);
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var catalog = new ClientItemBrowseCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var all = catalog.Search(pageSize: 2);
        Require(all.Total == 5 && all.Items.Count == 2 && all.Categories.Sum(category => category.Count) == 5,
            "Pagination or category counts dropped resource rows.");
        var second = catalog.Search(page: 2, pageSize: 2);
        Require(!all.Items.Select(Key).Intersect(second.Items.Select(Key)).Any() &&
            catalog.Search(page: int.MaxValue, pageSize: 2).Page == 3, "Paging duplicated or lost source identities.");
        var sameId = catalog.Search("10067");
        Require(sameId.Total == 2 && sameId.Items.Select(item => item.Source).Distinct().Count() == 2 &&
            sameId.Items.All(item => item.ClientId == 10067), "Cross-source IDs were merged or replaced with row primary keys.");
        Require(catalog.Search("0010067", source: "C_Item.ini").Total == 1 &&
            catalog.Search("按描述搜索").Items.Single().Name == "中文盔甲", "Original keys or localized description search changed.");
        Require(catalog.Search(source: "C_Item.ini").Total == 3 &&
            catalog.Search(source: "C_ItemMall.ini", category: "appearance", itemType: 32).Total == 1 &&
            catalog.Search(category: "eidolon").Items.Single().ClientId == 40001,
            "Source/category/type intersections or shared classification were ignored.");
        var unknown = catalog.Search(unknownType: true);
        Require(unknown.Items.Single() is { ClientKey: "text-key", ClientId: null, ItemType: null, Category: "unclassified", StackLimit: null },
            "Malformed raw values became invented zeros or disappeared.");
        var detail = catalog.GetDetail("C_Item.ini", "0010067")!;
        Require(detail.Item.ClientId == 10067 && detail.Resources.Count == 4 &&
            detail.Resources[0].Fields.Count == 69 && detail.Resources[0].Fields[27].Value == "0005" &&
            detail.Resources[0].Fields[8].Status == "confirmed" &&
            detail.Resources[1].Fields[1].Value == "中文盔甲" && detail.Description == "按描述搜索的标记",
            "Detail lookup lost raw values, dictionary statuses or a differently padded translation key.");
        Require(catalog.Search(category: "weapons", qualityCode: 3).Items.Single().ClientId == 10070 &&
            catalog.Search(unknownQuality: true).Items.Single().ClientKey == "text-key" &&
            catalog.Search(qualityCode: 0, source: "C_ItemMall.ini").Items.Single() is { ClientId: 40001, QualityRaw: "白色" } &&
            catalog.Search(qualityCode: 2, source: "C_ItemMall.ini").Total == 1 &&
            catalog.Search().Qualities.Sum(q => q.Count) == 5, "Quality intersections or opaque source quality were lost.");
        var weapon = catalog.GetDetail("C_Item.ini", "10070")!;
        Require(weapon.BaseAttributes[0].Value == 100 && weapon.FixedEffects.Count == 2 &&
            weapon.FixedEffects[0].Description == "<script>暴伤原文</script>" &&
            weapon.FixedEffects[0].Macros[0].Arguments[0] == "5" &&
            weapon.FixedEffects[0].Macros[1] is { IsEvent: true, Slot: 2 } &&
            weapon.FixedEffects[0].Macros[1].Arguments[1] == "2" &&
            weapon.FixedEffects[1].Issue is not null &&
            weapon.Combinations is { Eligible: true, Candidates.Count: 2 } &&
            weapon.Combinations.Candidates[0] is { Name: "火焰", AttackAttribute: "2" } &&
            weapon.Combinations.Candidates[1].Effect?.ClientKey == "63001",
            "Fixed effects, conditional macro modes, missing effects or candidate definitions were flattened.");
        Require(catalog.GetDetail("C_ItemMall.ini", "10067")!.Description == "<script>原文保留</script>" &&
            catalog.GetDetail("C_Item.ini", "missing") is null && catalog.Search("%' OR 1=1 --").Total == 0,
            "Details substituted another source, altered raw markup, or used a keyword as SQL.");
        Expect<ArgumentException>(() => catalog.Search(source: "data_biology"));
        Expect<ArgumentException>(() => catalog.Search(category: "unknown-category"));
        Expect<ArgumentException>(() => catalog.Search(pageSize: 101));
        Expect<ArgumentException>(() => catalog.Search(page: 0));
        Expect<ArgumentException>(() => catalog.Search(qualityCode: -1));
        Expect<ArgumentException>(() => catalog.Search(qualityCode: 3, unknownQuality: true));
        Expect<ArgumentException>(() => catalog.GetDetail("source-injection", "10067"));
        Expect<InvalidDataException>(() => new ClientItemBrowseCatalog(path, new string('c', 64), dataset.PackageIndexSha256).Search());
        Expect<InvalidDataException>(() => new ClientItemBrowseCatalog(path, dataset.GameSha256, new string('c', 64)).Search());
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "GM browsing modified the resource database.");
        return Task.CompletedTask;
    }

    private static string Key(ItemBrowseRow row) => row.Source + ":" + row.ClientKey;
    private static string[] Item(string key, string name, string type, string stack)
    {
        var fields = Enumerable.Repeat("", 69).ToArray();
        fields[0] = key; fields[7] = name; fields[8] = type; fields[13] = "1"; fields[27] = stack;
        fields[17] = type switch { "not-a-type" => "未识别", "57" => "白色", "9" => "3", _ => "2" };
        fields[10] = "256"; fields[40] = "100";
        fields[22] = "63001;63002"; fields[53] = "0"; fields[68] = "0";
        return fields;
    }
    private static string Effects()
    {
        var f = Enumerable.Repeat("", 63).ToArray(); f[0] = "63001";
        f[9] = "2043"; f[10] = "5"; f[16] = "2043"; f[17] = "25"; f[18] = "2"; f[41] = "2";
        return "V.1|63|" + string.Join('|', f) + "|";
    }
    private static string Combos()
    {
        var rows = new List<string>();
        for (var category = 0; category < 2; category++)
        {
            var f = Enumerable.Repeat("", 26).ToArray(); f[0] = (20001 + category).ToString(); f[3] = "9#";
            f[4] = category.ToString(); f[5] = "1"; f[6] = "150"; f[7] = (1 + category).ToString(); f[8] = "1";
            f[23] = "0";
            if (category == 0) f[20] = "2"; else { f[11] = "10"; f[21] = "63001"; }
            rows.Add(string.Join('|', f) + "|");
        }
        return "V.1|26|" + string.Concat(rows);
    }
    private static string Items(params string[][] rows) => "V.1|69|" + string.Concat(rows.Select(row => string.Join('|', row) + "|"));
    private static ClientResourceSource Source(string name, string text, int hash)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload), "utf-8-sig", null,
            payload, ClientResourceDatasetLoader.Parse(name, "data", payload, translation: name.StartsWith("T_", StringComparison.Ordinal)));
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
