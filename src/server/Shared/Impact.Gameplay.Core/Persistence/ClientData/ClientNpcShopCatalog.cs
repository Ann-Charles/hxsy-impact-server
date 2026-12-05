using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current .58 Store parser 0x14123FA00 and Item parser 0x1411E6360.
// Full native vector order is retained. Unsupported purchase branches are not removed.
public sealed class ClientNpcShopCatalog(ClientResourceCatalog resources)
{
    // Keep callers compatible; item creation/equip qualification belongs to the
    // purchase transaction. Native vector construction needs only the raw holder.
    public ClientNpcShopCatalog(ClientResourceCatalog resources, ClientItemCatalog _) : this(resources) { }

    private readonly ConcurrentDictionary<ushort, Lazy<NpcShopDefinition?>> stores = new();
    private readonly Lazy<NativeShopRestrictions> restrictions = new(() => LoadRestrictions(resources));
    private readonly ClientItemQualityCatalog quality = new(resources);

    // Definitions and their native indices belong to one hash-checked static snapshot.
    // Retain that snapshot instead of repeating the shared-holder and item joins per click.
    public NpcShopDefinition? GetStore(ushort storeId) => storeId == 0 ? null
        : stores.GetOrAdd(storeId, id => new(() => LoadStore(id))).Value;

    private NpcShopDefinition? LoadStore(ushort storeId)
    {
        var rows = resources.GetByClientId("C_Store.ini", storeId);
        if (storeId == 0 || rows.Count != 1 || rows[0].Fields.Length != 123) return null;
        var fields = rows[0].Fields;
        var goods = new List<NpcShopGoodsDefinition>();
        var issues = new List<string>();
        var resolved = true;
        for (var slot = 0; slot < 40; slot++)
        {
            var itemId = UInt(fields[3 + slot * 3]);
            var count = checked((ushort)UInt(fields[5 + slot * 3]));
            if (itemId == 0 || count == 0) continue;
            // The current holder loads C_Item and then C_ItemMall into one item namespace.
            var source = resources.GetByClientId("C_ItemMall.ini", itemId);
            var sourceTable = "C_ItemMall.ini";
            if (source.Count == 0) { source = resources.GetByClientId("C_Item.ini", itemId); sourceTable = "C_Item.ini"; }
            if (source.Count != 1 || source[0].Fields.Length != 69)
            {
                resolved = false;
                issues.Add($"Store {storeId}, original slot {slot}: item {itemId} has no exact shared-holder definition.");
                continue;
            }
            var raw = source[0].Fields;
            var mask = UInt(raw[68]);
            var itemType = checked((int)UInt(raw[8]));
            var nativeFilterUnresolved = false;
            if (mask != 0)
            {
                var filter = restrictions.Value;
                if (!filter.Resolved)
                {
                    resolved = false;
                    nativeFilterUnresolved = true;
                    issues.Add($"Store {storeId}, original slot {slot}: {filter.Issue}");
                }
                else if (IsExcludedByNativeFilter(mask, itemType == 68, filter.Masks)) continue;
            }
            var stack = checked((ushort)UInt(raw[27]));
            var templateQuality = ClientItemQualityCatalog.TemplateQuality(raw[17]);
            var priceType = UInt(raw[28]);
            var price = Float(raw[29]);
            var flags = ULong(raw[10]);
            var conditions = new[] { 15, 16, 56, 57 }.Any(index => !Zero(raw[index]));
            // Stackable use effects stay on the static template. Buying a potion
            // does not execute its effect or require an item-use handler.
            var material = itemType is 57 or 58 && flags is 0 or 8
                && stack > 0 && stack <= short.MaxValue
                && new[] { 5, 22, 33, 34, 35, 36, 54 }.All(index => Zero(raw[index]));
            var potion = itemType == 57 && flags == 1 && stack > 1 && stack <= short.MaxValue
                && templateQuality == 0 && new[] { 5, 33, 34, 35, 36, 53, 54 }.All(index => Zero(raw[index]))
                && (Zero(raw[55]) || raw[55] == "1")
                && Enumerable.Range(56, 12).All(index => Zero(raw[index]));
            var plain = material || potion;
            // Current type34/part4 quality2 body costumes: static flags bit9,
            // no combo bit8, no expiry inputs (original25/26), deterministic
            // parameters. Original62 remains template data, not an instance timer.
            var costume = itemType == 34 && UInt(raw[9]) == 4 && flags == 512
                && templateQuality == 2 && stack == 0 && UInt(raw[53]) > 0
                && new[] { 5, 22, 24, 25, 33, 34, 35, 36, 54 }.All(index => Zero(raw[index]))
                && Enumerable.Range(55, 13).All(index => index == 61
                    ? Zero(raw[index]) || raw[index] == "2" : Zero(raw[index]));
            // Current fishing definitions are outside the ordinary equipment
            // quality/combo family. Buying retains static effects/parameters and
            // does not execute fishing, equip a rod, or start an instance timer.
            var fishingPart = itemType switch
            {
                7001 or 7002 => 9u, 7003 => 1u, 7004 => 4u, 7005 => 8u, 7006 => 5u, _ => 0u
            };
            var fishing = fishingPart != 0 && UInt(raw[9]) == fishingPart
                && templateQuality <= 6 && flags is 0 or 8 or 512
                && (itemType == 7002 ? flags == 0 && stack > 1 && stack <= short.MaxValue : stack == 1)
                && new[] { 5, 24, 25, 33, 34, 35, 36, 53, 54 }.All(index => Zero(raw[index]))
                && Enumerable.Range(55, 13).All(index => index == 61 ? raw[index] == "3" : Zero(raw[index]));
            NpcShopEquipmentCreationPolicy? equipment = null;
            string? creationIssue = null;
            if (!plain && !costume && !fishing) quality.TryCreateEquipmentPolicy(raw, out equipment, out creationIssue);
            var unsupported = nativeFilterUnresolved ? "Current native restriction filter is not resolved."
                : priceType != 1 ? "The authoritative currency/discount branch is not mapped."
                : !float.IsFinite(price) || price <= 0 ? "The current base price is not positive and finite."
                : conditions ? "Additional original16/17/57/58 conditions require their mapped authoritative subsystem."
                : !plain && !costume && !fishing && equipment is null ? creationIssue
                    ?? "Equipment quality, binding, expiry or other instance side effects require a mapped creation policy."
                : null;
            goods.Add(new(checked((ushort)goods.Count), slot, itemId, count, stack, priceType, price,
                flags, itemType, plain, unsupported, sourceTable, source[0].SourceRow)
            { EquipmentCreationPolicy = equipment, CostumeQualityCode = costume ? (ushort)2 : null,
                FixedQualityCode = fishing ? templateQuality : null });
        }
        return new(storeId, UInt(fields[2]), goods.AsReadOnly(), resolved, issues.AsReadOnly());
    }

