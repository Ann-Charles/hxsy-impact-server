using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record ItemBrowseRow(string Source, string ClientKey, uint? ClientId, string Name,
    string NameBase, string? NameCn, long? ItemType, long? RequiredLevel, long? StackLimit,
    string Category, string CategoryName)
{
    public long? QualityCode { get; init; }
    public string QualityName { get; init; } = "未解析品质";
    public string QualityRaw { get; init; } = "";
    public int FixedEffectCount { get; init; }
}
public sealed record ItemBrowseQuality(long? Code, string Name, int Count);
public sealed record ItemBrowseCategory(string Id, string Name, int Count);
public sealed record ItemBrowseType(long? Id, int Count);
public sealed record ItemBrowseSource(string Name, int Count, string Sha256);
public sealed record ItemBrowseResult(IReadOnlyList<ItemBrowseRow> Items, int Total, int Page, int PageSize,
    IReadOnlyList<ItemBrowseCategory> Categories, IReadOnlyList<ItemBrowseType> Types,
    IReadOnlyList<ItemBrowseSource> Sources, string Sample)
{
    public IReadOnlyList<ItemBrowseQuality> Qualities { get; init; } = [];
}
public sealed record ItemBrowseField(int Ordinal, string Column, string Status, string Evidence, string? Value);
public sealed record ItemBrowseResource(string Source, int SourceRow, string ClientKey, string Sha256,
    IReadOnlyList<ItemBrowseField> Fields);
public sealed record ItemBrowseDetail(ItemBrowseRow Item, string? Description, string EffectIds,
    long? InitialDurability, long? ClassMask, IReadOnlyList<ItemBrowseResource> Resources)
{
    public long? EquipmentPart { get; init; }
    public long? MaximumLevel { get; init; }
    public long? BodyTypeMask { get; init; }
    public string StaticFlagsRaw { get; init; } = "";
    public IReadOnlyList<ItemBrowseAttribute> BaseAttributes { get; init; } = [];
    public IReadOnlyList<ItemBrowseEffect> FixedEffects { get; init; } = [];
    public ItemBrowseCombinations? Combinations { get; init; }
}
public sealed record ItemBrowseAttribute(string Name, string Raw, long? Value);
public sealed record ItemBrowseMacro(int Slot, uint Id, bool IsEvent, IReadOnlyList<string> Arguments);
public sealed record ItemBrowseEffect(string ClientKey, string Name, string? Description, string? Issue,
    IReadOnlyList<ItemBrowseMacro> Macros);
public sealed record ItemBrowseCombo(uint ClientId, string Name, byte Category, string MinimumLevel,
    string MaximumLevel, string Weight, string UniqueKey, string Group, string LocaleLimit, string AttackAttribute,
    IReadOnlyList<ItemBrowseAttribute> Attributes, ItemBrowseEffect? Effect);
public sealed record ItemBrowseCombinations(ushort? Group, bool? Eligible, string Note,
    IReadOnlyList<ItemBrowseCombo> Candidates);

// An in-process search index over the same static resource catalog used by game services.
public sealed class ClientItemBrowseCatalog
{
    private static readonly string[] AllowedSources = ["C_Item.ini", "C_ItemMall.ini"];
    private static readonly (string Id, string Name)[] CategoryNames =
    [
        ("weapons", "武器"),
        ("armor", "防具与饰品"),
        ("appearance", "时装、坐骑与家具"),
        ("eidolon", "源神与宠物"),
        ("enhancement", "装备强化与洗炼"),
        ("packs", "礼包与配方"),
        ("dye", "染色道具"),
        ("evolution", "卡牌与商品进化"),
        ("supplies", "消耗与其他道具"),
        ("unclassified", "其他与待分类")
    ];
    private readonly ClientResourceCatalog resources;
    private readonly Lazy<Snapshot> snapshot;
    private readonly ClientItemQualityCatalog quality;
    private readonly Lazy<ClientCombatEffectCatalog?> effects;
    private sealed record Entry(ItemBrowseRow Row, string? Description, string Effects, long? Durability, long? ClassMask);
    private sealed record Snapshot(IReadOnlyList<Entry> Entries, IReadOnlyList<ItemBrowseSource> Sources, string Sample);

    public ClientItemBrowseCatalog(string databasePath, string gameSha256, string packageSha256)
        : this(new ClientResourceCatalog(databasePath, gameSha256, packageSha256))
    {
    }

