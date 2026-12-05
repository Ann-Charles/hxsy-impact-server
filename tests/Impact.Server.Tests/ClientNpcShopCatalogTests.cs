using Impact.Server.Persistence.ClientData;

internal static class ClientNpcShopCatalogTests
{
    internal static void Run()
    {
        IReadOnlySet<uint> restrictions = new HashSet<uint> { 2048, 32768, 262144 };
        Require(!ClientNpcShopCatalog.IsExcludedByNativeFilter(0, false, restrictions)
            && ClientNpcShopCatalog.IsExcludedByNativeFilter(2048, false, restrictions)
            && !ClientNpcShopCatalog.IsExcludedByNativeFilter(2048 | 4, false, restrictions)
            && ClientNpcShopCatalog.IsExcludedByNativeFilter(2048 | 4, true, restrictions),
            "The native all-bit versus type68 any-bit restriction polarity differs.");
        Require(ClientNpcShopCatalog.IsExcludedByNativeFilter(1u << 21, false, restrictions)
            && !ClientNpcShopCatalog.IsExcludedByNativeFilter(1u << 21, true, restrictions),
            "The native predicate considered bits beyond its actual bit0..20 loop.");

        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(path, game, index), resources);
        var catalog = new ClientNpcShopCatalog(resources, items);
        var shop = catalog.GetStore(514);
        Require(shop is { NativeIndicesResolved: true } && shop.Issues.Count == 0
            && shop.Goods.Select(item => item.TemplateId).SequenceEqual(new uint[]
            {
                110183, 110177, 110178, 110179, 110180, 110181, 110184, 110182, 110185,
                110186, 110187, 110189, 110190, 110191, 110192, 110193, 110194, 110196
            }) && shop.Goods.Select(item => item.OriginalSlot).SequenceEqual(new[]
            {
                0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 16, 17, 18, 20
            }), "Current store514 did not apply its real static native restriction producer.");
        Require(shop!.Goods.Select(item => item.NativeIndex).SequenceEqual(Enumerable.Range(0, 18).Select(value => (ushort)value))
            && shop.Goods[2].TemplateId == 110178,
            "Sparse source slots were confused with the post-filter native goods index.");
        Require(ReferenceEquals(shop, catalog.GetStore(514)),
            "Repeated purchase clicks rebuilt the same static store snapshot.");
        var material = catalog.GetStore(151);
        Require(material is { NativeIndicesResolved: true } && material.Goods.Select(item => item.TemplateId)
            .SequenceEqual(new uint[] { 30702, 30703, 30711 }),
            "Resolving restricted weapons disturbed the already mapped zero-mask material shop.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
