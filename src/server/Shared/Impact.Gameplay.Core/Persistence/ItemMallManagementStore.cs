using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record ManagedMallProduct(ItemMallProduct Product, string Label, bool Enabled)
{
    public MallPurchaseLimit? PurchaseLimit { get; init; }
}
public sealed record ManagedMallSnapshot(long Revision, ushort Version, IReadOnlyList<ManagedMallProduct> Products)
{
    public MallTreeConfiguration Tree { get; init; } = MallTreeConfiguration.Default();
}

// Independent operational database: no reference-db sale-list generation or fallback.
public sealed partial class ItemMallManagementStore : IAsyncDisposable
{
    public BusinessDatabaseTarget DatabasePath { get; }
    public const string CurrentClientHash = Impact.Server.Persistence.ClientData.ClientResourceIdentity.GameSha256;
    private sealed record PublishedMall(ManagedMallSnapshot Snapshot, ItemMallCatalog Catalog);
    private readonly ConfigurationSnapshot<PublishedMall> published;
    private readonly Action<string> log;

    public ItemMallManagementStore(BusinessDatabaseTarget path, bool startPolling = false, Action<string>? log = null)
    {
        DatabasePath = path; this.log = log ?? Console.WriteLine;
        if (path.IsPostgres) Postgres.PostgresRuntimeSchema.RequireReady(path, mall: true);
        else if (!path.IsArchive)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS mall_meta(id INTEGER PRIMARY KEY CHECK(id=1),schema_version INTEGER NOT NULL,revision INTEGER NOT NULL,client_sha256 TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS mall_products(category INTEGER NOT NULL,position INTEGER NOT NULL,label TEXT NOT NULL,enabled INTEGER NOT NULL CHECK(enabled IN(0,1)),product_json TEXT NOT NULL CHECK(json_valid(product_json)),PRIMARY KEY(category,position));
                CREATE TABLE IF NOT EXISTS mall_capture_packets(sha256 TEXT PRIMARY KEY,message_id INTEGER NOT NULL,section TEXT NOT NULL,source TEXT NOT NULL,client_sha256 TEXT NOT NULL,payload BLOB NOT NULL,imported_utc TEXT NOT NULL DEFAULT(strftime('%Y-%m-%dT%H:%M:%fZ','now')));
                CREATE TABLE IF NOT EXISTS mall_audit(id INTEGER PRIMARY KEY,revision INTEGER NOT NULL,action TEXT NOT NULL,reason TEXT NOT NULL,before_json TEXT,after_json TEXT,created_utc TEXT NOT NULL DEFAULT(strftime('%Y-%m-%dT%H:%M:%fZ','now')));
                """;
            command.ExecuteNonQuery();
            InitializeMetadata(connection, transaction);
            command.CommandText = "SELECT schema_version||':'||client_sha256 FROM mall_meta WHERE id=1;";
            if ((string?)command.ExecuteScalar() != "1:" + CurrentClientHash)
                throw new InvalidDataException("Mall database schema/client mismatch.");
            InitializeConfiguration(connection, transaction);
            Postgres.PostgresMallLimitSchema.InstallCompatibility(connection, transaction, mall: true);
            transaction.Commit();
        }
        published = new(ReadPublished, startPolling, this.log);
    }

    private BusinessConnection Open()
    {
        return BusinessDatabase.Open(DatabasePath);
    }

    internal static void InitializeMetadata(BusinessConnection connection, BusinessTransaction transaction)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO mall_meta VALUES(1,1,1,@hash) ON CONFLICT DO NOTHING;";
        command.Parameters.AddWithValue("@hash", CurrentClientHash);
        command.ExecuteNonQuery();
    }

    public ManagedMallSnapshot Snapshot() => published.Current.Snapshot;
    public static string ContentHash(ManagedMallSnapshot value) => Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(Impact.Server.Persistence.Archive.ArchiveDomainJson.Encode(value)))).ToLowerInvariant();
    public ItemMallCatalog Catalog() => published.Current.Catalog;
    public bool Reload() => published.Reload();
    public ValueTask DisposeAsync() => published.DisposeAsync();

    private PublishedMall? ReadPublished(PublishedMall? previous)
    {
        if (DatabasePath.Archive is { } archive)
        {
            var remote = archive.Invoke<ManagedMallSnapshot>(ArchiveBusinessOperation.MallCatalogRead, new { });
            return remote.Revision == previous?.Snapshot.Revision ? null : new(remote, BuildCatalog(remote));
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        var revision = Revision(connection, transaction);
        if (previous?.Snapshot.Revision == revision) return null;
        var snapshot = ReadSnapshot(connection, transaction, revision);
        transaction.Commit();
        return new(snapshot, BuildCatalog(snapshot));
    }

    private static ManagedMallSnapshot ReadSnapshot(BusinessConnection connection, BusinessTransaction transaction,
        long revision, string prefix = "")
    {
        var products = new List<ManagedMallProduct>();
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = $"""
            SELECT p.product_json,p.label,p.enabled,r.quota_key,r.period_kind,r.maximum_units
            FROM {prefix}mall_products p LEFT JOIN {prefix}mall_product_limit_bindings b ON b.category=p.category AND b.position=p.position
            LEFT JOIN {prefix}mall_purchase_limit_rules r ON r.quota_key=b.quota_key ORDER BY p.category,p.position;
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read()) products.Add(new(JsonSerializer.Deserialize<ItemMallProduct>(reader.GetString(0))
            ?? throw new InvalidDataException("Invalid mall row."), reader.GetString(1), reader.GetBoolean(2))
        { PurchaseLimit = reader.IsDBNull(3) ? null : new(reader.GetString(3), (MallPurchaseLimitPeriod)reader.GetInt32(4), checked((ushort)reader.GetInt32(5))) });
        reader.Close();
        var tree = ReadConfiguration<MallTreeConfiguration>(connection, transaction, "tree", prefix);
        tree.Validate();
        return new(revision, (ushort)(1 + revision % 65534), Array.AsReadOnly(products.ToArray())) { Tree = tree };
    }

