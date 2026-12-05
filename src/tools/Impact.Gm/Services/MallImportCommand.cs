using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Protocol;
using Impact.Service.Hosting;
using Npgsql;
using NpgsqlTypes;

namespace Impact.Gm.Services;

public static class MallImportCommand
{
    public static void Run(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("--mall-import <complete S362.bin> [filtered packets.jsonl ...]");
        var databases = BusinessRuntimeSettings.LoadForGameAsync(Environment.CurrentDirectory,clientRole:"gm").GetAwaiter().GetResult();
        try { RunWithTarget(args, databases.Mall); }
        finally { databases.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }

    public static void RunSeedAll(string[] args)
    {
        var workspace = Environment.CurrentDirectory;
        var dryRun = args.Contains("--dry-run");
        var includeUnqualified = args.Contains("--include-all");
        uint unitPrice = 50;
        ushort newArrivalCount = 6;
        foreach (var arg in args.Skip(1))
        {
            if (arg.StartsWith("--", StringComparison.Ordinal)) continue;
            if (uint.TryParse(arg, out var parsed) && parsed > 0) unitPrice = parsed;
        }

        var resources = ClientResourceIdentity.OpenData(workspace);
        var itemsCatalog = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var selected = includeUnqualified ? itemsCatalog.MallItems : itemsCatalog.ListableMallItems;
        var mallCatalog = ItemMallCatalog.FromMallItems(selected, unitPrice, newArrivalCount);
        var tree = MallTreeConfiguration.Default();
        var allowed = mallCatalog.Products.Where(tree.Allows).ToArray();
        var chunks = ItemMallPackets.CatalogChunks(mallCatalog).ToArray();
        var totalWireBytes = chunks.Sum(chunk => (long)chunk.Length);

        Console.WriteLine($"C_ItemMall.ini total valid={itemsCatalog.MallItems.Count}, skippedParse={itemsCatalog.MallIssues.Count}");
        Console.WriteLine($"Listable (icon/name verified)={itemsCatalog.ListableMallItems.Count}, excludedByPolicy={itemsCatalog.MallListingIssues.Count}");
        Console.WriteLine($"Generated mall products={mallCatalog.Products.Count} (allowedByTree={allowed.Length}), unitPrice={unitPrice} AKP, newArrivals={newArrivalCount}");
        Console.WriteLine($"S362 wire chunks={chunks.Length}, totalWireBytes={totalWireBytes:N0} ({totalWireBytes / 1024.0:F1} KB)");
        foreach (var group in mallCatalog.Products.GroupBy(p => p.Category).OrderBy(g => g.Key))
            Console.WriteLine($"  category {group.Key}: {group.Count()} products");

        if (dryRun) return;

        var bizJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(workspace, "work", "runtime", "business-database.local.json")));
        var optionsRel = bizJson.RootElement.GetProperty("optionsFile").GetString()!;
        var mallSchema = bizJson.RootElement.GetProperty("mallSchema").GetString()!;
        var pg = PostgresDatabaseOptions.Load(Path.Combine(workspace, optionsRel));
        var csb = new NpgsqlConnectionStringBuilder
        {
            Host = pg.Host,
            Port = pg.Port,
            Database = pg.Database,
            Username = pg.Username,
            Password = pg.Password,
            SslMode = Enum.TryParse<SslMode>(pg.SslMode, true, out var ssl) ? ssl : SslMode.Prefer,
            CommandTimeout = 120,
        };

