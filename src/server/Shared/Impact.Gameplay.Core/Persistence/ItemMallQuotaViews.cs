using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed partial class ItemMallStore
{
    public ItemMallAccountCatalog GetAccountCatalog(long accountId)
    {
        if (databasePath.Archive is { } remote)
            return remote.Invoke<ItemMallAccountCatalog>(ArchiveBusinessOperation.MallAccountCatalog, new { }, accountId);
        var fallback = Catalog;
        using var connection = BusinessDatabase.Open(databasePath, readOnly: true);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireAccount(connection, transaction, accountId);
        var snapshot = management?.CaptureAccountCatalog(connection, transaction) ?? fallback;
        var usage = ReadQuotaUsage(connection, transaction, accountId, snapshot, DateTimeOffset.UtcNow);
        transaction.Commit();
        return new(snapshot, usage);
    }

    private static IReadOnlyList<ItemMallQuotaUsage> ReadQuotaUsage(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, ItemMallCatalog snapshot, DateTimeOffset now)
    {
        var products = snapshot.Products.Where(p => p.PurchaseLimit is not null).ToArray();
        if (products.Length == 0) return [];
        var starts = Enum.GetValues<MallPurchaseLimitPeriod>().ToDictionary(period => period,
            period => new MallPurchaseLimit("calendar", period, 1).PeriodStart(now));
        var purchased = new Dictionary<(string Key, MallPurchaseLimitPeriod Period), long>();
        using (var command = Command(connection, transaction, accountId, """
            SELECT quota_key,period_kind,purchased_units FROM item_mall_purchase_limit_usage
            WHERE account_id=@account AND
            ((period_kind=1 AND period_start=@lifetime) OR (period_kind=2 AND period_start=@weekly) OR (period_kind=3 AND period_start=@monthly));
            """))
        {
            command.Parameters.AddWithValue("@lifetime", starts[MallPurchaseLimitPeriod.Lifetime]);
            command.Parameters.AddWithValue("@weekly", starts[MallPurchaseLimitPeriod.Weekly]);
            command.Parameters.AddWithValue("@monthly", starts[MallPurchaseLimitPeriod.Monthly]);
            using var reader = command.ExecuteReader();
            while (reader.Read()) purchased.Add((reader.GetString(0), (MallPurchaseLimitPeriod)reader.GetInt32(1)), reader.GetInt64(2));
        }
        // Include zero counters to clear stale client state after a period reset.
        return Array.AsReadOnly(products.GroupBy(p => (p.Category, p.TemplateId, p.Quantity)).Select(group =>
        {
            var product = group.First(); var limit = product.PurchaseLimit!;
            var used = purchased.GetValueOrDefault((limit.QuotaKey, limit.Period));
            // Native subtraction is unsigned-width-sensitive when an operator lowers the cap.
            return new ItemMallQuotaUsage(product.Category, product.Position, product.TemplateId, product.Quantity,
                checked((ushort)Math.Min(used, limit.MaximumUnits)));
        }).ToArray());
    }
}
