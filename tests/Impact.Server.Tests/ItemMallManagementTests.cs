using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ItemMallManagementTests
{
    public static async Task Run()
    {
        using var directory = new SqliteTestDirectory("mall-management-tests");
        var path = Path.Combine(directory.Path, "mall.db");
        var store = new ItemMallManagementStore(path);
        var other = new ItemMallManagementStore(path);
        Require(store.Catalog().Products.Count == 0, "Empty managed store generated resource listings.");
        var capture = Capture();
        var parsed = ItemMallCatalogImport.Parse(capture);
        Require(parsed.Products.Count == 2 && parsed.Products[0].Text32Raw == "合成采集字段" &&
            parsed.Products[0].Field20Raw == 0x123456789abcdef0UL && parsed.Products[1].Category == 202 &&
            !parsed.Products[1].Purchasable, "Captured tuple/unknown fields or currency isolation changed.");
        var revision = store.ImportCatalog(capture, "synthetic-complete-S362", 1, "合成目录导入");
        Require(other.Snapshot().Products.Count == 0, "Snapshot read synchronously refreshed another process's catalog.");
        other.Reload(); // Stand-in for the host's background refresh; readers never perform I/O.
        Require(revision == 2 && other.Snapshot().Products.Count == 2, "Published cross-process catalog not visible.");
        Expect<ArgumentException>(() => store.ImportCatalog(capture, "test", revision, "不得覆盖编辑结果"));
        Expect<InvalidDataException>(() => ItemMallCatalogImport.Parse(capture[..^1]));
        var unfinished = capture.ToArray(); unfinished[^1] = 0;
        Expect<InvalidDataException>(() => ItemMallCatalogImport.Parse(unfinished));
        Expect<InvalidDataException>(() => ItemMallCatalogImport.Parse(capture.Concat(new byte[] { 0 }).ToArray()));
        Expect<ArgumentException>(() => store.ArchivePacket(new PacketWriter(48600).U32(42).U32(0).Build(), "ordinary_mall", "must-not-archive-wallet"));

        var business = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(business); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("managed-mall-test");
        var character = characters.Create(account, 0, "商城维护", 4, []);
        var inventory = new InventoryStore(business, id => id == 1001 ? new(id, 99, 0, null, null, "测试物品") : null);
        inventory.EnsureInitial(account, character.Id, "managed-test", [new(0, 5)], []);
        await using var configuration = new ServerRuntimeConfiguration(business);
        var mall = new ItemMallStore(business, inventory, store, configuration);
        var balance = mall.GetBalance(account).Primary;
        var oldVersion = mall.Catalog.Version;
        Require(mall.Purchase(account, character.Id, new(202, 2, 1, oldVersion)).Status == 99 &&
            mall.GetBalance(account).Primary == balance, "GP purchase debited AKP.");
        Require(mall.Purchase(account, character.Id, new(102, 1, 1, oldVersion)).Status == 0 &&
            mall.GetBalance(account).Primary == balance - 19, "Imported ordinary purchase bypassed configured price.");
        var pending = mall.Pending(account).Single();
        var row = store.Snapshot().Products.First();
        revision = store.Save(row with { Product = row.Product with { Price = 25 } }, 102, 1, revision, "调整单价");
        other.Reload();
        Require(other.Snapshot().Revision == revision && mall.Catalog.Version != oldVersion,
            "Save did not invalidate live catalog/version cache.");
        Require(mall.Purchase(account, character.Id, new(102, 1, 1, oldVersion)).Status == 99,
            "Old-page price was accepted after maintenance.");
        Expect<InvalidOperationException>(() => other.Save(row, 102, 1, revision - 1, "过期编辑"));
        Expect<SqliteException>(() => store.Save(row with { Product = row.Product with { Category = 202, Position = 2, Purchasable = false } }, 102, 1, revision, "冲突位置"));
        Require(store.Snapshot().Revision == revision && store.Snapshot().Products.Count == 2,
            "Conflicting move partially removed original row or advanced revision.");
        revision = store.Save(row with { Enabled = false }, 102, 1, revision, "下架");
        Require(mall.Catalog.Products.All(p => p.Category != 102) && mall.Purchase(account, character.Id,
            new(102, 1, 1, mall.Catalog.Version)).Status == 99, "Unlisted product remained purchasable.");
        Require(mall.Claim(account, character.Id, pending.Id).Status == 0 && inventory.Get(account, character.Id).Items.Single().Quantity == 1,
            "Maintenance destroyed a committed delivery.");
        revision = store.Delete(102, 1, revision, "删除已下架条目");
        Require(new ItemMallManagementStore(path).Snapshot().Products.Count == 1 && store.History().Count == 4,
            "Independent store/audit did not persist.");

        var many = new ItemMallCatalog(90, Enumerable.Range(1, 1500).Select(i =>
            new ItemMallProduct(102, (ushort)i, 1001, 1, 5) { Text32Raw = new string('中', 100), Text34Raw = "说明" }).ToArray());
        var packets = ItemMallPackets.CatalogChunks(many).ToArray();
        Require(packets.Length > 1 && packets.All(p => p.Length <= GameConnection.MaximumPayload) &&
            packets.Count(p => p[^1] == 1) == 1 && packets[^1][^1] == 1,
            "Variable UTF-8 capture rows overflowed frames or completed early.");
        Configuration(Path.Combine(directory.Path, "configuration.db"));
        directory.Complete();
    }

    private static void Configuration(string path)
    {
        var store = new ItemMallManagementStore(path);
        var revision = store.ImportCatalog(Capture(), "fixture", 1, "目录配置测试");
        var other = new ItemMallManagementStore(path);
        var before = other.Catalog();
        var tree = store.Configuration().Tree;
        tree = tree with { Nodes = tree.Nodes.Select(n => n.Category == 102 && n.Page == 0 ? n with { Enabled = false, Label = "GM定制外观", Order = 99 } : n).ToArray() };
        revision = store.SaveTree(tree, revision, "停用父分类");
        other.Reload();
        Require(other.Catalog().Version != before.Version && other.Catalog().Products.All(p => p.Category != 102) &&
            store.Snapshot().Products.Count == 2, "Parent visibility failed or destroyed product rows.");
        var withSearch = ItemMallPackets.Catalog(other.Catalog());
        tree = tree with { Nodes = tree.Nodes.Select(n => n.Category == 109 && n.Page == 0 ? n with { Enabled = false } : n).ToArray() };
        revision = store.SaveTree(tree, revision, "停用AKP检索控件");
        other.Reload();
        var withoutSearch = ItemMallPackets.Catalog(other.Catalog());
        Require(System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(withSearch.AsSpan(8)) ==
            System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(withoutSearch.AsSpan(8)) + 2,
            "Search tree toggle did not suppress native non-purchase selector rows.");
        Expect<InvalidOperationException>(() => store.SaveTree(tree, revision - 1, "过期树配置"));
        Expect<ArgumentException>(() => store.SaveTree(tree with { Nodes = tree.Nodes.Append(tree.Nodes[0]).ToArray() }, revision, "重复节点"));
        Expect<ArgumentException>(() => store.SaveTree(tree with { Nodes = [new(110, 0, "不支持", 0, true)] }, revision, "未知分类"));
        var serialized = System.Text.Json.JsonSerializer.Serialize(store.Snapshot().Products[0].Product);
        Require(serialized.Contains("\"Field20Raw\":\"1311768467463790320\""), "64-bit capture data loses precision in GM JavaScript.");
        var alchemy = AlchemyCapture();
        var parsed = MallActivityImport.Alchemy(alchemy);
        Require(parsed.Header1Raw == 3 && parsed.Header2Raw == 7 && parsed.Alchemy.Single().Field10Raw == 0xfedcba98 &&
            parsed.Wish.Single().TargetWishValue == 600, "Activity raw fields/parallel vectors changed.");
        Expect<InvalidDataException>(() => MallActivityImport.Alchemy(alchemy[..^1]));
        Expect<InvalidDataException>(() => MallActivityImport.Alchemy(alchemy.Concat(new byte[] { 0 }).ToArray()));
        var mismatch = alchemy.ToArray(); mismatch[10] = 0;
        Expect<InvalidDataException>(() => MallActivityImport.Alchemy(mismatch));
        var hero = new PacketWriter(46458).U32(777).U16(1).U32(123).U32(1001).U32(2).U32(1500).U32(6).Byte(9).U32(10060)
            .U16(1).U32(123).U32(1).U32(2).U32(3).U32(4).U32(5).Build();
        Require(MallActivityImport.Hero(hero).Single().BaseTarget == 1500, "Hero account state entered reward configuration.");
        Expect<InvalidDataException>(() => MallActivityImport.Hero(hero[..^1]));
        store.ArchivePacket(alchemy, "alchemy", "fixture"); store.ArchivePacket(hero, "hero_expedition", "fixture");
        revision = store.ImportArchivedActivities(revision, "归档导入");
        var activities = other.Configuration().Activities;
        Require(activities.Alchemy.Length == 1 && activities.Wish.Length == 1 && activities.Hero.Length == 1, "Archive initialization failed.");
        Expect<ArgumentException>(() => store.ImportArchivedActivities(revision, "不得覆盖"));
        activities = activities with { Alchemy = [activities.Alchemy[0] with { Quantity = 3, Enabled = false }] };
        revision = store.SaveActivities(activities, revision, "调整奖励");
        Expect<InvalidOperationException>(() => other.SaveActivities(activities, revision - 1, "过期活动配置"));
        Expect<ArgumentException>(() => store.SaveActivities(activities with { Hero = [activities.Hero[0] with { Quantity = 65536 }] }, revision, "显示溢出"));
        Expect<ArgumentException>(() => store.SaveActivities(activities with { Alchemy = [activities.Alchemy[0], activities.Alchemy[0]] }, revision, "重复格子"));
        var restarted = new ItemMallManagementStore(path).Configuration();
        Require(restarted.Revision == revision && restarted.Activities.Alchemy.Single().Quantity == 3 &&
            restarted.Activities.Alchemy.Single().Field10Raw == 0xfedcba98 && restarted.Tree.Nodes.Single(n => n.Category == 102 && n.Page == 0).Label == "GM定制外观",
            "Restart reset operator configuration or discarded raw fields.");
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM mall_configuration WHERE section='tree-layout-version'; UPDATE mall_configuration SET value_json=$tree WHERE section='tree';";
            command.Parameters.AddWithValue("$tree", System.Text.Json.JsonSerializer.Serialize(tree with { Nodes = tree.Nodes.Where(n => n.Category % 100 != 9).ToArray() }));
            command.ExecuteNonQuery();
        }
        var migrated = new ItemMallManagementStore(path).Configuration();
        Require(migrated.Revision == revision + 1 && migrated.Tree.Nodes.Count(n => n.Category % 100 == 9) == 9 &&
            !migrated.Tree.Nodes.Single(n => n.Category == 102 && n.Page == 0).Enabled && migrated.Activities.Alchemy.Single().Quantity == 3,
            "Additive search-node migration reset existing tree or activity edits.");
        Require(new ItemMallManagementStore(path).Configuration().Revision == migrated.Revision, "Migration repeated on every constructor.");
    }
    private static byte[] AlchemyCapture()
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
        writer.Write((ushort)13481); writer.Write((ushort)3); writer.Write((ushort)7);
        // One kind5 reward + one wish candidate, independent native vector layout.
        ushort[] shortValues = [5, 4, 6, 0, 2, 11, 12, 13, 14, 0, 0, 5, 5, 0, 1, 0];
        uint[] longValues = [0, 0, 0, 1001, 0, 0, 0, 0, 0, 0xfedcba98, 325, 0, 0, 1001, 0, 600];
        for (var index = 0; index < 16; index++)
        {
            writer.Write((ushort)1);
            if (index is 3 or 9 or 10 or 13 or 15) writer.Write(longValues[index]); else writer.Write(shortValues[index]);
        }
        writer.Flush(); return stream.ToArray();
    }

    // Two independently laid-out wire rows; currencies differ but share an existing item definition.
    private static byte[] Capture()
    {
        var packet = new PacketWriter(362).U16(9).U32(123).U16(2);
        packet.U16(102).U16(1).U32(1001).U16(1).U32(19).U32(0).U16(0)
            .U32(0x9abcdef0).U32(0x12345678).U32(7).String("合成采集字段").String("测试原文")
            .U32(8).U16(0).U16(2).U16(0).U16(2).U16(0).U16(0);
        packet.U16(202).U16(2).U32(1001).U16(2).U32(9).U32(0).U16(0)
            .U32(0).U32(0).U32(0).String("").String("").U32(0)
            .U16(0).U16(1).U16(0).U16(65535).U16(0).U16(0);
        return packet.String("").Byte(1).Build();
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
