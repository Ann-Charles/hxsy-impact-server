using Impact.Server.Persistence.ClientData;

internal static class ClientItemQualityCatalogTests
{
    internal static void Run()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var catalog = new ClientItemQualityCatalog(resources);
        var axe = resources.GetByClientId("C_Item.ini", 110178).Single().Fields;
        Require(catalog.TryCreateEquipmentPolicy(axe, out var policy, out var reason)
            && reason is null && policy is
            {
                QualityCode: 4, AttributeMin: 110, AttributeMax: 120,
                ComboRatioMin: 110, ComboRatioMaxExclusive: 120
            }
            && policy.Category0.Count == 7 && policy.Category1.Count == 12,
            "The current axe source did not produce its exact quality4 creation policy.");
        Require(policy!.Category1.Select(candidate => candidate.ReferenceId).SequenceEqual(new uint[]
            { 376, 377, 378, 379, 380, 381, 751, 752, 753, 754, 755, 756 })
            && policy.Category1.All(candidate => candidate.Weight == 10)
            && policy.Category1.Select(candidate => candidate.UniqueKey).Distinct().Order().SequenceEqual(new ushort[] { 2, 3 })
            && policy.Category0.Select(candidate => candidate.ReferenceId).SequenceEqual(new uint[] { 2165, 2166, 2167, 2168, 2169, 2170, 2171 }),
            "The combo candidate source changed weights/order or removed duplicate native keys before drawing.");
        Require(ReferenceEquals(policy.Category1, catalog.GetCandidates(9, 3, 1, 1)),
            "Repeated quality creation rebuilt the same canonical candidate pool.");
        var withoutComboFlag = axe.ToArray();
        withoutComboFlag[10] = "8";
        Require(catalog.TryCreateEquipmentPolicy(withoutComboFlag, out var noCombo, out _)
            && noCombo is not null && noCombo.Category0.Count == 0 && noCombo.Category1.Count == 0,
            "Quality4 generated combos without the native static bit8 gate.");
        var additionalFlag = axe.ToArray();
        additionalFlag[10] = ((1UL << 3) | (1UL << 8) | (1UL << 38) | (1UL << 49)).ToString();
        Require(!catalog.TryCreateEquipmentPolicy(additionalFlag, out _, out var flagReason)
            && flagReason is not null && flagReason.Contains("Additional static item flag branches", StringComparison.Ordinal),
            "An unmapped static flag branch silently reused the default equipment instance policy.");
        var opaqueCreationInput = axe.ToArray();
        opaqueCreationInput[55] = "60";
        Require(!catalog.TryCreateEquipmentPolicy(opaqueCreationInput, out _, out _),
            "An unmapped nonzero creation input silently became a permanent equipment instance.");
        Require(catalog.GetCandidates(250, 107, 1, 0).Count == 0 && catalog.GetCandidates(250, 107, 1, 1).Count == 0,
            "An absent canonical type/level pool was replaced with guessed rows.");
        Require(catalog.GetCandidates(250, 107, 0, 0).Count == 0 && catalog.GetCandidates(250, 107, 0, 1).Count == 0,
            "The native level0 node created a pool for an absent current item type.");
        var minZero = axe.ToArray();
        minZero[13] = "0";
        var minZeroAccepted = catalog.TryCreateEquipmentPolicy(minZero, out var minZeroPolicy, out var minZeroReason);
        Require(minZeroAccepted
                ? minZeroPolicy is not null && minZeroPolicy.Category0.Count >= 7 && minZeroPolicy.Category1.Count > 12
                : minZeroReason == "The current combo pool needs a mapped locale/RD context.",
            "The native level0 node reused the normal bounds or bypassed an unmapped locale/RD context.");
        var introduced = resources.GetByClientId("C_Item.ini", 110196).Single().Fields;
        Require(catalog.TryCreateEquipmentPolicy(introduced, out var added, out _) && added is not null
            && added.Category0.Count == 7 && added.Category1.Count == 12,
            "The added current ordinary weapon type lost the shared source-backed pool adaptation.");
        var unsupported = axe.ToArray();
        unsupported[17] = "6";
        Require(!catalog.TryCreateEquipmentPolicy(unsupported, out _, out _), "Unmapped quality6 reused the quality4 policy.");
        unsupported = axe.ToArray(); unsupported[8] = "28";
        Require(!catalog.TryCreateEquipmentPolicy(unsupported, out _, out _), "A different item family reused the ordinary weapon policy.");
        var shop = new ClientNpcShopCatalog(resources).GetStore(514);
        Require(shop is { NativeIndicesResolved: true } && shop.Goods.Count == 18
            && shop.Goods.All(goods => !goods.PlainInstance && goods.EquipmentCreationPolicy is not null
                && goods.UnsupportedReason is null),
            "The opened equipment shop did not preserve real typed equipment creation policies for all retained goods.");
        foreach (var template in new uint[] { 10067, 10079, 10083, 10053, 110048 })
        {
            var fields = resources.GetByClientId("C_Item.ini", template).Single().Fields;
            Require(catalog.TryCreateEquipmentPolicy(fields, out var white, out _) && white is
                { QualityCode: 0, AttributeMin: 100, AttributeMax: 110, ComboRatioMin: 100,
                    ComboRatioMaxExclusive: 110, Category0DrawCount: 1, Category1DrawCount: 2 },
                "A canonical white armor/weapon did not produce its distinct creation policy.");
            var timed = fields.ToArray(); timed[24] = "2"; timed[25] = "30";
            Require(!catalog.TryCreateEquipmentPolicy(timed, out _, out _), "A timed white template silently became permanent equipment.");
            var bound = fields.ToArray(); bound[10] = (ulong.Parse(fields[10]) | (1UL << 38)).ToString();
            Require(!catalog.TryCreateEquipmentPolicy(bound, out _, out _), "An unmapped white static flag reused the ordinary creation policy.");
        }
        foreach (var id in new ushort[] { 3, 11, 483 })
            Require(new ClientNpcShopCatalog(resources).GetStore(id) is { NativeIndicesResolved: true } whiteShop
                && whiteShop.Goods.All(g => g.UnsupportedReason is null && g.EquipmentCreationPolicy?.QualityCode == 0),
                "A real white armor/weapon store lost purchase eligibility or native indices.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