    private static ItemMallCatalog BuildCatalog(ManagedMallSnapshot snapshot) => new(snapshot.Version,
        snapshot.Products.Where(p => p.Enabled && snapshot.Tree.Allows(p.Product)).Select(p => p.Product with
        { PurchaseLimit = p.PurchaseLimit, LimitRaw = p.PurchaseLimit?.MaximumUnits ?? p.Product.LimitRaw }).ToArray())
    {
        SearchCurrencies = Array.AsReadOnly(snapshot.Tree.Shops.Where(s => s.Enabled
            && snapshot.Tree.Nodes.Any(n => n.Category == s.Currency * 100 + 9 && n.Page == 0 && n.Enabled)
            && snapshot.Tree.Nodes.Any(n => n.Category == s.Currency * 100 + 9 && n.Page == 2 && n.Enabled))
            .Select(s => (int)s.Currency).ToArray())
    };

    // Production business/mall schemas share one target pool. Hold the catalog
    // revision row in the ORIGINAL purchase transaction, then read its catalog.
    // Multiple purchases share this read lock; only a catalog edit is excluded.
    internal ItemMallCatalog CapturePurchaseCatalog(BusinessConnection connection, BusinessTransaction transaction)
    {
        if (!connection.IsPostgres || !DatabasePath.IsPostgres)
        {
            using var read = Open(); using var tx = read.BeginTransaction(deferred: true, readOnly: true);
            return BuildCatalog(ReadSnapshot(read, tx, Revision(read, tx)));
        }
        if (!ReferenceEquals(connection.Target?.Pool, DatabasePath.Pool))
            throw new InvalidDataException("Atomic mall purchase requires the shared business/mall database target.");
        var prefix = $"\"{DatabasePath.Schema}\"."; // Target schema was validated at construction.
        using var revision = connection.CreateCommand(); revision.Transaction = transaction;
        revision.CommandText = $"SELECT revision FROM {prefix}mall_meta WHERE id=1 FOR SHARE;";
        var current = (long)revision.ExecuteScalar()!;
        var cached = published.Current;
        return current == cached.Snapshot.Revision ? cached.Catalog
            : BuildCatalog(ReadSnapshot(connection, transaction, current, prefix));
    }

