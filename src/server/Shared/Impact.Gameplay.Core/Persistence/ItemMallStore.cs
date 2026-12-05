using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed partial class ItemMallStore
{
    private readonly BusinessDatabaseTarget databasePath;
    private readonly InventoryStore inventory;
    private readonly uint initialPrimaryBalance;
    private ItemMallCatalog catalog;
    private readonly object catalogGate = new();
    private readonly ServerRuntimeConfiguration? configuration;
    private readonly IReadOnlyList<ItemDefinition>? definitions;
    private readonly ItemMallManagementStore? management;
    private (uint Price, ushort Count)? catalogPolicy;
    public ItemMallCatalog Catalog => CapturePolicy().Catalog;
    public ManagedMallSnapshot ManagedSnapshot => management?.Snapshot() ?? throw new InvalidDataException("Managed mall snapshot is unavailable.");
    public bool ReloadManagedSnapshot() => management?.Reload() ?? throw new InvalidDataException("Managed mall snapshot is unavailable.");

    public ItemMallStore(BusinessDatabaseTarget databasePath, InventoryStore inventory, ItemMallCatalog catalog, uint initialPrimaryBalance = 0)
    {
        if (initialPrimaryBalance > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(initialPrimaryBalance));
        this.databasePath = databasePath;
        this.inventory = inventory;
        this.initialPrimaryBalance = initialPrimaryBalance;
        this.catalog = catalog;
        foreach (var product in catalog.Products)
            if (inventory.GetDefinition(product.TemplateId) is null)
                throw new InvalidDataException("Mall product has no client item definition.");
    }

    public ItemMallStore(BusinessDatabaseTarget databasePath, InventoryStore inventory, IReadOnlyList<ItemDefinition> definitions,
        ServerRuntimeConfiguration configuration)
        : this(databasePath, inventory, ItemMallCatalog.FromMallItems(definitions,
            configuration.Current.Runtime.MallUnitPrice, configuration.Current.Runtime.MallNewArrivalCount))
    {
        this.definitions = Array.AsReadOnly(definitions.ToArray());
        this.configuration = configuration;
    }

    public ItemMallStore(BusinessDatabaseTarget databasePath, InventoryStore inventory, ItemMallManagementStore management,
        ServerRuntimeConfiguration configuration)
        : this(databasePath, inventory, ItemMallCatalog.Empty)
    {
        this.management = management;
        this.configuration = configuration;
    }

    private (ItemMallCatalog Catalog, uint Initial) CapturePolicy()
    {
        var policy = configuration?.Current.Runtime;
        if (management is not null) return (management.Catalog(), policy?.MallInitialCredits ?? initialPrimaryBalance);
        if (policy is null) return (catalog, initialPrimaryBalance);
        lock (catalogGate)
        {
            var key = (policy.MallUnitPrice, policy.MallNewArrivalCount);
            if (catalogPolicy != key)
            {
                var next = ItemMallCatalog.FromMallItems(definitions!, key.MallUnitPrice, key.MallNewArrivalCount);
                if (next.Version == catalog.Version && !next.Products.SequenceEqual(catalog.Products))
                    next = new(catalog.Version == ushort.MaxValue ? (ushort)3 : (ushort)(catalog.Version + 1), next.Products);
                catalog = next;
                catalogPolicy = key;
            }
            return (catalog, policy.MallInitialCredits);
        }
    }

    public ItemMallBalance GetBalance(long accountId)
    {
        if (databasePath.Archive is { } remote)
            return remote.Invoke<ItemMallBalance>(ArchiveBusinessOperation.MallBalance, new { }, accountId);
        var policy = CapturePolicy();
        using (var read = BusinessDatabase.Open(databasePath, readOnly: true))
        using (var snapshot = read.BeginTransaction(deferred: true, readOnly: true))
        {
            // Existing wallets are pure MVCC reads, not account-wide write work.
            // First-use creation remains serialized in the original transaction.
            BusinessDatabase.RequireAccount(read, snapshot, accountId);
            var current = TryBalance(read, snapshot, accountId);
            snapshot.Commit();
            if (current is { } available) return available;
        }
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction();
        EnsureWallet(connection, transaction, accountId, policy.Initial);
        var balance = Balance(connection, transaction, accountId);
        transaction.Commit();
        return balance;
    }

    public IReadOnlyList<ItemMallDelivery> Pending(long accountId)
    {
        if (databasePath.Archive is { } remote)
            return remote.Invoke<ItemMallDelivery[]>(ArchiveBusinessOperation.MallPending, new { }, accountId);
        using var connection = BusinessDatabase.Open(databasePath);
        using var command = Command(connection, null, accountId, """
            SELECT id,template_id,quantity FROM item_mall_orders
            WHERE account_id=@account AND claimed_character_id IS NULL ORDER BY id DESC;
            """);
        using var reader = command.ExecuteReader();
        var result = new List<ItemMallDelivery>();
        while (reader.Read()) result.Add(new(checked((uint)reader.GetInt64(0)), checked((uint)reader.GetInt64(1)),
            checked((ushort)reader.GetInt32(2))));
        return result;
    }

    // The client merges older/newer rows around its existing cache, rather than replacing it.
    // .58 0x14107CE70 prepends newer cursors: head is newest, tail is oldest (0x14107B8B0).
    // Returning the whole list again would append duplicates. Only our own canonical cursor shape is accepted.
    public IReadOnlyList<ItemMallDelivery> Pending(long accountId, ItemMallReceivableRequest request)
    {
        var limit = request.Field == 0 ? 20 : Math.Min(20, (int)request.Field);
        var pending = Pending(accountId);
        if (request.TailCursor.Length == 0 && request.HeadCursor.Length == 0) return pending.Take(limit).ToArray();
        if (!TryCursor(request.TailCursor, out var tail) || !TryCursor(request.HeadCursor, out var head) || tail > head)
            return Array.Empty<ItemMallDelivery>();
        return pending.Where(d => d.Id < tail || d.Id > head).Take(limit).ToArray();
    }

    private static bool TryCursor(string value, out uint id)
    {
        id = 0;
        return value.Length == 10 && value.All(c => c is >= '0' and <= '9') &&
            uint.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id) && id != 0;
    }

    public ItemMallPurchaseResult Purchase(long accountId, long characterId, ItemMallPurchaseRequest request)
    {
        if (databasePath.Archive is { } remote)
            return remote.Invoke<ItemMallPurchaseResult>(ArchiveBusinessOperation.MallPurchase, new { request }, accountId, characterId);
        var policy = CapturePolicy();
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var catalog = management?.CapturePurchaseCatalog(connection, transaction) ?? policy.Catalog;
        EnsureWallet(connection, transaction, accountId, policy.Initial);
        var balance = Balance(connection, transaction, accountId);
        ItemMallPurchaseResult Reject(ushort status, string reason)
        {
            var usage = status == 6 ? ReadQuotaUsage(connection, transaction, accountId, catalog, DateTimeOffset.UtcNow) : [];
            transaction.Commit(); return new(status, balance) { RejectionReason = reason, QuotaUsage = usage };
        }
        if (request.Version != catalog.Version) return Reject(99, "catalog-version-mismatch");
        if (request.Quantity == 0) return Reject(99, "quantity-zero");
        if (request.HasGiftFields) return Reject(99, "gift-purchase-unsupported");
        var product = catalog.Products.SingleOrDefault(p => p.Category == request.Category && p.Position == request.Position);
        if (product is null) return Reject(99, "product-not-listed");
        if (!product.Purchasable) return Reject(99, "product-display-only");
        if (product.Category / 100 != 1) return Reject(99, "currency-unsupported");
        if (inventory.GetDefinition(product.TemplateId) is null) return Reject(99, "item-definition-missing");
        var quantity = (ulong)product.Quantity * request.Quantity;
        var price = (ulong)product.Price * request.Quantity;
        if (quantity > ushort.MaxValue || price > int.MaxValue) return Reject(99, "purchase-size-overflow");
        using (var level = Command(connection, transaction, accountId, """
            SELECT coalesce(level,1) FROM characters
            LEFT JOIN character_progress ON character_id=characters.id WHERE characters.id=@character;
            """))
        {
            level.Parameters.AddWithValue("@character", characterId);
            if (Convert.ToInt32(level.ExecuteScalar()) < product.RequiredLevel) return Reject(99, "required-level-not-met");
        }
        if (price > balance.Primary) return Reject(1, "insufficient-balance"); // Native buy bridge: insufficient primary balance.
        using (var pending = Command(connection, transaction, accountId,
            "SELECT count(*) FROM item_mall_orders WHERE account_id=@account AND claimed_character_id IS NULL;"))
            if ((long)pending.ExecuteScalar()! >= 20) return Reject(99, "delivery-storage-full");
        var now = DateTimeOffset.UtcNow;
        var limit = product.PurchaseLimit;
        var periodStart = limit?.PeriodStart(now);
        if (limit is not null && !ReserveLimit(connection, transaction, accountId, limit, periodStart!, request.Quantity, now.ToUnixTimeMilliseconds()))
            return Reject(6, "account-quota-exceeded"); // .58 0x1404350A0 => current text3788: purchase quantity exceeds limit.
        using (var debit = Command(connection, transaction, accountId,
            "UPDATE item_mall_wallets SET primary_balance=primary_balance-@price WHERE account_id=@account AND primary_balance >= @price;"))
        {
            debit.Parameters.AddWithValue("@price", (long)price);
            if (debit.ExecuteNonQuery() != 1) throw new InvalidDataException("Mall wallet debit failed.");
        }
        long orderId;
        using (var order = Command(connection, transaction, accountId, """
            INSERT INTO item_mall_orders(account_id,catalog_version,category,position,template_id,quantity,total_price)
            VALUES(@account,@version,@category,@position,@template,@quantity,@price) RETURNING id;
            """))
        {
            order.Parameters.AddWithValue("@version", catalog.Version);
            order.Parameters.AddWithValue("@category", product.Category);
            order.Parameters.AddWithValue("@position", product.Position);
            order.Parameters.AddWithValue("@template", (long)product.TemplateId);
            order.Parameters.AddWithValue("@quantity", (long)quantity);
            order.Parameters.AddWithValue("@price", (long)price);
            orderId = Convert.ToInt64(order.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }
        if (limit is not null)
        {
            using var snapshot = Command(connection, transaction, accountId, """
                INSERT INTO item_mall_order_limits(order_id,quota_key,period_kind,period_start,purchase_units,maximum_units)
                VALUES(@id,@key,@period,@start,@units,@maximum);
                """);
            snapshot.Parameters.AddWithValue("@id", orderId); snapshot.Parameters.AddWithValue("@key", limit.QuotaKey);
            snapshot.Parameters.AddWithValue("@period", (int)limit.Period); snapshot.Parameters.AddWithValue("@start", periodStart!);
            snapshot.Parameters.AddWithValue("@units", (int)request.Quantity); snapshot.Parameters.AddWithValue("@maximum", (int)limit.MaximumUnits);
            snapshot.ExecuteNonQuery();
        }
        var after = Balance(connection, transaction, accountId);
        var committedUsage = ReadQuotaUsage(connection, transaction, accountId, catalog, DateTimeOffset.UtcNow);
        transaction.Commit();
        return new(0, after) { QuotaUsage = committedUsage };
    }

    public ItemMallClaimResult Claim(long accountId, long characterId, uint deliveryId)
    {
        if (databasePath.Archive is { } remote)
        {
            var delivery = Pending(accountId).SingleOrDefault(d => d.Id == deliveryId);
            if (delivery is null) return new(99, deliveryId);
            var definition = inventory.GetDefinition(delivery.TemplateId) ?? throw new InvalidDataException("Mall fixed claim has no canonical template.");
            var prototype = InventoryItemFactory.CreateBase(definition, characterId);
            return remote.Invoke<ItemMallClaimResult>(ArchiveBusinessOperation.MallClaimPrepared,
                new { deliveryId, expectedItemId = delivery.TemplateId, expectedQuantity = delivery.Quantity, prototype }, accountId, characterId);
        }
        return ClaimCore(accountId, characterId, deliveryId, null, null, null);
    }

    internal ItemMallClaimResult ClaimPrepared(long accountId, long characterId, uint deliveryId,
        uint expectedItemId, ushort expectedQuantity, InventoryItem prototype)
        => ClaimCore(accountId, characterId, deliveryId, expectedItemId, expectedQuantity, prototype);

    private ItemMallClaimResult ClaimCore(long accountId, long characterId, uint deliveryId,
        uint? expectedItemId, ushort? expectedQuantity, InventoryItem? prototype)
    {
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        ItemMallDelivery? delivery = null;
        using (var command = Command(connection, transaction, accountId, """
            SELECT template_id,quantity FROM item_mall_orders
            WHERE id=@id AND account_id=@account AND claimed_character_id IS NULL;
            """))
        {
            command.Parameters.AddWithValue("@id", (long)deliveryId);
            using var reader = command.ExecuteReader();
            if (reader.Read()) delivery = new(deliveryId, checked((uint)reader.GetInt64(0)), checked((ushort)reader.GetInt32(1)));
        }
        if (delivery is null) return new(99, deliveryId);
        if (prototype is not null && (delivery.TemplateId != expectedItemId || delivery.Quantity != expectedQuantity
            || prototype != InventoryItemFactory.CreateBase(inventory.GetDefinition(delivery.TemplateId)
                ?? throw new InvalidDataException("Mall fixed claim lost its canonical definition."), characterId)))
            throw new InvalidDataException("Fixed mall delivery template, quantity or prototype differs from its durable source.");
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        InventorySnapshot after;
        try { after = prototype is null
            ? inventory.AddItems(connection, transaction, characterId, delivery.TemplateId, delivery.Quantity)
            : inventory.AddItems(connection, transaction, characterId, delivery.Quantity, prototype); }
        catch (InventoryOperationException) { return new(25, deliveryId); } // Native bag-space failure; transaction rolls back.
        using (var claimed = Command(connection, transaction, accountId, connection.IsPostgres ? """
            UPDATE item_mall_orders SET claimed_character_id=@character,claimed_utc=to_char(clock_timestamp() AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.MS"Z"')
            WHERE id=@id AND account_id=@account AND claimed_character_id IS NULL;
            """ : """
            UPDATE item_mall_orders SET claimed_character_id=@character,claimed_utc=strftime('%Y-%m-%dT%H:%M:%fZ','now')
            WHERE id=@id AND account_id=@account AND claimed_character_id IS NULL;
            """))
        {
            claimed.Parameters.AddWithValue("@id", (long)deliveryId);
            claimed.Parameters.AddWithValue("@character", characterId);
            if (claimed.ExecuteNonQuery() != 1) throw new InvalidDataException("Mall claim state changed inside transaction.");
        }
        transaction.Commit();
        return new(0, deliveryId, before, after);
    }

    private static bool ReserveLimit(BusinessConnection connection, BusinessTransaction transaction, long accountId,
        MallPurchaseLimit limit, string start, ushort units, long utcMilliseconds)
    {
        limit.Validate();
        if (units > limit.MaximumUnits) return false;
        using var command = Command(connection, transaction, accountId, """
            INSERT INTO item_mall_purchase_limit_usage(account_id,quota_key,period_kind,period_start,purchased_units,updated_utc_ms)
            VALUES(@account,@key,@period,@start,@units,@now)
            ON CONFLICT(account_id,quota_key,period_kind,period_start) DO UPDATE
            SET purchased_units=item_mall_purchase_limit_usage.purchased_units+excluded.purchased_units,updated_utc_ms=excluded.updated_utc_ms
            WHERE item_mall_purchase_limit_usage.purchased_units+excluded.purchased_units<=@maximum
            RETURNING purchased_units;
            """);
        command.Parameters.AddWithValue("@key", limit.QuotaKey); command.Parameters.AddWithValue("@period", (int)limit.Period);
        command.Parameters.AddWithValue("@start", start); command.Parameters.AddWithValue("@units", (int)units);
        command.Parameters.AddWithValue("@now", utcMilliseconds); command.Parameters.AddWithValue("@maximum", (int)limit.MaximumUnits);
        return command.ExecuteScalar() is not null;
    }

    private void EnsureWallet(BusinessConnection connection, BusinessTransaction transaction, long accountId, uint initial)
    {
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        using var command = Command(connection, transaction, accountId,
            "INSERT INTO item_mall_wallets(account_id,primary_balance) VALUES(@account,@initial) ON CONFLICT(account_id) DO NOTHING;");
        command.Parameters.AddWithValue("@initial", (long)initial);
        command.ExecuteNonQuery();
    }

    private static ItemMallBalance Balance(BusinessConnection connection, BusinessTransaction transaction, long accountId)
        => TryBalance(connection, transaction, accountId) ?? throw new InvalidDataException("Missing mall wallet.");

    private static ItemMallBalance? TryBalance(BusinessConnection connection, BusinessTransaction transaction, long accountId)
    {
        using var command = Command(connection, transaction, accountId,
            "SELECT primary_balance,secondary_balance FROM item_mall_wallets WHERE account_id=@account;");
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return new(checked((uint)reader.GetInt64(0)), checked((uint)reader.GetInt64(1)));
    }

    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction? transaction, long accountId, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@account", accountId);
        return command;
    }
}
