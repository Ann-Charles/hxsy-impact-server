using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ClientResourceTests
{
    public static Task Run()
    {
        var big5 = ClientResourceDatasetLoader.Parse("C_Test.ini", "data",
            [.. Encoding.ASCII.GetBytes("V.1|2|1|"), 0xA1, 0x45, (byte)'|'], "big5");
        Require(big5.Single().Records.Single().Fields[1] == "\u2027", "Windows Big5 code page 950 changed punctuation.");
        byte[] cp950Extension = [0xF9, 0xD6]; // CP950 碁; rejected by Python's plain Big5 codec.
        Require(ClientResourceDatasetLoader.ResolveExportEncoding(cp950Extension, "latin-1") == "big5" &&
            ClientResourceDatasetLoader.Parse("Motion.ini", "config",
                [.. Encoding.ASCII.GetBytes("DB0="), .. cp950Extension], "big5").Single().Records.Single().Fields[1] == "碁",
            "Legacy Latin-1 exports did not recover lossless Windows CP950 text.");
        Require(ClientResourceDatasetLoader.ResolveExportEncoding([0x81], "latin-1") == "latin-1" &&
            ClientResourceDatasetLoader.ResolveExportEncoding(Encoding.UTF8.GetBytes("中文"), "latin-1") == "utf-8-sig",
            "Encoding recovery replaced unknown bytes or failed to preserve UTF-8.");
        var directory = Path.Combine("work", "tmp", "tests", "resources-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var item = Enumerable.Repeat("", 69).ToArray();
        item[0] = "0010067";
        item[7] = "多行\r\n原文";
        item[8] = "2";
        item[13] = "1";
        item[27] = "0005";
        var node = Enumerable.Repeat("", 89).ToArray();
        node[0] = "2";
        node[1] = "地圖";
        node[11] = "S001";
        var biology = Enumerable.Repeat("", 71).ToArray();
        biology[0] = "7";
        biology[5] = "生物";
        var mallItem = item.ToArray();
        mallItem[0] = "0040001";
        mallItem[7] = "Mall potion";
        mallItem[8] = "57";
        mallItem[27] = "5";
        mallItem[22] = "63001";
        var mallEquipment = mallItem.ToArray();
        mallEquipment[0] = "40003";
        mallEquipment[27] = "0";
        mallEquipment[53] = "30";
        mallEquipment[68] = "8192";
        var invalidMallItem = mallItem.ToArray();
        invalidMallItem[0] = "65045";
        invalidMallItem[8] = "Malformed source type";
        var sources = new[]
        {
            Source("C_Item.ini", Pipe(69, item), 1),
            Source("T_Item_cn.ini", "V.1|3|1|8|9|10067|中文物品|描述|", 2),
            Source("C_Biology.ini", Pipe(71, biology), 3),
            Source("T_Biology_cn.ini", "V.1|2|1|6|7|中文生物|", 4),
            Source("C_Node.ini", Pipe(89, node), 5),
            Source("T_Node_cn.ini", "V.1|13|1|2|3|4|5|6|7|8|9|10|11|12|13|2|中文地圖||||||||||||", 6),
            Source("T_Enchant_cn.ini", "V.3|6|1|6|58|59|60|61|146983|重複|||說明||146983|重複|||說明||", 7),
            Source("C_MonsterStep.ini", "|V.1|4|M001|步態|1.13|8.6|", 8),
            Source("resource_0000000000000009", "V.1,3,\r\n77,1,first,\r\n77,2,second,\r\n", 9),
            Source("Motion.ini", "[INFO]\r\nVersion=106\r\n[Table]\r\nDB0=model,1,,\r\n", 10, "config"),
            Source("S001.ini", "[biology],\r\n1,7,A,\r\n2,7,,B,\r\n[event],\r\nEvent_Message(1,2),\r\n[dynamic_block],\r\n" +
                string.Join(',', Enumerable.Range(0, 2100).Select(i => i == 2050 ? "" : i.ToString())) + ",\r\n", 11, "scene"),
            Source("C_ItemMall.ini", "V.1|69|" + string.Join('|', mallItem) + "|" +
                string.Join('|', mallEquipment) + "|" + string.Join('|', invalidMallItem) + "|", 13),
            Source("T_ItemMall_cn.ini", "V.1|3|1|8|9|40001|商城药水|描述|40003|商城装备|描述|", 14)
        };
        var dataset = new ClientResourceDataset("synthetic-full", new string('a', 64), new string('b', 64), "{}",
            sources, [new ClientMapSceneLink(2, "S001")]);
        ClientResourceImporter.Publish(path, dataset);
        var catalog = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var itemRow = catalog.GetByClientId("C_Item.ini", 10067).Single();
        Require(itemRow.Id != 10067 && itemRow.ClientKey == "0010067" && itemRow.Fields[7] == "多行\r\n原文",
            "Autoincrement identity replaced or corrupted the client key.");
        var definition = new ClientDataCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetItem(10067);
        Require(definition?.Id == 10067 && definition.NameCn == "中文物品" && definition.RawFields[27] == "0005",
            "Server item lookup switched to internal row identity.");
        var referenceHash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var itemCatalog = new ClientItemCatalog(new ClientDataCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256), catalog);
        Require(itemCatalog.MallItems.Select(value => value.Id).SequenceEqual(new uint[] { 40001, 40003 }) &&
            itemCatalog.GetItem(40001) is { Name: "商城药水", MaxStack: 5, RequiredLevel: 1 } &&
            itemCatalog.GetItem(40001)!.EffectIds.SequenceEqual(new uint[] { 63001 }) &&
            itemCatalog.GetItem(40003) is { WireUsesDurability: true, InitialDurability: 30, ClassMask: 8192 } &&
            itemCatalog.GetItem(10067)?.Id == 10067 && itemCatalog.GetItem(65045) is null &&
            itemCatalog.MallIssues.Count == 1, "Mall definitions did not use original IDs, translations or validated item fields.");
        var listings = ItemMallCatalog.FromMallItems(itemCatalog.MallItems, 17, 1);
        Require(listings.Version > 2 && listings.Products.Count == 3 &&
            listings.Products.Where(p => p.Category == 105).Select(p => p.TemplateId)
                .SequenceEqual(new uint[] { 40001, 40003 }) && listings.Products.All(p => p.Price == 17),
            "Mall listings retained hardcoded templates or lost validated source rows.");
        Require(ItemMallCatalog.FromMallItems(itemCatalog.MallItems.Reverse().ToArray(), 17, 1).Version == listings.Version &&
            ItemMallCatalog.FromMallItems(itemCatalog.MallItems, 18, 1).Version != listings.Version &&
            ItemMallCatalog.FromMallItems(itemCatalog.MallItems, 17, 2).Version != listings.Version,
            "Mall price/recommendation changes did not invalidate stale catalog versions deterministically.");
        var business = new CharacterStore(Path.Combine(directory, "mall-business.db"));
        business.Initialize();
        var account = business.GetOrCreateLocalAccount("mall-reference-test");
        var character = business.Create(account, 0, "资料商城", 4, []);
        var inventory = new InventoryStore(business.DatabasePath, itemCatalog.GetItem);
        inventory.EnsureInitial(account, character.Id, "mall-reference", [new(0, 2)], []);
        var mallStore = new ItemMallStore(business.DatabasePath, inventory, listings, 1000);
        Require(mallStore.Purchase(account, character.Id, new(102, 1, 7, listings.Version)).Status == 99 &&
            mallStore.GetBalance(account).Primary == 1000, "A product could be purchased through an unrelated category.");
        Require(mallStore.Purchase(account, character.Id, new(105, 1, 7, listings.Version)).Balance.Primary == 881 &&
            mallStore.Claim(account, character.Id, mallStore.Pending(account).Single().Id).Status == 0 &&
            inventory.Get(account, character.Id).Items.All(value => value.TemplateId == 40001 && value.Quantity <= 5) &&
            inventory.Get(account, character.Id).Items.Sum(value => value.Quantity) == 7,
            "Database-sourced mall purchase/claim did not persist template IDs and obey stack limits.");
        Require(referenceHash == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Mall queries modified the reference DB.");
        var policyPath = Path.Combine(directory, "item-mall.local.json");
        Require(ItemMallLocalPolicy.Load(policyPath) == new ItemMallLocalPolicy(), "Missing local policy changed defaults.");
        File.WriteAllText(policyPath, "{\"unitPrice\":17,\"recommendedCount\":1}");
        Require(ItemMallLocalPolicy.Load(policyPath) == new ItemMallLocalPolicy(17, 1), "Mall local price policy was ignored.");
        File.WriteAllText(policyPath, "{\"unitPrice\":0}");
        Expect<InvalidDataException>(() => ItemMallLocalPolicy.Load(policyPath));
        var duplicates = catalog.GetByClientId("T_Enchant_cn.ini", 146983);
        Require(duplicates.Count == 2 && duplicates.Select(row => row.Id).Distinct().Count() == 2,
            "Duplicate client IDs were discarded or collided.");
        Require(catalog.GetByClientKey("C_MonsterStep.ini", "M001").Single().ClientId is null,
            "String source key was assigned a fake numeric client ID.");
        Require(catalog.GetByClientId("resource_0000000000000009", 77).Count == 2,
            "Comma composite records were merged.");
        Require(catalog.GetByClientKey("Motion.ini", "DB0").Single().ValueRaw == "model,1,,",
            "INI key, value or empty fields changed.");
        Require(catalog.GetSceneForMap(2) == "S001", "Map association used row ID as client ID.");
        var sceneRows = catalog.GetSceneSection("S001", "biology");
        Require(sceneRows.Count == 2 && sceneRows[0].Fields.Length == 3 && sceneRows[1].Fields.Length == 4 &&
            sceneRows[1].Fields[2] == "", "Variable scene fields were truncated or padded as original fields.");
        var wide = catalog.GetSceneSection("S001", "dynamic_block").Single();
        Require(wide.Fields.Length == 2100 && wide.Fields[2050] == "" && wide.Fields[2099] == "2099",
            "Long scene arrays lost fields or empty values.");
        using (var connection = Open(path))
        {
            using var query = connection.CreateCommand();
            query.CommandText = "SELECT sql FROM sqlite_master WHERE type='table' AND name<>'sqlite_sequence';";
            using (var reader = query.ExecuteReader())
                while (reader.Read()) Require(reader.GetString(0).Contains("id INTEGER PRIMARY KEY AUTOINCREMENT", StringComparison.Ordinal),
                    "A reference table lacks the unified autoincrement key.");
            query.CommandText = "SELECT item_type,required_level,stack_limit FROM items WHERE client_id=10067;";
            using var values = query.ExecuteReader();
            Require(values.Read() && values.GetInt32(0) == 2 && values.GetInt32(2) == 5, "Numeric item filters differ.");
        }
        var earlierScene = Source("S000.ini", "[biology],\r\n9,7,first,\r\n", 12, "scene");
        var expanded = dataset with { Sources = [earlierScene, .. sources] };
        ClientResourceImporter.Publish(path, expanded);
        Require(catalog.GetByClientId("C_Item.ini", 10067).Single().Id == itemRow.Id &&
            catalog.GetSceneSection("S001", "biology").Select(row => row.Id).SequenceEqual(sceneRows.Select(row => row.Id)),
            "Same-version rebuild changed existing source row identities.");
        Require(catalog.GetSceneSection("S000", "biology").Single().Id > sceneRows.Max(row => row.Id),
            "New shared scene rows collided with reserved existing identities.");
        var original = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        Expect<InvalidDataException>(() => ClientResourceImporter.Publish(path, dataset));
        Expect<InvalidDataException>(() => ClientResourceImporter.Publish(path, expanded with { GameSha256 = new string('c', 64) }));
        var changedFields = item.ToArray();
        changedFields[7] = "corrupt";
        var corrupted = sources[0] with
        {
            Tables = [sources[0].Tables[0] with { Records = [new ClientResourceRecord(0, changedFields)] }]
        };
        Expect<InvalidDataException>(() => ClientResourceImporter.Publish(path, expanded with
        {
            Sources = expanded.Sources.Select(source => source.Name == corrupted.Name ? corrupted : source).ToArray()
        }));
        Require(ClientDatasetLoader.Hash(File.ReadAllBytes(path)) == original, "Rejected rebuild modified the database.");
        Expect<InvalidDataException>(() => new ClientResourceCatalog(path, dataset.GameSha256, new string('c', 64)).GetByClientId("C_Item.ini", 10067));
        // Reusing a native read-only connection must not cache identity checks
        // or miss a changed snapshot. The same catalog must reject and then
        // recover after the dataset hash is restored.
        using (var writer = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            writer.Open(); using var update = writer.CreateCommand();
            update.CommandText = "UPDATE dataset SET game_sha256=$hash WHERE singleton=1;";
            var hash = update.Parameters.AddWithValue("$hash", new string('d', 64));
            update.ExecuteNonQuery();
            Expect<InvalidDataException>(() => catalog.GetByClientId("C_Item.ini", 10067));
            hash.Value = dataset.GameSha256; update.ExecuteNonQuery();
        }
        Require(catalog.GetByClientId("C_Item.ini", 10067).Single().ClientId == 10067,
            "Pooled reference connection retained a rejected identity or stale snapshot.");
        return Task.CompletedTask;
    }

    private static string Pipe(int columns, string[] fields) => "V.1|" + columns + "|\r\n" + string.Join('|', fields) + "|";

    private static ClientResourceSource Source(string name, string text, int hash, string kind = "data")
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new ClientResourceSource(name, kind, (kind == "scene" ? "data/scene/" : "data/db/") + name,
            hash.ToString("x16"), ClientDatasetLoader.Hash(payload), "utf-8-sig",
            kind == "scene" ? Path.GetFileNameWithoutExtension(name) : null, payload,
            ClientResourceDatasetLoader.Parse(name, kind, payload, translation: name.StartsWith("T_", StringComparison.Ordinal)));
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
