using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientItemCatalog(ClientDataCatalog catalog, ClientResourceCatalog? resources = null)
{
    private static class ItemColumns
    {
        public const int Type = 8; // Original column9 -> definition+376.
        public const int EquipmentPart = 9; // Column10 -> +384, independently consumed with Type.
        public const int StaticFlags = 10; // Column11 -> QWORD +392, shared with item-use qualification.
        public const int BodyTypeMask = 12; // Column13 -> signed u16 +404.
        public const int RequiredLevel = 13; // Column14 -> byte +406.
        public const int MaximumLevel = 14; // Column15 -> byte +407; zero means no upper bound.
        public const int ScoreQualificationReference = 15; // Column16 -> signed reference +408.
        public const int RequiredQualificationScore = 16; // Column17 -> signed threshold +412.
        public const int Parameter0 = 33; // Column34 -> +568 map key0.
        public const int Parameter1 = 34; // Column35 -> +568 map key1.
    }
    private readonly Lazy<MallDefinitions> mall = new(() => LoadMall(resources));
    // One catalog belongs to one selected sample/index snapshot. Cache static
    // definitions, never character inventory or a calculated equipment profile.
    private readonly ConcurrentDictionary<uint, Lazy<ItemDefinition?>> definitions = new();
    public IReadOnlyList<ItemDefinition> MallItems => mall.Value.Items;
    public IReadOnlyList<string> MallIssues => mall.Value.Issues;
    private readonly Lazy<(IReadOnlyList<ItemDefinition> Items, IReadOnlyList<string> Issues)> mallListings =
        new(() => QualifyListings(LoadMall(resources), resources));
    public IReadOnlyList<ItemDefinition> ListableMallItems => mallListings.Value.Items;
    public IReadOnlyList<string> MallListingIssues => mallListings.Value.Issues;

    public ItemDefinition? GetItem(uint id) => definitions.GetOrAdd(id,
        key => new Lazy<ItemDefinition?>(() => LoadItem(key), LazyThreadSafetyMode.ExecutionAndPublication)).Value;

    // GM must preserve the selected source/key even though the native runtime uses a shared ID namespace.
    public ClientResourceRow ResolveGrantSource(string source, string clientKey, uint id)
    {
        if (resources is null || source is not ("C_Item.ini" or "C_ItemMall.ini"))
            throw new InvalidDataException("GM requires a canonical item source.");
        var expected = source == "C_Item.ini" ? "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa"
            : "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba";
        if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info || info.Sha256 != expected)
            throw new InvalidDataException($"{source}: current item layout/hash differs.");
        var rows = resources.GetByClientKey(source, clientKey);
        if (rows.Count != 1 || rows[0].ClientId != id || rows[0].Fields.Length != 69 || UInt32(rows[0].Fields, 0) != id)
            throw new InvalidDataException($"{source} client_key={clientKey}: missing, ambiguous or invalid item definition.");
        var effectiveSource = mall.Value.ById.ContainsKey(id) ? "C_ItemMall.ini" : "C_Item.ini";
        var effective = resources.GetByClientId(effectiveSource, id);
        if (effective.Count != 1 || !effective[0].Fields.SequenceEqual(rows[0].Fields))
            throw new InvalidDataException($"{source} client_key={clientKey}: 与当前共享物品库 {effectiveSource} client_id={id} 冲突，不能按另一来源发放。");
        if (GetItem(id) is null) throw new InvalidDataException($"{source} client_id={id}: runtime definition unavailable.");
        return rows[0];
    }

    private ItemDefinition? LoadItem(uint id)
    {
        if (resources is not null && mall.Value.ById.TryGetValue(id, out var definition)) return definition;
        var source = catalog.GetItem(id);
        if (source is null) return null;
        return Parse(source);
    }

    private static ItemDefinition Parse(ClientDefinition source)
    {
        var id = source.Id;
        var fields = source.RawFields;
        if (fields.Length != 69)
            throw new InvalidDataException("The confirmed Impact item layout requires 69 fields.");

        // game.bin 18.0.1.58: parser 0x1411E6360, stack consumer 0x1404B0770.
        // Raw stack 0 describes single equipment whose +56 field holds durability.
        var type = checked((int)UInt32(fields, ItemColumns.Type));
        var costume = type is >= 31 and <= 36;
        // .58 0x1404ABEF0 part9 -> 0x140346990: ordinary types7..27
        // select the main/secondary slot by 1 << (type - 7), not an axe-only rule.
        var mainWeapon = type is >= 7 and <= 27 && UInt16(fields, ItemColumns.EquipmentPart) == 9;
        var fishing = type is >= 7001 and <= 7008;
        var slot = EquipmentSlot(type, UInt16(fields, ItemColumns.EquipmentPart));
        var issue = slot is null ? $"C_Item/C_ItemMall client_id={id}: unmapped type={type}, part={fields[ItemColumns.EquipmentPart]}." : null;
        int qualificationReference = Signed(fields[ItemColumns.ScoreQualificationReference]);
        int qualificationScore = Signed(fields[ItemColumns.RequiredQualificationScore]);
        if (qualificationReference < -1)
            throw new InvalidDataException($"client_id={id}: unknown score qualification reference {qualificationReference}.");
        var weaponMask = 0u;
        if (type == 31 && !TryWeaponCostumeMask(fields, out weaponMask))
        {
            slot = null;
            issue = $"client_id={id}: ambiguous weapon-costume parameters.";
        }
        int totalScore = 0;
        // Random parameter arrays need an instance producer; never select the first value.
        if (type == 40 && !TrySingleParameter(fields[ItemColumns.Parameter0], out totalScore))
        {
            slot = null;
            issue = $"client_id={id}: ambiguous crest score parameter0.";
        }
        return new ItemDefinition(id, Math.Max(1, (int)UInt16(fields, 27)), UInt16(fields, 53),
            slot, null, source.NameCn ?? source.NameBase)
        {
            ItemType = type,
            BagExpansionCapacity = ClientBagExpansionCatalog.Capacity(fields),
            StaticFlags = ReadStaticFlags(source),
            IconReference = fields[1],
            SourceName = source.NameBase,
            ListingBodyTypeMask = SignedMask(fields[ItemColumns.BodyTypeMask]),
            EquipmentGroup = costume ? (ushort)1 : fishing ? (ushort)2 : (ushort)0,
            AlternateEquipmentSlot = slot is null ? null : mainWeapon ? (ushort)6 :
                UInt16(fields, ItemColumns.EquipmentPart) == 12 && !fishing ? (ushort)12 : null,
            EquipmentIssue = issue,
            BodyTypeMask = slot is not null ? SignedMask(fields[ItemColumns.BodyTypeMask]) : null,
            CostumeWeaponClassMask = weaponMask,
            WeaponCostumeMode = type == 31 && TrySingleParameter(fields[ItemColumns.Parameter1], out var costumeMode) ? costumeMode : 0,
            WireUsesDurability = type != 56 && UInt16(fields, 27) == 0,
            RequiredLevel = checked((byte)UInt32(fields, ItemColumns.RequiredLevel)),
            QualityCode = ClientItemQualityCatalog.RequireTemplateQuality(fields[17]),
            HasUnmappedGrowthLevel = Enumerable.Range(23, 4).Any(i => !string.IsNullOrWhiteSpace(fields[i])),
            LifetimeUnit = UInt16(fields, 25),
            LifetimeValue = UInt32(fields, 26),
            ScoreQualificationReference = qualificationReference,
            RequiredQualificationScore = qualificationScore,
            RequiredTotalEidolonScore = totalScore,
            MaximumLevel = slot is not null ? checked((byte)UInt32(fields, ItemColumns.MaximumLevel)) : (byte)0,
            ClassMask = UInt32(fields, 68),
            EffectIds = Array.AsReadOnly(fields[22].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => ParseUInt32(value)).Where(value => value != 0).ToArray())
        };
    }

    // Current 1404ABEF0 validates group/type and part independently. Ordinary
    // groups0/4/5 admit type1..45 except costumes31..36; fishing group2 admits
    // type7001..7008. Persist the active ordinary group0 here.
    private static ushort? EquipmentSlot(int type, ushort part)
    {
        if (type is >= 31 and <= 36)
            return (type, part) switch
            {
                (32, 1) => 1,
                (33, 2) => 13,
                (34, 4) => 2,
                (35, 8) => 4,
                (31 or 36, 9) => 5,
                _ => null
            };
        if (type is not (>= 1 and <= 45 or >= 7001 and <= 7008)) return null;
        return part switch
        {
            1 => 1,
            2 => 13,
            4 => 2,
            5 => 3,
            6 => 7,
            7 => 8,
            8 => 4,
            9 when type == 7001 => 5,
            9 when type == 7002 => 6,
            9 when type is >= 7 and <= 27 => 5,
            10 => 9,
            11 => 10,
            12 when type == 7008 => 12,
            12 => 11,
            >= 15 and <= 20 => part,
            _ => null
        };
    }

    private static ushort SignedMask(string raw)
    {
        var value = string.IsNullOrWhiteSpace(raw) ? 0 : int.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (value is < short.MinValue or > ushort.MaxValue) throw new OverflowException("Body-type mask exceeds its native u16 field.");
        return (ushort)(value < 0 ? value + 65536 : value);
    }

    // 0x1404ACFE4 checks type31's parameter1 bypass or parameter0 weapon family.
    // 0x1411E7C10 randomly chooses multi-value parameters. Only deterministic single
    // values are supported here; an ambiguous definition has no equip destination.
    private static bool TryWeaponCostumeMask(string[] fields, out uint mask)
    {
        mask = 0;
        if (!TrySingleParameter(fields[ItemColumns.Parameter1], out var bypass)) return false;
        if (bypass != 0) return true;
        if (!TrySingleParameter(fields[ItemColumns.Parameter0], out var weaponType) || weaponType is < 7 or > 27) return false;
        mask = 1u << (weaponType - 7);
        return true;
    }

    private static bool TrySingleParameter(string raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var entries = raw.Split(';');
        return entries.Length == 1 && int.TryParse(entries[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private static int Signed(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 :
        int.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private sealed record MallDefinitions(IReadOnlyList<ItemDefinition> Items,
        IReadOnlyDictionary<uint, ItemDefinition> ById, IReadOnlyList<string> Issues);

    private static MallDefinitions LoadMall(ClientResourceCatalog? resources)
    {
        if (resources is null) throw new InvalidOperationException("Mall definitions require the full reference catalog.");
        var rows = resources.GetAll("C_ItemMall.ini");
        if (rows.Count == 0) throw new InvalidDataException("The current client mall table is missing or empty.");
        var text = resources.GetAll("T_ItemMall_cn.ini");
        var names = new Dictionary<uint, string>();
        foreach (var row in text)
        {
            if (row.ClientId is not { } id || row.Fields.Length != 3 || !names.TryAdd(id, row.Fields[1]))
                throw new InvalidDataException("Ambiguous or malformed mall translation.");
        }
        var items = new Dictionary<uint, ItemDefinition>();
        var issues = new List<string>();
        var seen = new HashSet<uint>();
        // .58 loader 0x1411D81E0 loads C_Item and C_ItemMall into the same store,
        // both through 0x1411E7D00/0x1411E6360. Their 69-column item layouts are shared.
        foreach (var row in rows)
        {
            if (row.ClientId is not { } id || id == 0 || !seen.Add(id))
                throw new InvalidDataException("Ambiguous or invalid mall client ID.");
            try
            {
                if (row.Fields.Length != 69) throw new InvalidDataException("Expected 69 mall fields.");
                var definition = Parse(new(id, row.Fields[7], names.GetValueOrDefault(id), row.Fields));
                items.Add(id, definition);
            }
            catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
            {
                // Preserve malformed source rows in the reference DB; never sell a guessed definition.
                issues.Add($"C_ItemMall client_id={id}, source_row={row.SourceRow}: {error.GetType().Name}");
            }
        }
        if (items.Count == 0) throw new InvalidDataException("No validated mall item definitions.");
        return new(Array.AsReadOnly(items.Values.OrderBy(item => item.Id).ToArray()), items,
            issues.AsReadOnly());
    }

    private static (IReadOnlyList<ItemDefinition> Items, IReadOnlyList<string> Issues) QualifyListings(
        MallDefinitions definitions, ClientResourceCatalog? resources)
    {
        if (resources is null) throw new InvalidOperationException("Mall listings require canonical resource facts.");
        var index = resources.GetPackageResources();
        var items = new List<ItemDefinition>();
        var issues = new List<string>();
        foreach (var item in definitions.Items)
        {
            var path = ClientPackageResourceIndex.ItemIconPath(item.IconReference);
            bool? present = path is not null && index.TryGetValue(path, out var resource) ? resource.Present : null;
            var reason = ItemMallListingPolicy.ExclusionReason(item, present);
            if (reason is null) items.Add(item);
            else issues.Add($"C_ItemMall client_id={item.Id}: {reason}; icon_reference={item.IconReference}.");
        }
        return (items.AsReadOnly(), issues.AsReadOnly());
    }

    private static ulong ReadStaticFlags(ClientDefinition source)
    {
        var raw = source.RawFields[ItemColumns.StaticFlags];
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        if (ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var flags)) return flags;
        throw new InvalidDataException($"C_Item/C_ItemMall client_id={source.Id}: original column11 static_flags_raw='{raw}' is outside its native u64 domain.");
    }

    private static ushort UInt16(string[] fields, int index) => checked((ushort)UInt32(fields, index));
    private static uint UInt32(string[] fields, int index) => ParseUInt32(fields[index]);

    private static uint ParseUInt32(string value) => string.IsNullOrWhiteSpace(value) ? 0 :
        uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
