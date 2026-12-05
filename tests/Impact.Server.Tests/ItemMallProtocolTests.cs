using Impact.Server.Protocol;
using Impact.Server.Domain;

internal static class ItemMallProtocolTests
{
    internal static Task Run()
    {
        Require(ItemMallRequests.ReceivableListMessage == 7200 && ItemMallPackets.ReceivableListMessage == 33356,
            "Item mall receivable message IDs differ");

        // Independent synthetic wire fixture; UTF-8 lengths count bytes, not characters.
        byte[] body = [0xB2, 0xA1, 2, 0, 0x41, 0x42, 3, 0, 0xE4, 0xB8, 0xAD];
        Require(ItemMallRequests.ParseReceivableList(body) == new ItemMallReceivableRequest(0xA1B2, "AB", "中"),
            "Receivable request first field was truncated or interpreted as a business value");
        var reader = new PacketReader(body);
        Require(ItemMallRequests.ParseReceivableList(reader).Field == 0xA1B2 && reader.Remaining == 0,
            "Receivable request must consume both byte-counted strings and the exact body");
        Require(ItemMallRequests.ParseReceivableList([0xFF, 0xFF, 0, 0, 0, 0]).Field == ushort.MaxValue,
            "Unconfirmed request field must preserve all u16 values");
        for (var end = 0; end < body.Length; end++)
            ExpectInvalid(() => ItemMallRequests.ParseReceivableList(body[..end]));
        ExpectInvalid(() => ItemMallRequests.ParseReceivableList([.. body, 0]));
        ExpectInvalid(() => ItemMallRequests.ParseReceivableList([0, 0, 0xFF, 0xFF]));
        ExpectInvalid(() => ItemMallRequests.ParseReceivableList([0, 0, 0, 0, 0xFF, 0xFF]));

        // Observed empty reply shape: message 33356 + u16 count zero. No strings or request fields are echoed.
        Require(ItemMallPackets.EmptyReceivableList().SequenceEqual(new byte[] { 0x4C, 0x82, 0, 0 }),
            "Empty receivable list must contain only its message ID and zero u16 count");

        // Independent .58 Zone fixture: u32 count, AK/GP/LP gates at indices 1/2/3, others disabled.
        byte[] initialization = Convert.FromHexString("7F880B00000000000100010001000000000000000000000000000000");
        Require(ItemMallPackets.InitializationState().SequenceEqual(initialization),
            "AK/GP/LP must open through their own Zone states without enabling unrelated shops");
        Require(ItemMallPackets.EmptyBalance().SequenceEqual(new byte[] { 0xD8, 0xBD, 0, 0, 0, 0, 0, 0, 0, 0 }),
            "Local mall balance must encode two zero DWORDs");
        Require(ItemMallPackets.EmptyCatalog().SequenceEqual(new byte[] { 0x6A, 1, 1, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 1 }),
            "Empty catalog must include version, raw scalar, u16 count, empty string and completion flag");
        ItemMallRequests.ParseBalance(new PacketReader([]));
        ExpectInvalid(() => ItemMallRequests.ParseBalance(new PacketReader([0])));
        Require(ItemMallRequests.ParseCatalog([0xFF, 0xFF]).CurrentVersion == ushort.MaxValue,
            "Catalog query version must preserve all u16 values");
        ExpectInvalid(() => ItemMallRequests.ParseCatalog([]));
        ExpectInvalid(() => ItemMallRequests.ParseCatalog([1]));
        ExpectInvalid(() => ItemMallRequests.ParseCatalog([1, 0, 0]));
        // Independent .58 purchase body: four u16 values followed by three byte-counted strings.
        byte[] buy = [0x65, 0, 2, 0, 3, 0, 2, 0, 0, 0, 0, 0, 0, 0];
        Require(ItemMallRequests.PurchaseMessage == 25463 && ItemMallRequests.ClaimMessage == 43615 &&
            ItemMallRequests.ParsePurchase(new PacketReader(buy)) == new ItemMallPurchaseRequest(101, 2, 3, 2),
            "Purchase ID or tuple layout differs");
        for (var end = 0; end < buy.Length; end++)
            ExpectInvalid(() => ItemMallRequests.ParsePurchase(new PacketReader(buy[..end])));
        ExpectInvalid(() => ItemMallRequests.ParsePurchase(new PacketReader([.. buy, 0])));
        Require(ItemMallRequests.ParseClaim(new PacketReader([0xFF, 0xFF, 0xFF, 0xFF])) == uint.MaxValue,
            "Delivery ID was narrowed to a catalog position");
        for (var length = 0; length < 4; length++)
            ExpectInvalid(() => ItemMallRequests.ParseClaim(new PacketReader(new byte[length])));
        ExpectInvalid(() => ItemMallRequests.ParseClaim(new PacketReader(new byte[5])));
        Require(ItemMallPackets.PurchaseResult(new(1, new(0x44332211, 0x88776655)))
            .SequenceEqual(new byte[] { 0xCB, 0xE9, 1, 0, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88 }),
            "Purchase reply shifted status or balances");
        Require(ItemMallPackets.ClaimResult(new(25, 0x44332211))
            .SequenceEqual(new byte[] { 0x13, 0xB5, 25, 0, 0x11, 0x22, 0x33, 0x44 }),
            "Claim reply shifted status or delivery ID");
        Require(ItemMallPackets.ReceivableList([new(0x44332211, 1001, 3)])
            .SequenceEqual(new byte[] { 0x4C, 0x82, 1, 0, 0x11, 0x22, 0x33, 0x44, 0xE9, 3, 0, 0,
                3, 0, 10, 0, 0x31, 0x31, 0x34, 0x34, 0x32, 0x30, 0x31, 0x37, 0x34, 0x35,
                0, 0, 0, 0, 0, 0 }), "Nonempty pending list codec differs");
        // Full catalog fixture independently encodes the eighteen per-product fields, then completion.
        byte[] catalog = Convert.FromHexString("6A010200000000000300" +
            "65000200E9030000030005000000000000000000" +
            "0000000000000000000000000000000000000000" +
            "000001000000FFFF00000000" +
            "6D000100000000000000000000000000000000000000000000000000000000000000000000000000000001000000FFFF00000000" +
            "6D000200000000000000000000000000000000000000000000000000000000000000000000000000000002000000FFFF00000000" + "000001");
        Require(ItemMallPackets.Catalog(new ItemMallCatalog(2, [new(101, 2, 1001, 3, 5)]))
            .SequenceEqual(catalog), "Catalog product fixture differs");
        // The independent fixture's limit field begins at 10-byte header + 18-byte product prefix.
        // A local rule must remain visible without a fake remaining-days value, even if raw metadata is stale.
        var limitedProduct = new ItemMallProduct(101, 2, 1001, 3, 5)
        { LimitRaw = 7, PurchaseLimit = new("wire-limit", MallPurchaseLimitPeriod.Lifetime, 3) };
        var limitedWire = ItemMallPackets.Catalog(new ItemMallCatalog(2, [limitedProduct]));
        var limitedExpected = catalog.ToArray(); limitedExpected[28] = 3;
        Require(limitedWire.SequenceEqual(limitedExpected), "Configured account quota did not populate native limit display or altered unrelated fields.");
        limitedExpected[28] = 7;
        Require(ItemMallPackets.Catalog(new ItemMallCatalog(2, [limitedProduct with { PurchaseLimit = null }]))
            .SequenceEqual(limitedExpected), "Captured raw limit display changed without an explicit operations rule.");
        var largeCatalog = new ItemMallCatalog(3, Enumerable.Range(1, 2501)
            .Select(i => new ItemMallProduct(148, (ushort)i, (uint)(40000 + i), 1, 50)).ToArray());
        var chunks = ItemMallPackets.CatalogChunks(largeCatalog).ToArray();
        Require(chunks.Length == 3 && chunks.All(chunk => chunk.Length <= GameConnection.MaximumPayload) &&
            chunks.Select(chunk => chunk[^1]).SequenceEqual(new byte[] { 0, 0, 1 }),
            "Large mall catalog exceeded the frame limit or completed before the last batch");
        var productsSeen = new List<uint>();
        var searchPages = new List<ushort>();
        foreach (var chunk in chunks)
        {
            var chunkReader = new PacketReader(chunk);
            Require(chunkReader.U16() == 362 && chunkReader.U16() == 3 && chunkReader.U32() == 0, "Catalog batch header differs");
            var count = chunkReader.U16();
            for (var i = 0; i < count; i++)
            {
                var category = chunkReader.U16();
                var position = chunkReader.U16();
                var template = chunkReader.U32();
                if (category == 109)
                {
                    Require(template == 0 && chunkReader.U16() == 0 && chunkReader.U32() == 0,
                        "Search registration became a purchasable product.");
                    chunkReader.Raw(26);
                    Require(chunkReader.U16() == 0, "Search registration level differs.");
                    var page = chunkReader.U16();
                    Require(position == page && page is 1 or 2, "Search child selector differs.");
                    searchPages.Add(page);
                    chunkReader.Raw(8);
                    continue;
                }
                Require(category == 148, "Catalog batch category differs");
                Require(position == productsSeen.Count + 1 && template == 40000 + position,
                    "Catalog batch lost, repeated or reordered a product");
                productsSeen.Add(template);
                chunkReader.Raw(44); // Remaining product fields, independently sized by the confirmed layout.
            }
            Require(chunkReader.String() == "", "Catalog batch tail shifted");
            chunkReader.Byte(); chunkReader.End();
        }
        Require(productsSeen.Count == 2501, "Large catalog was truncated");
        Require(searchPages.SequenceEqual(new ushort[] { 1, 2 }), "Search selectors are missing or duplicated across batches.");
        // Independent S19611 fixture: two unused headers, count, category/position/template/bundle/purchased.
        var quotaWire = ItemMallPackets.QuotaUsageChunks([new(149, 123, 0x44332211, 50, 2)]).Single();
        Require(quotaWire.SequenceEqual(Convert.FromHexString("9B4C00000000010095007B001122334432000200")),
            "Native purchased-unit update field order or widths differ.");
        Require(!ItemMallPackets.QuotaUsageChunks([]).Any(), "Empty quota view emitted a spurious UI event.");
        var quotaBatches = ItemMallPackets.QuotaUsageChunks(Enumerable.Range(1, 1001)
            .Select(i => new ItemMallQuotaUsage(149, (ushort)i, (uint)i, 1, ushort.MaxValue)).ToArray()).ToArray();
        Require(quotaBatches.Select(packet => packet.Length).SequenceEqual(new[] { 12008, 20 }) &&
            quotaBatches.All(packet => packet.Length <= GameConnection.MaximumPayload), "Quota updates exceeded native batch limits.");
        ExpectInvalid(() => new ItemMallCatalog(1,
        [new ItemMallProduct(149, 1, 1001, 1, 50) { PurchaseLimit = new("alias-one", MallPurchaseLimitPeriod.Weekly, 1) },
         new ItemMallProduct(149, 2, 1001, 1, 50) { PurchaseLimit = new("alias-two", MallPurchaseLimitPeriod.Weekly, 1) }]));
        ExpectInvalid(() => ItemMallPackets.Catalog(largeCatalog));
        return Task.CompletedTask;
    }

    private static void ExpectInvalid(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected strict mall request rejection");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