        var nameById = selected.ToDictionary(item => item.Id, item => item.Name);
        long newRevision;
        using (var conn = new NpgsqlConnection(csb.ConnectionString))
        {
            conn.Open();
            using var tx = conn.BeginTransaction();
            using (var setPath = new NpgsqlCommand($"SET LOCAL search_path TO \"{mallSchema}\";", conn, tx))
                setPath.ExecuteNonQuery();

            long oldRevision;
            using (var revCmd = new NpgsqlCommand("SELECT revision FROM mall_meta WHERE id = 1 FOR UPDATE;", conn, tx))
                oldRevision = (long)revCmd.ExecuteScalar()!;

            long oldCount;
            using (var cntCmd = new NpgsqlCommand("SELECT count(*) FROM mall_products;", conn, tx))
                oldCount = (long)cntCmd.ExecuteScalar()!;

            using (var delBindings = new NpgsqlCommand("DELETE FROM mall_product_limit_bindings;", conn, tx))
                delBindings.ExecuteNonQuery();
            using (var delProducts = new NpgsqlCommand("DELETE FROM mall_products;", conn, tx))
                delProducts.ExecuteNonQuery();

            using (var ins = new NpgsqlCommand(
                "INSERT INTO mall_products(category, position, label, enabled, product_json) VALUES(@category, @position, @label, 1, @json);",
                conn, tx))
            {
                var pCat = ins.Parameters.Add("@category", NpgsqlDbType.Bigint);
                var pPos = ins.Parameters.Add("@position", NpgsqlDbType.Bigint);
                var pLabel = ins.Parameters.Add("@label", NpgsqlDbType.Text);
                var pJson = ins.Parameters.Add("@json", NpgsqlDbType.Jsonb);
                ins.Prepare();

                foreach (var product in mallCatalog.Products)
                {
                    var label = nameById.TryGetValue(product.TemplateId, out var n) ? n : "";
                    if (label.Length > 200) label = label[..200];
                    pCat.Value = (long)product.Category;
                    pPos.Value = (long)product.Position;
                    pLabel.Value = label;
                    pJson.Value = JsonSerializer.Serialize(product);
                    ins.ExecuteNonQuery();
                }
            }

            newRevision = oldRevision + 1;
            var reason = $"批量上架 C_ItemMall.ini 全部有效商品 ({mallCatalog.Products.Count} 条, 单价 {unitPrice} AKP)";
            var beforeJson = JsonSerializer.Serialize(new { previousCount = oldCount });
            var afterJson = JsonSerializer.Serialize(new { count = mallCatalog.Products.Count, unitPrice, newArrivalCount });
            using (var auditCmd = new NpgsqlCommand(
                "UPDATE mall_meta SET revision = @rev WHERE id = 1; " +
                "INSERT INTO mall_audit(revision, action, reason, before_json, after_json) VALUES(@rev, 'bulk-seed', @reason, @before, @after);",
                conn, tx))
            {
                auditCmd.Parameters.AddWithValue("@rev", newRevision);
                auditCmd.Parameters.AddWithValue("@reason", reason);
                auditCmd.Parameters.Add("@before", NpgsqlDbType.Jsonb).Value = beforeJson;
                auditCmd.Parameters.Add("@after", NpgsqlDbType.Jsonb).Value = afterJson;
                auditCmd.ExecuteNonQuery();
            }

            tx.Commit();
        }

        Console.WriteLine($"Committed to PostgreSQL schema={mallSchema}, revision={newRevision}, products={mallCatalog.Products.Count}.");
        var publication = ServiceSnapshotPublisher.PublishAsync(
            workspace, ServiceSnapshotKind.Mall, reloadSource: true).GetAwaiter().GetResult();
        Console.WriteLine("Live reload publication: " + JsonSerializer.Serialize(publication, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void RunWithTarget(string[] args, BusinessDatabaseTarget target)
    {
        var store = new ItemMallManagementStore(target);
        var source = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(args[1]));
        store.ImportCatalog(File.ReadAllBytes(args[1]), source, store.Snapshot().Revision, "导入当前Impact官服商城初始目录");
        var archived = 0;
        foreach (var path in args.Skip(2))
        {
            foreach (var line in File.ReadLines(path))
            {
                using var document = JsonDocument.Parse(line); var root = document.RootElement;
                if (root.GetProperty("direction").GetString() != "s2c") continue;
                var section = root.GetProperty("mall_section").GetString()!;
                var id = root.GetProperty("message_id").GetInt32();
                if (id is not (362 or 46230 or 64442 or 13481 or 46458 or 47484)) continue;
                var payload = Convert.FromHexString(root.GetProperty("plaintext_hex").GetString()!);
                store.ArchivePacket(payload, section, Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(path)));
                archived++;
            }
        }
        Console.WriteLine($"Independent mall: {store.Snapshot().Products.Count} products, {archived} accepted capture records; {store.DatabasePath}");
        var current=store.Snapshot();
        var publication=Impact.Service.Hosting.ServiceSnapshotPublisher.PublishAsync(Environment.CurrentDirectory,
            Impact.Service.Hosting.ServiceSnapshotKind.Mall,current.Revision,ItemMallManagementStore.ContentHash(current)).GetAwaiter().GetResult();
        Console.WriteLine(JsonSerializer.Serialize(new {committed=true,publication}));
    }
}
