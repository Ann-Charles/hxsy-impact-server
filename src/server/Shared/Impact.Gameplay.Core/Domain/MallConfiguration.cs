namespace Impact.Server.Domain;

public sealed record MallTreeShop(ushort Currency, string Label, int Order, bool Enabled);
public sealed record MallTreeNode(ushort Category, ushort Page, string Label, int Order, bool Enabled);
public sealed record MallTreeConfiguration(MallTreeShop[] Shops, MallTreeNode[] Nodes)
{
    public bool Allows(ItemMallProduct product) => Shops.Any(s => s.Currency == product.Category / 100 && s.Enabled) &&
        Nodes.Any(n => n.Category == product.Category && n.Page == 0 && n.Enabled) &&
        Nodes.Any(n => n.Category == product.Category && n.Page == product.Page && n.Enabled);

    public static MallTreeConfiguration Default()
    {
        // Native .58 label/child semantics, not item-ID listing policy. GM labels/order are administrative.
        (ushort Code, string Label, string[] Children)[] groups =
        [
            (48, "新品上架", ["最新商品", "直升服务专区", "坐骑中秋满月庆"]),
            (1, "限时优惠", ["限时商品", "子分类2", "子分类3"]),
            (49, "每周限量", ["每周限量商品"]),
            (2, "时装坐骑", ["头饰外观", "面部外观", "服饰外观", "背饰外观", "武器外观", "坐骑", "家具", "时装坐骑用道具"]),
            (3, "源神相关", ["源神", "源神用道具", "宠物"]),
            (4, "装备强化", ["强化商品", "洗炼商品", "其它强化"]),
            (5, "其他道具", ["扩充商品", "掉宝商品", "其他商品"]),
            (8, "商品进化", ["头饰外观", "面部外观", "服饰外观", "背饰外观", "武器外观", "坐骑", "源神", "附魔卡与其他商品"]),
            (6, "时装染色", ["染色商品", "角色染色2", "角色染色2"]),
            (7, "特殊", ["特殊商品", "特殊道具2", "特殊道具3"]),
            (9, "商品筛选", ["筛选页1", "检索与体型筛选"]),
            (51, "幻想炼金快捷购", ["快捷购"]),
            (52, "彩虹炼金快捷购", ["快捷购"]),
            (53, "幻彩炼金快捷购", ["快捷购"]),
            (81, "采集分类81", ["子分类1"]),
            (97, "采集分类97", ["子分类1"]),
            (99, "采集分类99", ["子分类1"])
        ];
        var nodes = new List<MallTreeNode>();
        for (ushort currency = 1; currency <= 3; currency++)
            for (var index = 0; index < groups.Length; index++)
            {
                var group = groups[index]; var category = (ushort)(currency * 100 + group.Code);
                nodes.Add(new(category, 0, group.Label, index, true));
                for (var child = 0; child < group.Children.Length; child++)
                    nodes.Add(new(category, (ushort)(child + 1), group.Children[child], child, true));
            }
        return new([new(1, "AKP铺", 0, true), new(2, "GP铺", 1, true), new(3, "LP铺", 2, true)], nodes.ToArray());
    }

    public void Validate()
    {
        if (Shops is null || Nodes is null || Shops.Length != 3 || Nodes.Length > 400 ||
            Shops.Any(s => s is null) || Nodes.Any(n => n is null) ||
            Shops.Select(s => s.Currency).Distinct().Count() != 3 || Shops.Any(s => s.Currency is < 1 or > 3) ||
            Nodes.Select(n => (n.Category, n.Page)).Distinct().Count() != Nodes.Length)
            throw new ArgumentException("目录树币种、节点数量或分类键无效。");
        foreach (var shop in Shops) ValidateLabel(shop.Label, shop.Order);
        foreach (var node in Nodes)
        {
            ValidateLabel(node.Label, node.Order);
            var supported = node.Category / 100 is >= 1 and <= 3 && node.Category % 100 == 9 && node.Page <= 2 ||
                ItemMallCategories.IsSupported(node.Category, node.Page == 0 ? (ushort)1 : node.Page);
            if (!supported ||
                node.Page != 0 && !Nodes.Any(n => n.Category == node.Category && n.Page == 0))
                throw new ArgumentException($"分类 {node.Category}/{node.Page} 不受当前客户端支持或缺少父节点。");
        }
    }
    private static void ValidateLabel(string label, int order)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Length > 80 || order is < 0 or > 10000)
            throw new ArgumentException("目录名称须为1–80字，排序范围0–10000。");
    }
}

public sealed record MallAlchemyReward(ushort Kind, ushort Layer, ushort Column, uint TemplateId, ushort Quantity,
    ushort Field6Raw, ushort Field7Raw, ushort Field8Raw, ushort Field9Raw, uint Field10Raw, bool Enabled = true);
public sealed record MallWishReward(uint ConfigKey, ushort Kind, ushort DisplayTier, uint TemplateId, ushort Quantity,
    uint TargetWishValue, bool Enabled = true);
public sealed record MallHeroReward(uint RewardKey, uint TemplateId, uint Quantity, uint BaseTarget, uint MaxClaims,
    byte FlagRaw, uint TitleTextId, bool Enabled = true);
public sealed record MallActivityConfiguration(ushort Header1Raw, ushort Header2Raw, MallAlchemyReward[] Alchemy,
    MallWishReward[] Wish, MallHeroReward[] Hero)
{
    public static MallActivityConfiguration Empty() => new(0, 0, [], [], []);
    public void Validate()
    {
        if (Alchemy is null || Wish is null || Hero is null || Alchemy.Length > 90 || Wish.Length > 200 || Hero.Length > 200)
            throw new ArgumentException("活动配置数量无效。");
        if (Alchemy.Any(r => r is null) || Wish.Any(r => r is null) || Hero.Any(r => r is null))
            throw new ArgumentException("活动奖励不能包含空条目。");
        if (Alchemy.Select(r => (r.Kind, r.Layer, r.Column)).Distinct().Count() != Alchemy.Length ||
            Wish.Select(r => r.ConfigKey).Distinct().Count() != Wish.Length || Hero.Select(r => r.RewardKey).Distinct().Count() != Hero.Length)
            throw new ArgumentException("活动奖励键或格子重复。");
        foreach (var row in Alchemy)
            if (row.Kind is not (0 or 4 or 5) || row.Layer < 1 || row.Layer > (row.Kind == 0 ? 4 : 5) || row.Column is < 1 or > 6 || row.TemplateId == 0 || row.Quantity == 0)
                throw new ArgumentException("炼金须使用当前类型0/4/5、层1–5、列1–6与有效物品数量。");
        foreach (var row in Wish)
            if (row.ConfigKey == 0 || row.Kind is not (0 or 4 or 5) || row.DisplayTier is < 1 or > 5 || row.TemplateId == 0 || row.Quantity == 0 || row.TargetWishValue == 0)
                throw new ArgumentException("许愿池奖励键、档位、目标或数量无效。");
        foreach (var row in Hero)
            if (row.RewardKey == 0 || row.TemplateId == 0 || row.Quantity is 0 or > 65535 || row.BaseTarget == 0 || row.MaxClaims == 0)
                throw new ArgumentException("远征奖励键、目标、次数或数量无效（客户端数量显示上限65535）。");
    }
}
