using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class ItemMallCategoryTests
{
    public static Task Run()
    {
        // UI scenarios use the .58 native category/child labels, not raw item type as a category ID.
        (int Type, string Name, ushort Category, ushort Page)[] scenarios =
        [
            (32, "发型外观", 102, 1),
            (33, "面饰外观", 102, 2),
            (34, "服饰外观", 102, 3),
            (35, "背饰外观", 102, 4),
            (31, "武器外观", 102, 5),
            (41, "幻兽坐骑", 102, 6),
            (89, "房屋家具", 102, 7),
            (121, "头饰服纹石", 102, 8),
            (70, "源神启源之钥", 103, 1),
            (83, "源神洗炼卷", 103, 2),
            (94, "宠物", 103, 3),
            (60, "强化卷", 104, 1),
            (102, "装备重铸石", 104, 2),
            (80, "装备融合石", 104, 3),
            (56, "扩充背包", 105, 1),
            (57, "掉宝药剂", 105, 2),
            (57, "HP药水", 105, 3),
            (74, "时装染色剂", 106, 1),
            (62, "精选礼盒", 107, 1),
            (100, "卡牌突破装置", 108, 8),
            (63, "源神礼盒配方", 103, 2),
            (57, "时装洗炼药剂", 102, 8),
            (999, "未解析商品", 105, 3)
        ];
        var items = scenarios.Select((scenario, index) => new ItemDefinition((uint)(40001 + index), 1, 0, null, null, scenario.Name)
        { ItemType = scenario.Type }).ToArray();
        var catalog = ItemMallCatalog.FromMallItems(items, recommendedCount: 6);
        var normal = catalog.Products.Where(p => p.Category != 148).ToArray();
        Require(normal.Length == items.Length && catalog.Products.Count(p => p.Category == 148) == 6,
            "All goods were put in new arrivals, or classification lost/duplicated a normal listing.");
        for (var i = 0; i < scenarios.Length; i++)
            Require(normal[i].TemplateId == items[i].Id && normal[i].Category == scenarios[i].Category &&
                normal[i].Page == scenarios[i].Page && normal[i].Position == i + 1,
                $"Native category/child assignment differs for {scenarios[i].Name}.");
        var wire = ItemMallPackets.Catalog(catalog);
        for (var i = 0; i < catalog.Products.Count; i++)
            Require(BinaryPrimitives.ReadUInt16LittleEndian(wire.AsSpan(10 + 52 * i + 42)) == catalog.Products[i].Page,
                "The native child selector was replaced by the first child or a pagination number on the wire.");
        var reassigned = items.ToArray();
        reassigned[0] = reassigned[0] with { ItemType = 34 }; // Same category, different child must invalidate cache.
        Require(ItemMallCatalog.FromMallItems(reassigned).Version != catalog.Version, "Child changes retained a stale catalog version.");
        reassigned = items.ToArray();
        reassigned[0] = reassigned[0] with { ListingBodyTypeMask = 2 };
        var filtered = ItemMallCatalog.FromMallItems(reassigned);
        Require(filtered.Version != catalog.Version && filtered.Products.Where(p => p.TemplateId == reassigned[0].Id)
            .All(p => p.BodyTypeFilterMask == 2), "Body filter changes were not propagated to every listing/cache version.");
        var filteredWire = ItemMallPackets.Catalog(filtered);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(filteredWire.AsSpan(10 + 46)) == 2,
            "Female-only listing was encoded as the all-body sentinel.");
        var valid = items[0] with { IconReference = "W12345", SourceName = "正常外观" };
        Require(ItemMallListingPolicy.ExclusionReason(valid, true) is null, "Valid current listing was excluded.");
        foreach (var marker in new[] { "废弃可用", "廢棄可用", "弃用", "棄用" })
        {
            Require(ItemMallListingPolicy.ExclusionReason(valid with { Name = marker }, true) == "retired-name" &&
                ItemMallListingPolicy.ExclusionReason(valid with { SourceName = marker }, true) == "retired-name",
                "Retired base or translated names still enter the catalog.");
        }
        Require(ItemMallListingPolicy.ExclusionReason(valid with { IconReference = "" }, true) == "empty-icon-reference" &&
            ItemMallListingPolicy.ExclusionReason(valid, false) == "icon-resource-missing" &&
            ItemMallListingPolicy.ExclusionReason(valid, null) == "icon-index-evidence-missing" &&
            ItemMallListingPolicy.ExclusionReason(valid with { ItemType = 36 }, true) == "dynamic-icon-template-unresolved",
            "Missing icon facts or unsupported dynamic appearances were sold with a guessed icon.");
        ExpectInvalid(() => new ItemMallCatalog(3, [new(109, 1, 40001, 1, 50)]));
        ExpectInvalid(() => new ItemMallCatalog(3, [new(102, 1, 40001, 1, 50, Page: 9)]));
        ExpectInvalid(() => new ItemMallCatalog(3, [new(105, 1, 40001, 1, 50, Page: 4)]));
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void ExpectInvalid(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected invalid native mall category/child rejection.");
    }
}
