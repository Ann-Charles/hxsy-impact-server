namespace Impact.Server.Domain;

public readonly record struct ItemMallPlacement(ushort Category, ushort Page);

// .58 native category/child labels: 0x140724680 / 0x140729570.
// Assignment from template type/name is local policy; no official sale list is present in C_ItemMall.
public static class ItemMallCategories
{
    public static bool IsSupported(ushort category, ushort page) => category / 100 is >= 1 and <= 3 &&
        page >= 1 && page <= ((category % 100) switch
        {
            2 or 8 => 8,
            1 or 3 or 4 or 5 or 6 or 7 or 48 => 3,
            49 or 51 or 52 or 53 or 81 or 97 or 99 => 1,
            _ => 0
        });

    public static ItemMallPlacement Place(ItemDefinition item)
    {
        var placement = item.ItemType switch
        {
            32 => new ItemMallPlacement(102, 1), // Head appearance
            33 => new(102, 2), // Face appearance
            34 => new(102, 3), // Body appearance
            35 => new(102, 4), // Back appearance
            31 or 36 => new(102, 5), // Weapon appearance
            41 => new(102, 6), // Mount
            89 => new(102, 7), // Furniture
            64 or 93 or 121 or 122 or 128 or 129 => new(102, 8), // Appearance/mount supplies
            70 => new(103, 1), // Eidolon keys
            43 or 44 or 69 or 72 or 78 or 83 or 84 or 103 or 105 or 108 => new(103, 2), // Eidolon supplies
            94 => new(103, 3), // Pets
            60 => new(104, 1), // Fortification
            77 or 102 or 106 or 109 or 112 or 113 or 114 or 115 or 132 or 133 or 134 => new(104, 2), // Refining
            >= 1 and <= 27 or 58 or 59 or 68 or 73 or 80 => new(104, 3), // Equipment/other strengthening
            56 => new(105, 1), // Capacity expansion
            74 => new(106, 1), // Dye
            62 or 63 or 104 => new(107, 1), // Packs, recipes, selection boxes
            79 or 81 or 100 or 101 or 127 => new(108, 8), // Enchantment/cards and other evolution supplies
            _ => new(105, 3) // Unresolved/general consumables remain visible under other goods.
        };
        // Shared consumable/pack types also contain domain-specific goods. Use the current DB's localized name.
        if (item.ItemType is 57 or 62 or 63 or 104)
        {
            if (item.Name.Contains("源神", StringComparison.Ordinal)) return new(103, 2);
            if (item.Name.Contains("宠物", StringComparison.Ordinal)) return new(103, 3);
            if (item.Name.Contains("染色", StringComparison.Ordinal)) return new(106, 1);
            if (item.Name.Contains("时装", StringComparison.Ordinal) || item.Name.Contains("坐骑", StringComparison.Ordinal) ||
                item.Name.Contains("头饰", StringComparison.Ordinal) || item.Name.Contains("面饰", StringComparison.Ordinal) ||
                item.Name.Contains("背饰", StringComparison.Ordinal) || item.Name.Contains("服饰", StringComparison.Ordinal))
                return new(102, 8);
            if (item.Name.Contains("强化", StringComparison.Ordinal)) return new(104, 1);
            if (item.Name.Contains("洗炼", StringComparison.Ordinal)) return new(104, 2);
            if (item.Name.Contains("扩充", StringComparison.Ordinal)) return new(105, 1);
            if (item.Name.Contains("掉宝", StringComparison.Ordinal)) return new(105, 2);
        }
        return placement;
    }
}