    public ClientItemBrowseCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        quality = new(resources);
        effects = new(() => resources.GetSourceInfo("C_Enchant.ini") is null ? null : new(resources));
        snapshot = new(Load);
    }

    public ItemBrowseResult Search(string keyword = "", string source = "all", string category = "all",
        long? itemType = null, bool unknownType = false, int page = 1, int pageSize = 25,
        long? qualityCode = null, bool unknownQuality = false)
    {
        if (source != "all" && !AllowedSources.Contains(source, StringComparer.Ordinal))
            throw new ArgumentException("Unknown item source.");
        if (category != "all" && !CategoryNames.Any(value => value.Id == category))
            throw new ArgumentException("Unknown browse category.");
        if (keyword.Length > 100 || page < 1 || pageSize is < 1 or > 100 || itemType is < 0 or > uint.MaxValue
            || qualityCode is < 0 or > ushort.MaxValue || (unknownQuality && qualityCode is not null))
            throw new ArgumentException("Invalid item search bounds.");
        var data = snapshot.Value;
        var sourceEntries = data.Entries.Where(entry => source == "all" || entry.Row.Source == source).ToArray();
        var categories = CategoryNames.Select(value => new ItemBrowseCategory(value.Id, value.Name,
            sourceEntries.Count(entry => entry.Row.Category == value.Id))).ToArray();
        var categoryEntries = sourceEntries.Where(entry => category == "all" || entry.Row.Category == category).ToArray();
        var types = categoryEntries.GroupBy(entry => entry.Row.ItemType)
            .OrderBy(group => group.Key is null).ThenBy(group => group.Key)
            .Select(group => new ItemBrowseType(group.Key, group.Count())).ToArray();
        var qualities = categoryEntries.GroupBy(entry => entry.Row.QualityCode).OrderBy(g => g.Key is null).ThenBy(g => g.Key)
            .Select(g => new ItemBrowseQuality(g.Key, QualityName(g.Key), g.Count())).ToArray();
        keyword = keyword.Trim();
        var numeric = uint.TryParse(keyword, NumberStyles.None, CultureInfo.InvariantCulture, out var clientId);
        var matches = categoryEntries.Where(entry => (!unknownType || entry.Row.ItemType is null)
            && (itemType is null || entry.Row.ItemType == itemType)
            && (!unknownQuality || entry.Row.QualityCode is null)
            && (qualityCode is null || entry.Row.QualityCode == qualityCode)
            && (keyword.Length == 0 || entry.Row.ClientKey == keyword || (numeric && entry.Row.ClientId == clientId)
                || entry.Row.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || entry.Row.NameBase.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || (entry.Description?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)))
            .OrderBy(entry => entry.Row.ClientId is null).ThenBy(entry => entry.Row.ClientId)
            .ThenBy(entry => entry.Row.ClientKey, StringComparer.Ordinal).ThenBy(entry => entry.Row.Source, StringComparer.Ordinal)
            .ToArray();
        page = Math.Min(page, Math.Max(1, (int)Math.Ceiling(matches.Length / (double)pageSize)));
        return new(matches.Skip((page - 1) * pageSize).Take(pageSize).Select(entry => entry.Row).ToArray(),
            matches.Length, page, pageSize, categories, types, data.Sources, data.Sample) { Qualities = qualities };
    }

    public ItemBrowseDetail? GetDetail(string source, string clientKey)
    {
        if (!AllowedSources.Contains(source, StringComparer.Ordinal) || clientKey.Length is < 1 or > 100)
            throw new ArgumentException("Invalid item identity.");
        var matches = snapshot.Value.Entries.Where(entry => entry.Row.Source == source && entry.Row.ClientKey == clientKey).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length != 1) throw new InvalidDataException("Item source key is ambiguous.");
        var entry = matches[0];
        var translatedSource = source == "C_Item.ini" ? "T_Item_cn.ini" : "T_ItemMall_cn.ini";
        var related = new List<ItemBrowseResource>();
        void AddResource(string table, ClientResourceRow row)
        {
            if (related.Any(resource => resource.Source == table && resource.SourceRow == row.SourceRow)) return;
            var info = resources.GetSourceInfo(table) ?? throw new InvalidDataException("Missing item source identity.");
            var known = ClientSemanticFieldNames.Current.Where(field => field.Source == table && field.SourceSha256 == info.Sha256)
                .ToDictionary(field => field.SourceColumn, field => field.Name);
            ClientTableLayout? layout = ClientDatasetLoader.SupportedTables.ContainsKey(table) ? ClientRelationalSchema.Get(table) : null;
            var fields = row.Fields.Select((value, index) =>
            {
                var ordinal = index + 1;
                var semantic = known.GetValueOrDefault(ordinal) ?? layout?.KnownFields.GetValueOrDefault(index);
                return new ItemBrowseField(ordinal, semantic ?? (index == 0 ? "client_key" : $"field_{ordinal:000}"),
                    semantic is not null ? "confirmed" : index == 0 ? "source_key" : "unverified",
                    semantic is not null ? layout?.Evidence ?? "Hash-qualified source field mapping" : "Original source ordinal", value);
            }).ToArray();
            related.Add(new(table, row.SourceRow, row.ClientKey, info.Sha256, fields));
        }
        var itemRows = resources.GetByClientKey(source, clientKey);
        if (itemRows.Count != 1 || itemRows[0].Fields.Length != 69) throw new InvalidDataException("Item layout or key differs.");
        var f = itemRows[0].Fields;
        AddResource(source, itemRows[0]);
        foreach (var row in entry.Row.ClientId is { } translatedId ? resources.GetByClientId(translatedSource, translatedId)
                     : resources.GetByClientKey(translatedSource, clientKey)) AddResource(translatedSource, row);
        var fixedEffects = entry.Effects.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(id => id != "0")
            .Distinct(StringComparer.Ordinal).Select(id => ReadEffect(id, AddResource)).ToArray();
        return new(entry.Row, entry.Description, entry.Effects, entry.Durability, entry.ClassMask, related)
        {
            EquipmentPart = Number(f[9]), MaximumLevel = Number(f[14]), BodyTypeMask = SignedNumber(f[12]),
            StaticFlagsRaw = f[10], BaseAttributes = Attributes(f, 40), FixedEffects = fixedEffects,
            Combinations = ReadCombinations(f)
        };
    }

    private ItemBrowseEffect ReadEffect(string key, Action<string, ClientResourceRow>? addResource = null)
    {
        if (!uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
            return new(key, "未解析效果引用", null, "效果ID不是有效的客户端数值键。", []);
        var rows = resources.GetByClientId("C_Enchant.ini", id);
        var texts = resources.GetByClientId("T_Enchant_cn.ini", id);
        foreach (var row in rows) addResource?.Invoke("C_Enchant.ini", row);
        foreach (var row in texts) addResource?.Invoke("T_Enchant_cn.ini", row);
        var lookup = effects.Value?.Get(id);
        var definition = lookup?.Definition;
        var text = texts.Count == 1 && texts[0].Fields.Length == 6 ? texts[0].Fields : null;
        var issue = texts.Count > 1 ? "中文效果键重复，未任意选择说明。" : null;
        if (definition is null) issue = lookup?.Reason ?? "当前效果定义缺失。";
        return new(key, text?[1] ?? $"效果 {key}", text?[2], issue,
            definition?.Macros.Select(m => new ItemBrowseMacro(m.SourceSlot, m.Kind,
                definition.EventMacroSlots.Contains(m.SourceSlot), m.RawParameters)).ToArray() ?? []);
    }

    private ItemBrowseCombinations ReadCombinations(string[] f)
    {
        var group = Number(f[31]);
        ushort? groupId = group is >= 0 and <= ushort.MaxValue ? (ushort)group : f[31].Length == 0 ? (ushort)0 : null;
        var flagsParsed = ulong.TryParse(f[10].Length == 0 ? "0" : f[10], NumberStyles.None, CultureInfo.InvariantCulture, out var flags);
        bool? eligible = flagsParsed ? (flags & 256UL) != 0 : null;
        if (eligible != true) return new(groupId, eligible,
            eligible is false ? "模板未设置组合资格位；固定效果独立于组合四槽。" : "静态flags未解析，不能判定组合资格。", []);
        var type = Number(f[8]); var level = Number(f[13]);
        if (type is not (>= 1 and <= 27 or >= 37 and <= 39) || level is null or > byte.MaxValue || groupId is null)
            return new(groupId, eligible, "该类型或等级未纳入当前普通装备候选浏览范围。", []);
        if (resources.GetSourceInfo("C_ItemCombo.ini") is null)
            return new(groupId, eligible, "当前组合来源缺失。", []);
        try
        {
            var candidates = Enumerable.Range(0, 3).SelectMany(category => quality.GetCandidates((byte)type.Value,
                groupId.Value, (byte)level.Value, (byte)category).Select(candidate => (Category: (byte)category, candidate.ReferenceId))).ToArray();
            var result = new List<ItemBrowseCombo>();
            foreach (var (category, referenceId) in candidates)
            {
                var row = resources.GetByClientId("C_ItemCombo.ini", referenceId).Single();
                var fields = row.Fields;
                var translated = resources.GetByClientId("T_ItemCombo_cn.ini", referenceId);
                var name = translated.Count == 1 && translated[0].Fields[1].Length != 0 ? translated[0].Fields[1] : fields[2];
                result.Add(new(referenceId, name, category, fields[5], fields[6], fields[8], fields[7], fields[23], fields[22],
                    fields[20], Attributes(fields, 10), fields[21].Length == 0 || fields[21] == "0" ? null : ReadEffect(fields[21])));
            }
            return new(groupId, eligible, "按模板类型、需求等级与组别匹配；沿用现有V15候选筛选策略，非官服概率或实例已抽取结果。固定效果不占组合四槽。", result);
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        {
            return new(groupId, eligible, "组合资料缺口：" + error.Message, []);
        }
    }

    private static IReadOnlyList<ItemBrowseAttribute> Attributes(string[] fields, int offset)
    {
        string[] names = ["攻击 / 伤害", "暴击值", "速度", "HP", "防御", "闪躲"];
        return names.Select((name, i) => new ItemBrowseAttribute(name, fields[offset + i],
            fields[offset + i].Length == 0 ? 0 : SignedNumber(fields[offset + i]))).ToArray();
    }

    public static string QualityName(long? code) => code switch
    {
        0 => "白色", 1 => "品质1 · 颜色待确认", 2 => "绿色", 3 => "橙色", 4 => "蓝色", 5 => "紫色", 6 => "金色",
        null => "未解析品质", _ => $"品质{code} · 颜色未映射"
    };

    private Snapshot Load()
    {
        var entries = new List<Entry>();
        var sources = new List<ItemBrowseSource>();
        foreach (var source in AllowedSources)
        {
            var info = resources.GetSourceInfo(source);
            if (info?.ColumnCount != 69) throw new InvalidDataException("Missing or changed item source layout.");
            var textSource = source == "C_Item.ini" ? "T_Item_cn.ini" : "T_ItemMall_cn.ini";
            var translations = resources.GetAll(textSource).Where(row => row.ClientId.HasValue)
                .ToLookup(row => row.ClientId!.Value);
            var rows = resources.GetAll(source);
            foreach (var original in rows)
            {
                var f = original.Fields;
                var translationsForItem = original.ClientId is { } id ? translations[id].FirstOrDefault()?.Fields : null;
                var nameCn = translationsForItem?.ElementAtOrDefault(1);
                var display = string.IsNullOrEmpty(nameCn) ? f[7] : nameCn;
                var itemType = Number(f[8]);
                var category = Classify(itemType, display);
                var qualityRaw = f[17];
                var qualityCode = ClientItemQualityCatalog.TemplateQuality(qualityRaw);
                var row = new ItemBrowseRow(source, original.ClientKey, original.ClientId, display, f[7], nameCn,
                    itemType, Number(f[13]), Number(f[27]), category, CategoryNames.Single(value => value.Id == category).Name)
                {
                    QualityCode = qualityCode, QualityName = QualityName(qualityCode), QualityRaw = qualityRaw,
                    FixedEffectCount = f[22].Split(';', StringSplitOptions.RemoveEmptyEntries)
                        .Where(effect => effect != "0").Distinct(StringComparer.Ordinal).Count()
                };
                entries.Add(new(row, translationsForItem?.ElementAtOrDefault(2), f[22], Number(f[53]), Number(f[68])));
            }
            sources.Add(new(source, rows.Count, info.Sha256));
        }
        return new(entries.AsReadOnly(), sources.AsReadOnly(), "Data/" + resources.PackageIndexSha256[..12]);
    }

    private static string Classify(long? itemType, string name)
    {
        if (itemType is >= 7 and <= 27) return "weapons";
        if (itemType is >= 1 and <= 6 or >= 37 and <= 39) return "armor";
        if (itemType is null or > int.MaxValue) return "unclassified";
        // Reuse the existing local classification policy; these are GM browse groups, not official categories.
        var placement = ItemMallCategories.Place(new ItemDefinition(0, 1, 0, null, null, name) { ItemType = (int)itemType });
        return placement.Category switch
        {
            102 => "appearance",
            103 => "eidolon",
            104 => "enhancement",
            106 => "dye",
            107 => "packs",
            108 => "evolution",
            _ => itemType is 56 or 57 ? "supplies" : "unclassified"
        };
    }

    private static long? Number(string? raw) => uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    private static long? SignedNumber(string? raw) => long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;
}
