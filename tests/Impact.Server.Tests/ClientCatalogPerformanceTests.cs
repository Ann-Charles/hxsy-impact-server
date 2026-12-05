using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientCatalogPerformanceTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "catalog-performance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var sources = new[]
        {
            Source("C_Item.ini", Pipe(69, Item(70, "Ordinary name"), Item(71, "Untranslated name"),
                Item(72, "Malformed item", "invalid"), Item(73, "First duplicate"), Item(73, "Second duplicate")), 1),
            Source("T_Item_cn.ini", "V.1|3|1|8|9|70|普通中文名|说明|", 2),
            Source("C_ItemMall.ini", Pipe(69, Item(70, "Mall name")), 3),
            Source("T_ItemMall_cn.ini", "V.1|3|1|8|9|70|商城中文名|说明|", 4)
        };
        var dataset = new ClientResourceDataset("synthetic-catalog-snapshot", new string('a', 64), new string('b', 64), "{}", sources, []);
        ClientResourceImporter.Publish(path, dataset);
        var originalHash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var data = new ClientDataCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var catalog = new ClientItemCatalog(data);
        var items = new ItemDefinition?[32];
        Parallel.For(0, items.Length, index => items[index] = catalog.GetItem(70));
        var first = items[0] ?? throw new InvalidOperationException("Valid current item was missing.");
        Require(items.All(item => ReferenceEquals(first, item)) && ReferenceEquals(first, catalog.GetItem(70)),
            "Concurrent or repeated static item reads did not share their sample-bound definition.");
        Require(first.Name == "普通中文名" && catalog.GetItem(71)?.Name == "Untranslated name",
            "Cached typed definitions lost translated name precedence or the untranslated fallback.");
        Require(first.EffectIds.SequenceEqual(new uint[] { 40003, 40009 }) && first.EffectIds is not uint[],
            "A shared definition exposed a mutable effect array.");
        Expect<NotSupportedException>(() => ((IList<uint>)first.EffectIds)[0] = 1);
        Require(catalog.GetItem(999999) is null && catalog.GetItem(999999) is null,
            "Missing static definitions were fabricated.");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Expect<FormatException>(() => catalog.GetItem(72));
            Expect<InvalidDataException>(() => catalog.GetItem(73));
        }
        var detached = data.GetItem(70)!;
        detached.RawFields[7] = "caller mutation";
        Require(data.GetItem(70)!.RawFields[7] == "Ordinary name" && catalog.GetItem(70)!.Name == "普通中文名",
            "Typed caching introduced shared mutable raw fields.");
        var mall = new ClientItemCatalog(data, new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256));
        Require(mall.GetItem(70)?.Name == "商城中文名" && ReferenceEquals(mall.GetItem(70), mall.GetItem(70)),
            "Caching changed the existing mall-over-ordinary definition precedence.");
        Expect<InvalidDataException>(() => new ClientItemCatalog(
            new ClientDataCatalog(path, new string('c', 64), dataset.PackageIndexSha256)).GetItem(70));
        Expect<InvalidDataException>(() => new ClientItemCatalog(
            new ClientDataCatalog(path, dataset.GameSha256, new string('c', 64))).GetItem(70));
        Require(originalHash == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Catalog reads modified their reference database.");
        // Raw reads keep checking identity even after an earlier successful read.
        using (var writable = Open(path))
        {
            using var mutate = writable.CreateCommand();
            mutate.CommandText = "UPDATE dataset SET game_sha256=$hash WHERE singleton=1;";
            mutate.Parameters.AddWithValue("$hash", new string('c', 64));
            mutate.ExecuteNonQuery();
        }
        Expect<InvalidDataException>(() => data.GetItem(70));
        Expect<InvalidDataException>(() => new ClientItemCatalog(
            new ClientDataCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256)).GetItem(70));
        return Task.CompletedTask;
    }

    private static string[] Item(uint id, string name, string type = "57")
    {
        var fields = Enumerable.Repeat("", 69).ToArray();
        fields[0] = id.ToString(CultureInfo.InvariantCulture);
        fields[7] = name;
        fields[8] = type;
        fields[22] = "40003;0;40009";
        fields[27] = "99";
        return fields;
    }

    private static string Pipe(int columns, params string[][] rows) => "V.1|" + columns + "|"
        + string.Concat(rows.Select(row => string.Join('|', row) + "|"));

    private static ClientResourceSource Source(string name, string text, int hash)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, "data", "data/db/" + name, hash.ToString("x16", CultureInfo.InvariantCulture),
            ClientDatasetLoader.Hash(payload), "utf-8-sig", null, payload,
            ClientResourceDatasetLoader.Parse(name, "data", payload, translation: name.StartsWith("T_", StringComparison.Ordinal)));
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
