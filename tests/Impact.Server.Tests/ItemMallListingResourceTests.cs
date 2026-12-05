using System.Buffers.Binary;
using System.Text;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ItemMallListingResourceTests
{
    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("mall-icon-index");
        var database = Path.Combine(temporary.Path, "reference.db");
        var indexPath = Path.Combine(temporary.Path, "packageindex");
        // Independent current resource hash from the recorded W20101 item icon.
        const ulong key = 0xcb4ad1e429295431;
        byte[] index = new byte[28];
        BinaryPrimitives.WriteUInt32LittleEndian(index, 0x20190503);
        BinaryPrimitives.WriteUInt64LittleEndian(index.AsSpan(4), key);
        BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(12), 123u ^ (uint)(key & uint.MaxValue));
        BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(16), 8320u ^ (uint)(key & uint.MaxValue));
        File.WriteAllBytes(indexPath, index);
        var indexHash = ClientDatasetLoader.Hash(index);
        var gameHash = new string('a', 64);
        string Row(uint id, string name, string icon)
        {
            var fields = Enumerable.Repeat("", 69).ToArray();
            fields[0] = id.ToString(); fields[1] = icon; fields[7] = name;
            fields[8] = "57"; fields[12] = "2"; fields[27] = "5";
            return string.Join('|', fields) + "|";
        }
        ClientResourceSource Source(string name, string text, int ordinal)
        {
            var payload = Encoding.UTF8.GetBytes(text);
            return new(name, "data", "data/db/" + name, ordinal.ToString("x16"), ClientDatasetLoader.Hash(payload),
                "utf-8-sig", null, payload,
                ClientResourceDatasetLoader.Parse(name, "data", payload, translation: name.StartsWith("T_", StringComparison.Ordinal)));
        }
        var dataset = new ClientResourceDataset("icon-index-fixture", gameHash, indexHash, "{}",
        [
            Source("C_Item.ini", "V.1|69|" + Row(1001, "ordinary", "W20101"), 1),
            Source("C_ItemMall.ini", "V.1|69|" + Row(40001, "valid", "W20101") +
                Row(40002, "missing", "I12345") + Row(40003, "廢棄可用", "W20101") + Row(40004, "empty", ""), 2),
            Source("T_ItemMall_cn.ini", "V.1|3|1|8|9|40001|正常商品|描述|40002|缺资源商品|描述|40003|正常译名|描述|40004|空图标商品|描述|", 3)
        ], []);
        ClientResourceImporter.Publish(database, dataset);
        var resources = new ClientResourceCatalog(database, gameHash, indexHash);
        ClientItemCatalog Items() => new(new ClientDataCatalog(database, gameHash, indexHash), resources);
        Require(Items().ListableMallItems.Count == 0, "Missing index evidence sold guessed icons.");
        Require(ClientPackageResourceIndex.ResourceHash("ui/itemicon/w20101.dds") == key,
            "Virtual-directory resource hash ordering differs from the current index.");
        Require(ClientPackageResourceIndex.AppendItemIcons(database, indexPath, gameHash, indexHash) == 2,
            "Icon references were duplicated or omitted.");
        var facts = resources.GetPackageResources();
        Require(facts["ui/itemicon/w20101.dds"] is { Present: true, Offset: 123, UncompressedSize: 8320 } &&
            facts["ui/itemicon/i12345.dds"] is { Present: false, Offset: null, UncompressedSize: null }, "Index facts or XOR decoding differ.");
        var items = Items();
        Require(items.ListableMallItems.Select(i => i.Id).SequenceEqual(new uint[] { 40001 }) &&
            items.MallItems.Count == 4 && items.GetItem(40003)?.Name == "正常译名" && items.GetItem(40002) is not null,
            "Listing cleanup deleted definitions needed by existing inventory or deliveries.");
        Require(items.ListableMallItems.Single().ListingBodyTypeMask == 2 && items.MallListingIssues.Count == 3,
            "Raw body mask or exclusion diagnostics were lost.");
        using (var db = new SqliteConnection($"Data Source={database};Pooling=False"))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "ALTER TABLE package_resource_index RENAME COLUMN uncompressed_size TO container_size;";
            sql.ExecuteNonQuery();
        }
        ClientPackageResourceIndex.AppendItemIcons(database, indexPath, gameHash, indexHash);
        Require(resources.GetPackageResources()["ui/itemicon/w20101.dds"].UncompressedSize == 8320,
            "Initial index size label was not migrated without changing resource facts.");
        File.WriteAllBytes(indexPath, [.. index, 0]);
        try
        {
            ClientPackageResourceIndex.AppendItemIcons(database, indexPath, gameHash, indexHash);
            throw new InvalidOperationException("Changed packageindex was imported.");
        }
        catch (InvalidDataException) { }
        Require(resources.GetPackageResources().Count == 2, "Rejected index changed committed canonical facts.");
        temporary.Complete();
        return Task.CompletedTask;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
