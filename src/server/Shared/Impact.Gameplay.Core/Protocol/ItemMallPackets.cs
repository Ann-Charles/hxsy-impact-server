using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact 18.0.1.58, SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public static class ItemMallPackets
{
    public const ushort ReceivableListMessage = 33356;
    public const ushort InitializationMessage = 34943; // Zone, not World.
    public const ushort BalanceMessage = 48600;
    public const ushort CatalogMessage = 362;
    public const ushort LocalCatalogVersion = 1;
    public const ushort PurchaseResultMessage = 59851;
    public const ushort ClaimResultMessage = 46355;
    public const ushort QuotaUsageMessage = 19611;

    // .58 reader 0x141192FF0 -> 0x1411A2FB0 -> 0x140434D90 -> event329.
    // Two unused u16 headers, signed-positive row count; each row is cat/pos/template/bundle count/purchased units.
    public static IEnumerable<byte[]> QuotaUsageChunks(IReadOnlyList<ItemMallQuotaUsage> usage)
    {
        for (var start = 0; start < usage.Count; start += 1000)
        {
            var batch = usage.Skip(start).Take(1000).ToArray();
            var packet = new PacketWriter(QuotaUsageMessage).U16(0).U16(0).U16(checked((ushort)batch.Length));
            foreach (var row in batch)
            {
                if (row.Category / 100 is < 1 or > 3 || row.Position == 0 || row.TemplateId == 0 || row.Quantity == 0)
                    throw new InvalidDataException("Invalid mall quota usage row.");
                packet.U16(row.Category).U16(row.Position).U32(row.TemplateId).U16(row.Quantity).U16(row.PurchasedUnits);
            }
            yield return packet.Build();
        }
    }

    public static byte[] Balance(ItemMallBalance balance) => new PacketWriter(BalanceMessage)
        .U32(balance.Primary).U32(balance.Secondary).Build();

    // .58 0x141137760 -> 0x1411A0B20 -> 0x1404350A0: result, updated balances.
    public static byte[] PurchaseResult(ItemMallPurchaseResult result) => new PacketWriter(PurchaseResultMessage)
        .U16(result.Status).U32(result.Balance.Primary).U32(result.Balance.Secondary).Build();

    // .58 0x14037FE30 -> 0x14119EDD0 -> 0x140434E90: result, delivery ID.
    public static byte[] ClaimResult(ItemMallClaimResult result) => new PacketWriter(ClaimResultMessage)
        .U16(result.Status).U32(result.DeliveryId).Build();

    public static byte[] ReceivableList(IReadOnlyList<ItemMallDelivery> deliveries)
    {
        if (deliveries.Count > 20) throw new InvalidDataException("Local mall pending list exceeds UI capacity.");
        var packet = new PacketWriter(ReceivableListMessage).U16(checked((ushort)deliveries.Count));
        foreach (var delivery in deliveries)
        {
            if (delivery.Id == 0 || delivery.TemplateId == 0 || delivery.Quantity == 0)
                throw new InvalidDataException("Invalid mall delivery.");
            // .58 0x141193760/0x14107CE70: ID/template/count/cursor/expiry/raw group.
            packet.U32(delivery.Id).U32(delivery.TemplateId).U16(delivery.Quantity).String(delivery.Cursor).U32(0).U16(0);
        }
        return packet.Build();
    }

    public static byte[] Catalog(ItemMallCatalog catalog)
        => CatalogBatch(catalog.Version, catalog.Products, true, catalog.Products.Count != 0,
            SearchCurrencies(catalog));

    // .58 0x140434DD0 clears on a new version and merges subsequent batches of that version.
    // UI event 321 refreshes only on the final completion flag (0x14073ACC0).
    public static IEnumerable<byte[]> CatalogChunks(ItemMallCatalog catalog)
    {
        if (catalog.Products.Count == 0) { yield return Catalog(catalog); yield break; }
        var start = 0;
        while (start < catalog.Products.Count)
        {
            var end = start; var size = 512; // Header and all currency search selectors.
            while (end < catalog.Products.Count && end - start < 1000)
            {
                var product = catalog.Products[end];
                var length = 52 + System.Text.Encoding.UTF8.GetByteCount(product.Text32Raw) +
                    System.Text.Encoding.UTF8.GetByteCount(product.Text34Raw);
                if (size + length > GameConnection.MaximumPayload) break;
                size += length; end++;
            }
            if (end == start) throw new InvalidDataException("Mall row exceeds packet limit.");
            var products = catalog.Products.Skip(start).Take(end - start).ToArray();
            yield return CatalogBatch(catalog.Version, products, start + products.Length == catalog.Products.Count, start == 0,
                SearchCurrencies(catalog));
            start = end;
        }
    }

    private static byte[] CatalogBatch(ushort version, IReadOnlyList<ItemMallProduct> products, bool complete,
        bool registerSearch, int[] currencies)
    {
        // S362 category/page availability is derived from rows, including selector records with no template.
        // .58 729570 creates the category9 search widget only for child2; 733AF0 otherwise returns early.
        // These records never enter ItemMallCatalog.Products or the server purchase authorization map.
        ItemMallProduct[] selectors = registerSearch ? currencies.Distinct()
            .SelectMany(currency => new ItemMallProduct[] { new((ushort)(currency * 100 + 9), 1, 0, 0, 0),
                new((ushort)(currency * 100 + 9), 2, 0, 0, 0, Page: 2) }).ToArray() : [];
        if (13L + 52L * (products.Count + selectors.Length) > GameConnection.MaximumPayload)
            throw new InvalidDataException("Mall catalog requires multiple wire batches.");
        var packet = new PacketWriter(CatalogMessage).U16(version).U32(0)
            .U16(checked((ushort)(products.Count + selectors.Length)));
        foreach (var product in products.Concat(selectors))
        {
            // .58 0x1411931B0 -> 0x140515D30. Preserve captured fields; new local rows use explicit zeros.
            // Page selects the native child tab. +102 filters body bits 1/0/3/2 (female/male/loli/shota).
            packet.U16(product.Category).U16(product.Position).U32(product.TemplateId).U16(product.Quantity)
                .U32(product.Price).U32(product.DiscountPriceRaw)
                // .58 0x140735B50: nonzero +16 displays the limit count, even with days=0.
                // Explicit operations policy controls both enforcement and display; captured raw rows stay unchanged.
                .U16(product.PurchaseLimit?.MaximumUnits ?? product.LimitRaw)
                .U32((uint)product.Field20Raw).U32((uint)(product.Field20Raw >> 32)).U32(product.Field28Raw)
                .String(product.Text32Raw).String(product.Text34Raw)
                .U32(product.Field36Raw).U16(product.RequiredLevel).U16(product.Page).U16(product.FlagsRaw)
                .U16(product.BodyTypeFilterMask).U16(product.DaysRaw).U16(product.ReservedRaw);
        }
        var result = packet.String("").Byte((byte)(complete ? 1 : 0)).Build();
        if (result.Length > GameConnection.MaximumPayload) throw new InvalidDataException("Mall catalog requires multiple wire batches.");
        return result;
    }

    private static int[] SearchCurrencies(ItemMallCatalog catalog) => catalog.SearchCurrencies?.ToArray() ??
        catalog.Products.Select(p => p.Category / 100).Append(1).Distinct().ToArray();

    // .58 0x141140DA0 -> 0x141175FD0 -> 0x1404172A0 stores a u16 vector.
    // Main ItemMall open 0x14072F640 requires index 1 != 0. Official ready has 11 entries.
    // Currency switch 0x1407427A0 -> 0x140712920 additionally checks GP index 2 / LP index 3.
    // Open the three visible shops; unrelated state entries stay disabled.
    public static byte[] InitializationState()
    {
        var packet = new PacketWriter(InitializationMessage).U32(11);
        for (var index = 0; index < 11; index++) packet.U16((ushort)(index is >= 1 and <= 3 ? 1 : 0));
        return packet.Build();
    }

    // .58 reader 0x141129850 reads two DWORDs, consumed by 0x140434BE0.
    // Field names/units are still unresolved; local accounts start with zero in both fields.
    public static byte[] EmptyBalance() => new PacketWriter(BalanceMessage).U32(0).U32(0).Build();

    // .58 reader 0x1411931B0: version, Field36, u16 item count, string, completion byte.
    // Event321 0x14073ACC0 requires the final byte for its UI refresh. This catalog is empty.
    public static byte[] EmptyCatalog() => new PacketWriter(CatalogMessage).U16(LocalCatalogVersion)
        .U32(0).U16(0).String("").Byte(1).Build();

    // .58 reader 0x141193760 and handler 0x14119EB00: CNE_CW_ClientItemMallReceivableList.
    // Local policy: no pending item-mall deliveries, so no account-owned entries are fabricated.
    public static byte[] EmptyReceivableList() => new PacketWriter(ReceivableListMessage).U16(0).Build();
}
