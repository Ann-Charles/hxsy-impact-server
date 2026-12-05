using System.Globalization;
using System.Text.RegularExpressions;

namespace Impact.Server.Persistence.ClientData;

public sealed record PresentationReference(string Source, string Section, string ClientKey, int? SourceRow,
    string SourceSha256, IReadOnlyList<string> Fields, int? ByteOffset = null);
public sealed record PresentationBrowseEntry(string Key, string Resource, int? Id, string? Model,
    int? SequenceId, bool Playable, int ReferenceCount, IReadOnlyList<PresentationReference> References);
public sealed record PresentationModel(string Path, int Count, string Sha256);
public sealed record PresentationBrowsePage(string Kind, int Page, int PageSize, int Total, int Pages,
    IReadOnlyList<PresentationBrowseEntry> Items, IReadOnlyList<PresentationModel> Models, string Coverage);

// Browse original canonical references without assigning meaning to unverified INI columns.
// sNNNNN -> native actor-effect ID is established by the current S18972 bridge.
public sealed class ClientPresentationBrowseCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ClientDefinitionCache<int, PresentationBrowseEntry?> dynamicEffects = new();
    private readonly Lazy<IReadOnlyList<PresentationBrowseEntry>> effects;
    private readonly Lazy<IReadOnlyList<PresentationBrowseEntry>> sounds;
    private readonly Lazy<IReadOnlyList<PresentationBrowseEntry>> actions;
    private readonly Lazy<IReadOnlyList<PresentationModel>> models;
    private static readonly Regex EffectStem = new("^s([0-9]{5,10})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SceneSoundReference = new("^(scene|bgm)[a-z0-9_-]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public ClientPresentationBrowseCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        effects = new(() => ReadReferences(resources, "effect.ini", "Table", false));
        sounds = new(() => new[] { "environment_sound", "background_music", "scene_music" }
            .SelectMany(section => resources.GetSourcesForSection(section)
                .SelectMany(source => ReadReferences(resources, source, section, true)))
            .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(Merge).OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).ToArray());
        var modelInputs = new Lazy<IReadOnlyList<ClientModelActionEntry>>(() => resources.GetModelActions()
            .Where(item => item.Source.VirtualPath is "char/g.kfm" or "char/b.kfm" or "char/l.kfm" or "char/s.kfm").ToArray());
        models = new(() => modelInputs.Value.Select(item => new PresentationModel(item.Source.VirtualPath,
            item.Lookup.Definition?.Actions.Count ?? 0, item.Source.Sha256)).ToArray());
        actions = new(() => modelInputs.Value.SelectMany(item => (item.Lookup.Definition?.Actions
            ?? throw new InvalidDataException($"动作资料不可用：{item.Source.VirtualPath}: {item.Lookup.Detail}"))
            .Select(action => new PresentationBrowseEntry(action.ActionId.ToString(CultureInfo.InvariantCulture),
                action.KfPath, action.ActionId, item.Source.VirtualPath, action.SequenceId,
                action.ActionId is > 0 and <= 0x7FFFFF, 1,
                [new(item.Source.VirtualPath, "KFM actions", action.ActionId.ToString(CultureInfo.InvariantCulture),
                    null, item.Source.Sha256, [], action.SourceByteOffset)]))).ToArray());
    }

    public PresentationBrowsePage Search(string kind, string keyword = "", string model = "char/g.kfm", int page = 1, int pageSize = 25)
    {
        if (keyword.Length > 100 || page < 1 || pageSize is < 1 or > 100) throw new ArgumentException("分页或关键词无效。");
        var entries = kind switch { "effect" => effects.Value, "sound" => sounds.Value, "action" => actions.Value,
            _ => throw new ArgumentException("未知资源类型。") };
        if (kind == "action" && !models.Value.Any(item => item.Path == model)) throw new ArgumentException("未知角色模型。");
        var query = entries.Where(item => kind != "action" || item.Model == model);
        keyword = keyword.Trim();
        if (keyword.Length != 0) query = query.Where(item => item.Key.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || item.Resource.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || item.References.Any(reference => reference.Source.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || reference.Fields.Any(field => field.Contains(keyword, StringComparison.OrdinalIgnoreCase))));
        var matches = query.OrderBy(item => item.Id ?? int.MaxValue).ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var pages = Math.Max(1, (matches.Length + pageSize - 1) / pageSize);
        if (page > pages) throw new ArgumentException("页码超出范围。");
        return new(kind, page, pageSize, matches.Length, pages, matches.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), models.Value,
            kind switch
            {
                "effect" => "当前 effect.ini 中的 s数字 原始引用；仅名称与原生 s%05d 格式完全一致时还原可发送ID，额外前导零等未映射引用仅可查看。原字段不推定未知列语义；实际表现需游戏内验证。",
                "sound" => "已入库场景声音及音乐段中的 scene*/bgm* 原始引用，按资源名合并；这是引用目录，未覆盖完整声音包，未确认的音乐目录可能不支持此声音消息。其他声音可手动输入资源名测试。",
                _ => "当前四种角色 KFM 的原始动作登记；同一ID在不同模型下可能对应不同动作。文件名与序列号用于定位，动作含义需游戏内确认。"
            });
    }

    // Exact native s%05d lookup over the same canonical references as browsing.
    // Do not treat DB row IDs, DBn keys or extra leading zeros as native FX IDs.
    public PresentationBrowseEntry? GetActorEffect(int id) => id > 0
        ? effects.Value.SingleOrDefault(item => item.Playable && item.Id == id) : null;

    // Native execution visuals use E<id>, a distinct namespace from actor s FX.
    // Resolve the exact original dynEffect row and its actor-effect reference;
    // the database DBnn row key never supplies the wire/resource ID.
    public PresentationBrowseEntry? GetDynamicEffect(int id) => id is > 0 and <= 0xFFFFFF
        ? dynamicEffects.Get(id, number =>
        {
            var source = resources.GetSourceInfo("dynEffect.ini");
            if (source is not { ColumnCount: 4 }) return null;
            var name = "E" + number.ToString(CultureInfo.InvariantCulture);
            var rows = resources.GetBySourceColumn(source.Name, "Table", 2, name);
            if (rows.Count != 1 || rows[0].Fields.Length != 4 || rows[0].Fields[1] != name) return null;
            var row = rows[0];
            var actor = row.Fields[3];
            if (actor.Length < 2 || actor[0] is not ('s' or 'S')
                || !int.TryParse(actor.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var actorId)
                || GetActorEffect(actorId) is null) return null;
            var sound = row.Fields[2];
            if (sound is not ("" or "NULL") && !sound.Equals(name.ToLowerInvariant() + ".ogg", StringComparison.Ordinal)) return null;
            return new(name, actor, number, null, null, true, 1,
                [new(source.Name, "Table", row.ClientKey, row.SourceRow, source.Sha256, row.Fields)]);
        }) : null;

    private static IReadOnlyList<PresentationBrowseEntry> ReadReferences(ClientResourceCatalog resources, string source, string section, bool sound)
    {
        var info = resources.GetSourceInfo(source) ?? throw new InvalidDataException($"缺少资料来源：{source}");
        return resources.GetSection(source, section).SelectMany(row => row.Fields
            .Where(value => sound ? value.Length <= 64 && SceneSoundReference.IsMatch(value) : EffectStem.IsMatch(value))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(stem =>
            {
                int? id = !sound && int.TryParse(EffectStem.Match(stem).Groups[1].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out var number) && stem.Equals("s" + number.ToString("D5", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                    ? number : null;
                var reference = new PresentationReference(source, section, row.ClientKey, row.SourceRow, info.Sha256, row.Fields);
                return new PresentationBrowseEntry(stem, sound ? stem + ".ogg" : row.Fields.FirstOrDefault(value => value.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) ?? stem, id, null, null,
                    sound || id > 0, 1, [reference]);
            })).GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(Merge).ToArray();
    }

    private static PresentationBrowseEntry Merge(IGrouping<string, PresentationBrowseEntry> group)
    {
        var first = group.First();
        var references = group.SelectMany(item => item.References).ToArray();
        // Bound HTTP detail size; count still reports all canonical occurrences.
        return first with { ReferenceCount = group.Sum(item => item.ReferenceCount), References = references.Take(20).ToArray() };
    }
}