    // A repeatable-read account view must read the catalog and its counters from one
    // PG snapshot. Read-only sessions cannot use the purchase path's FOR SHARE lock.
    internal ItemMallCatalog CaptureAccountCatalog(BusinessConnection connection, BusinessTransaction transaction)
    {
        if (!connection.IsPostgres || !DatabasePath.IsPostgres) return Catalog();
        if (!transaction.ReadOnly || !ReferenceEquals(connection.Target?.Pool, DatabasePath.Pool))
            throw new InvalidDataException("Account mall view requires the shared read-only database snapshot.");
        var prefix = $"\"{DatabasePath.Schema}\".";
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = $"SELECT revision FROM {prefix}mall_meta WHERE id=1;";
        var revision = (long)command.ExecuteScalar()!;
        var cached = published.Current;
        return revision == cached.Snapshot.Revision ? cached.Catalog : BuildCatalog(ReadSnapshot(connection, transaction, revision, prefix));
    }

    private void RefreshCommittedCatalog()
    {
        try { Reload(); }
        catch (Exception error) when (StorageFailure.IsDatabase(error) || error is IOException or InvalidDataException or JsonException or OverflowException or ArgumentException)
        { log("Mall change committed; snapshot refresh deferred: " + error.Message); }
    }

    public long Save(ManagedMallProduct row, ushort? originalCategory, ushort? originalPosition, long expectedRevision, string reason, bool clearPurchaseLimit = false)
    {
        ValidateReason(reason);
        if (row is null || row.Product is null || originalCategory.HasValue != originalPosition.HasValue)
            throw new ArgumentException("商品与原始位置参数不完整。");
        _ = new ItemMallCatalog(1, [row.Product]);
        row.PurchaseLimit?.Validate(allowGeneratedKey: true);
        if (clearPurchaseLimit && row.PurchaseLimit is not null) throw new ArgumentException("取消限购与设置限购不能同时提交。");
        if (row.Label is null || row.Label.Length > 200) throw new ArgumentException("备注最多200字。");
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallProductSave,
                new { row, originalCategory, originalPosition, expectedRevision, reason, clearPurchaseLimit });
            RefreshCommittedCatalog();
            return committed;
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        var revision = RequireRevision(connection, transaction, expectedRevision);
        string? before = null; MallPurchaseLimit? previousLimit = null;
        if (originalCategory.HasValue && originalPosition.HasValue)
        {
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = """
                SELECT p.product_json,p.label,p.enabled,r.quota_key,r.period_kind,r.maximum_units FROM mall_products p
                LEFT JOIN mall_product_limit_bindings b ON b.category=p.category AND b.position=p.position
                LEFT JOIN mall_purchase_limit_rules r ON r.quota_key=b.quota_key WHERE p.category=@c AND p.position=@p;
                """;
            command.Parameters.AddWithValue("@c", originalCategory.Value); command.Parameters.AddWithValue("@p", originalPosition.Value);
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read()) throw new ArgumentException("商品已不存在。");
                previousLimit = reader.IsDBNull(3) ? null : new(reader.GetString(3), (MallPurchaseLimitPeriod)reader.GetInt32(4), checked((ushort)reader.GetInt32(5)));
                before = JsonSerializer.Serialize(new ManagedMallProduct(JsonSerializer.Deserialize<ItemMallProduct>(reader.GetString(0))!, reader.GetString(1), reader.GetBoolean(2)) { PurchaseLimit = previousLimit });
            }
            // SQLite fixtures created before FK enforcement still remove the binding explicitly.
            command.CommandText = "DELETE FROM mall_product_limit_bindings WHERE category=@c AND position=@p;"; command.ExecuteNonQuery();
            command.CommandText = "DELETE FROM mall_products WHERE category=@c AND position=@p;"; command.ExecuteNonQuery();
        }
        // Older GM tabs omit this field. Omission must not silently remove a live restriction.
        if (row.PurchaseLimit is null && previousLimit is not null && !clearPurchaseLimit)
            row = row with { PurchaseLimit = previousLimit };
        if (row.PurchaseLimit is { } limit && limit.QuotaKey.Length == 0)
            row = row with { PurchaseLimit = limit with { QuotaKey = previousLimit?.QuotaKey ?? "mall-" + Guid.NewGuid().ToString("N") } };
        // Persist the display mirror for already-running readers too. This does not authorize
        // an unconfigured captured restriction or manufacture an activity countdown.
        if (row.PurchaseLimit is { } displayLimit)
            row = row with { Product = row.Product with { LimitRaw = displayLimit.MaximumUnits } };
        else if (previousLimit is not null && clearPurchaseLimit)
            row = row with { Product = row.Product with { LimitRaw = 0 } };
        if (row.Product.Purchasable && (row.Product.Category / 100 != 1 || row.Product.DiscountPriceRaw != 0 ||
            (row.Product.LimitRaw != 0 && row.PurchaseLimit is null) || row.Product.DaysRaw != 0 || row.Product.FlagsRaw != 0))
            throw new ArgumentException("当前仅支持AKP普通交易；限购须绑定账号规则，采集促销/期限/活动标记须明确转换为本地商品。");
        ValidateQuotaAliases(connection, transaction, row);
        Insert(connection, transaction, row);
        Audit(connection, transaction, revision + 1, "save", reason, before, JsonSerializer.Serialize(row));
        transaction.Commit(); RefreshCommittedCatalog(); return revision + 1;
    }

    private static void ValidateQuotaAliases(BusinessConnection connection, BusinessTransaction transaction, ManagedMallProduct row)
    {
        if (row.PurchaseLimit is not { } limit) return;
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            SELECT p.product_json,r.quota_key FROM mall_products p
            JOIN mall_product_limit_bindings b ON b.category=p.category AND b.position=p.position
            JOIN mall_purchase_limit_rules r ON r.quota_key=b.quota_key WHERE p.category=@category;
            """;
        command.Parameters.AddWithValue("@category", row.Product.Category);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var product = JsonSerializer.Deserialize<ItemMallProduct>(reader.GetString(0))
                ?? throw new InvalidDataException("Invalid mall row.");
            if (product.TemplateId == row.Product.TemplateId && product.Quantity == row.Product.Quantity && reader.GetString(1) != limit.QuotaKey)
                throw new ArgumentException("同分类、同物品、同每份数量的限购条目须共享额度键，客户端无法分别刷新其已购数。");
        }
    }

    public long Delete(ushort category, ushort position, long expectedRevision, string reason)
    {
        ValidateReason(reason);
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallProductDelete, new { category, position, expectedRevision, reason });
            RefreshCommittedCatalog();
            return committed;
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        var revision = RequireRevision(connection, transaction, expectedRevision);
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            SELECT p.product_json,p.label,p.enabled,r.quota_key,r.period_kind,r.maximum_units FROM mall_products p
            LEFT JOIN mall_product_limit_bindings b ON b.category=p.category AND b.position=p.position
            LEFT JOIN mall_purchase_limit_rules r ON r.quota_key=b.quota_key WHERE p.category=@c AND p.position=@p;
            """;
        command.Parameters.AddWithValue("@c", category); command.Parameters.AddWithValue("@p", position);
        string before;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) throw new ArgumentException("商品已不存在。");
            before = JsonSerializer.Serialize(new ManagedMallProduct(JsonSerializer.Deserialize<ItemMallProduct>(reader.GetString(0))!, reader.GetString(1), reader.GetBoolean(2))
            { PurchaseLimit = reader.IsDBNull(3) ? null : new(reader.GetString(3), (MallPurchaseLimitPeriod)reader.GetInt32(4), checked((ushort)reader.GetInt32(5))) });
        }
        command.CommandText = "DELETE FROM mall_product_limit_bindings WHERE category=@c AND position=@p;"; command.ExecuteNonQuery();
        command.CommandText = "DELETE FROM mall_products WHERE category=@c AND position=@p;"; command.ExecuteNonQuery();
        Audit(connection, transaction, revision + 1, "delete", reason, before, null);
        transaction.Commit(); RefreshCommittedCatalog(); return revision + 1;
    }

    public long ImportCatalog(byte[] payload, string source, long expectedRevision, string reason)
    {
        ValidateReason(reason);
        var catalog = ItemMallCatalogImport.Parse(payload);
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallCatalogImport, new { payload, source, expectedRevision, reason });
            RefreshCommittedCatalog();
            return committed;
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        var revision = RequireRevision(connection, transaction, expectedRevision);
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM mall_products;";
        if ((long)command.ExecuteScalar()! != 0)
            throw new ArgumentException("初始导入仅允许空目录，已有维护内容请先导出并逐项管理，避免覆盖。");
        foreach (var product in catalog.Products) Insert(connection, transaction, new(product, "", true));
        Archive(connection, transaction, payload, "ordinary_mall", source);
        Audit(connection, transaction, revision + 1, "import", reason, null,
            JsonSerializer.Serialize(new { captureVersion = catalog.Version, count = catalog.Products.Count, source }));
        transaction.Commit(); RefreshCommittedCatalog(); return revision + 1;
    }

    // Only the mall-filter's server replies are accepted, never unfiltered decrypted streams.
    public void ArchivePacket(byte[] payload, string section, string source)
    {
        if (DatabasePath.Archive is { } archive)
        {
            archive.Invoke(ArchiveBusinessOperation.MallPacketArchive, new { payload, section, source });
            return;
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        Archive(connection, transaction, payload, section, source); transaction.Commit();
    }

    private static void Archive(BusinessConnection connection, BusinessTransaction transaction, byte[] payload, string section, string source)
    {
        var reader = new PacketReader(payload); var message = reader.U16();
        var valid = section switch
        {
            "ordinary_mall" => message is 362 or 46230,
            "dress_room" => message is 64442,
            "alchemy" => message is 13481,
            "hero_expedition" => message is 46458,
            "limited_offer" => message is 47484 && payload.Length >= 10 && BitConverter.ToUInt32(payload, 6) is 6 or 8,
            _ => false
        };
        if (!valid || payload.Length > 4_000_000 || source.Length is 0 or > 500)
            throw new ArgumentException("只允许已过滤的商城目录/活动数据，禁止混入账号、余额或角色状态。");
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO mall_capture_packets(sha256,message_id,section,source,client_sha256,payload) VALUES(@sha,@message,@section,@source,@client,@payload) ON CONFLICT DO NOTHING;";
        command.Parameters.AddWithValue("@sha", Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
        command.Parameters.AddWithValue("@message", message); command.Parameters.AddWithValue("@section", section);
        command.Parameters.AddWithValue("@source", source); command.Parameters.AddWithValue("@client", CurrentClientHash);
        command.Parameters.AddWithValue("@payload", payload); command.ExecuteNonQuery();
    }

    public IReadOnlyList<object> Archives()
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<IReadOnlyList<object>>(ArchiveBusinessOperation.MallArchiveRead, new { });
        var activities = Configuration().Activities;
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = "SELECT section,message_id,count(*),sum(length(payload)) FROM mall_capture_packets GROUP BY section,message_id ORDER BY section,message_id;";
        using var reader = command.ExecuteReader(); var rows = new List<object>();
        while (reader.Read()) rows.Add(new
        {
            section = reader.GetString(0),
            messageId = reader.GetInt32(1),
            packets = reader.GetInt32(2),
            bytes = reader.GetInt64(3),
            status = reader.GetInt32(1) switch
            {
                362 => "已接入商品目录",
                13481 when activities.Alchemy.Length + activities.Wish.Length > 0 => "已接入炼金/许愿池配置，业务待接入",
                46458 when activities.Hero.Length > 0 => "已接入远征配置，业务待接入",
                _ => "已归档，活动业务待接入"
            }
        });
        return rows;
    }

    public IReadOnlyList<object> History()
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<IReadOnlyList<object>>(ArchiveBusinessOperation.MallHistoryRead, new { });
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = "SELECT revision,action,reason,created_utc FROM mall_audit ORDER BY id DESC LIMIT 50;";
        using var reader = command.ExecuteReader(); var rows = new List<object>();
        while (reader.Read()) rows.Add(new { revision = reader.GetInt64(0), action = reader.GetString(1), reason = reader.GetString(2), time = reader.GetString(3) });
        return rows;
    }

    public IReadOnlyList<MallPurchaseLimit> PurchaseLimitRules()
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<IReadOnlyList<MallPurchaseLimit>>(ArchiveBusinessOperation.MallLimitsRead, new { });
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = "SELECT quota_key,period_kind,maximum_units FROM mall_purchase_limit_rules ORDER BY quota_key;";
        using var reader = command.ExecuteReader(); var result = new List<MallPurchaseLimit>();
        while (reader.Read()) result.Add(new(reader.GetString(0), (MallPurchaseLimitPeriod)reader.GetInt32(1), checked((ushort)reader.GetInt32(2))));
        return result;
    }

    private static void Insert(BusinessConnection connection, BusinessTransaction transaction, ManagedMallProduct row)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO mall_products VALUES(@category,@position,@label,@enabled,@json);";
        command.Parameters.AddWithValue("@category", row.Product.Category); command.Parameters.AddWithValue("@position", row.Product.Position);
        command.Parameters.AddWithValue("@label", row.Label); command.Parameters.AddWithValue("@enabled", row.Enabled);
        command.Parameters.AddJson("@json", JsonSerializer.Serialize(row.Product)); command.ExecuteNonQuery();
        if (row.PurchaseLimit is { } limit)
        {
            limit.Validate();
            command.CommandText = """
                INSERT INTO mall_purchase_limit_rules(quota_key,period_kind,maximum_units) VALUES(@key,@period,@maximum)
                ON CONFLICT(quota_key) DO UPDATE SET period_kind=excluded.period_kind,maximum_units=excluded.maximum_units;
                INSERT INTO mall_product_limit_bindings(category,position,quota_key) VALUES(@category,@position,@key);
                """;
            command.Parameters.AddWithValue("@key", limit.QuotaKey); command.Parameters.AddWithValue("@period", (int)limit.Period);
            command.Parameters.AddWithValue("@maximum", (int)limit.MaximumUnits); command.ExecuteNonQuery();
            SynchronizeLimitDisplays(connection, transaction, limit);
        }
    }

    private static void SynchronizeLimitDisplays(BusinessConnection connection, BusinessTransaction transaction, MallPurchaseLimit limit)
    {
        // Shared quota edits must also update older runtime readers' display mirrors,
        // in this same revision transaction. Never change the quota key or usage.
        var changed = new List<ItemMallProduct>();
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = """
            SELECT p.product_json FROM mall_products p
            JOIN mall_product_limit_bindings b ON b.category=p.category AND b.position=p.position
            WHERE b.quota_key=@key;
            """;
        command.Parameters.AddWithValue("@key", limit.QuotaKey);
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var product = JsonSerializer.Deserialize<ItemMallProduct>(reader.GetString(0))
                    ?? throw new InvalidDataException("Invalid mall row.");
                if (product.LimitRaw != limit.MaximumUnits)
                    changed.Add(product with { LimitRaw = limit.MaximumUnits });
            }
        foreach (var product in changed)
        {
            using var update = connection.CreateCommand(); update.Transaction = transaction;
            update.CommandText = "UPDATE mall_products SET product_json=@json WHERE category=@category AND position=@position;";
            update.Parameters.AddJson("@json", JsonSerializer.Serialize(product));
            update.Parameters.AddWithValue("@category", product.Category); update.Parameters.AddWithValue("@position", product.Position);
            update.ExecuteNonQuery();
        }
    }

    private static long Revision(BusinessConnection connection, BusinessTransaction transaction)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT revision FROM mall_meta WHERE id=1;"; return (long)command.ExecuteScalar()!;
    }
    private static long RequireRevision(BusinessConnection connection, BusinessTransaction transaction, long expected)
    {
        using var lockCommand = connection.CreateCommand(); lockCommand.Transaction = transaction;
        lockCommand.CommandText = "SELECT revision FROM mall_meta WHERE id=1" + (connection.IsPostgres ? " FOR UPDATE;" : ";");
        var revision = (long)lockCommand.ExecuteScalar()!;
        if (revision != expected) throw new InvalidOperationException("商城已被其他操作修改，请刷新后再保存。");
        return revision;
    }
    private static void Audit(BusinessConnection connection, BusinessTransaction transaction, long revision, string action, string reason, string? before, string? after)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "UPDATE mall_meta SET revision=@revision WHERE id=1; INSERT INTO mall_audit(revision,action,reason,before_json,after_json) VALUES(@revision,@action,@reason,@before,@after);";
        command.Parameters.AddWithValue("@revision", revision); command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@reason", reason); command.Parameters.AddJson("@before", before);
        command.Parameters.AddJson("@after", after); command.ExecuteNonQuery();
    }
    private static void ValidateReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 200) throw new ArgumentException("请填写1–200字修改原因。");
    }
}
