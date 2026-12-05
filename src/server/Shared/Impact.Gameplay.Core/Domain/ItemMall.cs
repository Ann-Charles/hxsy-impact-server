using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Impact.Server.Domain;

public sealed record ItemMallProduct(ushort Category, ushort Position, uint TemplateId, ushort Quantity,
    uint Price, ushort RequiredLevel = 0, ushort Page = 1, ushort BodyTypeFilterMask = ushort.MaxValue)
{
    public uint DiscountPriceRaw { get; init; }
    public ushort LimitRaw { get; init; }
    [System.Text.Json.Serialization.JsonNumberHandling(System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString |
        System.Text.Json.Serialization.JsonNumberHandling.WriteAsString)]
    public ulong Field20Raw { get; init; }
    public uint Field28Raw { get; init; }
    public string Text32Raw { get; init; } = "";
    public string Text34Raw { get; init; } = "";
    public uint Field36Raw { get; init; }
    public ushort FlagsRaw { get; init; }
    public ushort DaysRaw { get; init; }
    public ushort ReservedRaw { get; init; }
    public bool Purchasable { get; init; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public MallPurchaseLimit? PurchaseLimit { get; init; }
}
public readonly record struct ItemMallBalance(uint Primary, uint Secondary);
public sealed record ItemMallDelivery(uint Id, uint TemplateId, ushort Quantity)
{
    public string Cursor => Id.ToString("D10", System.Globalization.CultureInfo.InvariantCulture);
}
public sealed record ItemMallPurchaseResult(ushort Status, ItemMallBalance Balance)
{
    // Server diagnostics only; never encoded into the native purchase response.
    public string? RejectionReason { get; init; }
    public IReadOnlyList<ItemMallQuotaUsage> QuotaUsage { get; init; } = [];
}
public sealed record ItemMallQuotaUsage(ushort Category, ushort Position, uint TemplateId, ushort Quantity, ushort PurchasedUnits);
public sealed record ItemMallAccountCatalog(ItemMallCatalog Catalog, IReadOnlyList<ItemMallQuotaUsage> QuotaUsage);
public sealed record ItemMallClaimResult(ushort Status, uint DeliveryId, InventorySnapshot? Before = null,
    InventorySnapshot? After = null);

// Product definitions are separate from the operational sale list.
public sealed class ItemMallCatalog
{
    public ushort Version { get; }
    public IReadOnlyList<ItemMallProduct> Products { get; }
    public IReadOnlyList<int>? SearchCurrencies { get; init; }
    public static ItemMallCatalog Empty { get; } = new(1, []);

    public ItemMallCatalog(ushort version, IReadOnlyList<ItemMallProduct> products)
    {
        if (version == 0 || products.Count > ushort.MaxValue || products.Any(p => !ItemMallCategories.IsSupported(p.Category, p.Page) ||
            p.Position is 0 or > 32767 ||
            p.TemplateId == 0 || p.Quantity == 0 || p.Price is 0 or > int.MaxValue ||
            p.Text32Raw is null || p.Text34Raw is null || p.Text32Raw.Length > 2000 || p.Text34Raw.Length > 2000) ||
            products.Select(p => (p.Category, p.Position)).Distinct().Count() != products.Count)
            throw new InvalidDataException("Invalid item-mall catalog tuple or text.");
        Version = version;
        foreach (var product in products) product.PurchaseLimit?.Validate();
        // S19611 matches category/template/bundle quantity, ignoring the position field.
        // Such aliases must share one counter, otherwise the native UI cannot represent their quotas.
        if (products.Where(p => p.PurchaseLimit is not null).GroupBy(p => (p.Category, p.TemplateId, p.Quantity))
            .Any(g => g.Select(p => p.PurchaseLimit).Distinct().Count() > 1))
            throw new InvalidDataException("Native mall quota aliases must share the same account rule.");
        Products = Array.AsReadOnly(products.ToArray());
    }

    public static ItemMallCatalog FromMallItems(IReadOnlyList<ItemDefinition> items, uint unitPrice = 50,
        ushort recommendedCount = 6)
    {
        if (items.Count is 0 or > 32767 || items.Select(item => item.Id).Distinct().Count() != items.Count ||
            unitPrice is 0 or > int.MaxValue)
            throw new InvalidDataException("Invalid local mall listing policy or definitions.");
        var products = new List<ItemMallProduct>();
        ushort position = 0;
        // Positions are derived deterministically from the current source's client IDs.
        // The client paginates six visible rows itself; wire field 'page' is a tab selector.
        foreach (var item in items.OrderBy(item => item.Id))
        {
            ++position;
            var placement = ItemMallCategories.Place(item);
            products.Add(new(placement.Category, position, item.Id, 1, unitPrice, item.RequiredLevel, placement.Page,
                item.ListingBodyTypeMask));
            // Native 148 is 'new arrivals', not an all-items or recommended category.
            if (position <= recommendedCount) products.Add(new(148, position, item.Id, 1, unitPrice, item.RequiredLevel,
                BodyTypeFilterMask: item.ListingBodyTypeMask));
        }
        // Changing local prices or recommendations invalidates an already-open client cache.
        // Reserve versions 1/2 for the earlier empty/four-item catalogs.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> bytes = stackalloc byte[20];
        foreach (var product in products)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, product.Category);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[2..], product.Position);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes[4..], product.TemplateId);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[8..], product.Quantity);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes[10..], product.Price);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[14..], product.RequiredLevel);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[16..], product.Page);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[18..], product.BodyTypeFilterMask);
            hash.AppendData(bytes);
        }
        var version = (ushort)(3 + BinaryPrimitives.ReadUInt16LittleEndian(hash.GetHashAndReset()) % (ushort.MaxValue - 2));
        return new(version, products);
    }
}