    // .58 0x1411D8304 -> 0x14122CDA0: C_WeaponSkill original column2
    // (+4) is inserted into holder+312 exactly when column29 (WORD+122) == 1.
    private static NativeShopRestrictions LoadRestrictions(ClientResourceCatalog resources)
    {
        var rows = resources.GetAll("C_WeaponSkill.ini");
        if (rows.Count == 0 || rows.Any(row => row.Fields.Length != 45 || row.ClientId is null))
            return new(false, new HashSet<uint>(), "The exact C_WeaponSkill restriction producer is missing or malformed.");
        return new(true, rows.Where(row => checked((ushort)UInt(row.Fields[28])) == 1)
            .Select(row => UInt(row.Fields[1])).ToHashSet(), null);
    }

    // .58 0x1411C7470 checks only bits0..20. type68 excludes on any match;
    // other types exclude only when every set bit matches. This is independent
    // of the player's class and of the later class/level confirmation dialog.
    public static bool IsExcludedByNativeFilter(uint mask, bool type68, IReadOnlySet<uint> restrictions)
    {
        if (mask == 0) return false;
        var all = true;
        for (var bit = 1u; bit <= 0x100000; bit <<= 1)
        {
            if ((mask & bit) == 0) continue;
            var matches = restrictions.Contains(bit);
            if (matches && type68) return true;
            if (!matches) all = false;
        }
        return !type68 && all;
    }

    private sealed record NativeShopRestrictions(bool Resolved, IReadOnlySet<uint> Masks, string? Issue);

    private static bool Zero(string raw) => string.IsNullOrWhiteSpace(raw) || raw.Trim() == "0";
    private static uint UInt(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static ulong ULong(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : ulong.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static float Float(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : float.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
}
