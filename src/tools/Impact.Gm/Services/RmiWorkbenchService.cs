using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Impact.Gm.Services;

/// <summary>Read-only view of the registered current-client RMI inventory and explicit evidence.</summary>
internal sealed class RmiWorkbenchService
{
    private const string ProgressPath = "work/exports/18.0.1.58_21b311448cd9/rmi-progress-b22-20261009-v2/progress.json";
    private const string CatalogPath = "docs/protocols/rmi-semantics.18.0.1.58.json";
    private const string WorkbenchPath = "docs/protocols/rmi-workbench.18.0.1.58.json";
    private const string GameHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const int SourceMaximumBytes = 2 * 1024 * 1024;
    private const int SourcePreviewCharacters = 128 * 1024;
    private readonly string workspace;
    private readonly object gate = new();
    private Snapshot? snapshot;
    private FileStamp[]? snapshotStamps;
    private static readonly string[] InputPaths = [ProgressPath, CatalogPath, WorkbenchPath];
    private static readonly HashSet<string> Stages = new(StringComparer.Ordinal)
        { "connected", "parsedOnly", "rejectOnly", "codecOnly", "unimplemented", "unknown" };

    public RmiWorkbenchService(string workspace) => this.workspace = Path.GetFullPath(workspace);

    public object GetOverview() => Load().Overview;

    public object? GetDetail(string channel, int ordinal)
    {
        channel = NormalizeChannel(channel);
        if (ordinal < 0) throw new ArgumentException("RMI序号必须为非负整数。");
        return Load().Details.GetValueOrDefault($"{channel}:{ordinal}");
    }

    public object ReadSource(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("请指定资料或源码的相对路径。");
        var relative = ValidateRelativePath(path);
        var extension = Path.GetExtension(relative);
        var allowed = relative.StartsWith("docs/", StringComparison.Ordinal) &&
                (extension.Equals(".md", StringComparison.OrdinalIgnoreCase) || extension.Equals(".json", StringComparison.OrdinalIgnoreCase)) ||
            relative.StartsWith("src/", StringComparison.Ordinal) && extension.Equals(".cs", StringComparison.OrdinalIgnoreCase);
        if (!allowed) throw new ArgumentException("仅可读取docs下的Markdown/JSON和src下的C#源码。");
        var absolute = ResolveSafePath(relative);
        var info = new FileInfo(absolute);
        if (!info.Exists) throw new FileNotFoundException("未找到该资料或源码文件。");
        if (info.Length > SourceMaximumBytes) throw new ArgumentException("文件超过只读预览的2MiB上限。");
        using var stream = new FileStream(absolute, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length > SourceMaximumBytes) throw new ArgumentException("文件超过只读预览的2MiB上限。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        var characters = new char[SourcePreviewCharacters + 1];
        var count = reader.ReadBlock(characters, 0, characters.Length);
        var truncated = count > SourcePreviewCharacters;
        return new { path = relative, content = new string(characters, 0, Math.Min(count, SourcePreviewCharacters)), truncated };
    }

    private Snapshot Load()
    {
        lock (gate)
        {
            try
            {
                var stamps = InputPaths.Select(Stamp).ToArray();
                if (snapshot is not null && snapshotStamps is not null && stamps.SequenceEqual(snapshotStamps)) return snapshot;
                var next = BuildSnapshot(stamps);
                // A changed or missing input never falls back to a previously cached successful table.
                if (!stamps.SequenceEqual(InputPaths.Select(Stamp))) throw new InvalidDataException("RMI输入在读取期间发生变化，请重试。");
                snapshot = next;
                snapshotStamps = stamps;
                return next;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or ArgumentException)
            {
                throw new RmiWorkbenchUnavailableException("RMI资料不可用、样本身份不一致或输入不完整。" + error.Message, error);
            }
        }
    }

    private Snapshot BuildSnapshot(FileStamp[] stamps)
    {
        using var progressDocument = ReadJson(ProgressPath);
        using var catalogDocument = ReadJson(CatalogPath);
        using var workbenchDocument = ReadJson(WorkbenchPath);
        var progress = progressDocument.RootElement;
        var catalog = catalogDocument.RootElement;
        var workbench = workbenchDocument.RootElement;
        Require(Text(progress.GetProperty("identity"), "impactSha256") == GameHash, "进度快照Impact哈希不一致。");
        Require(Text(catalog, "gameSha256") == GameHash && Text(catalog, "version") == "18.0.1.58", "当前注解样本不一致。");
        Require(Text(workbench, "gameSha256") == GameHash && workbench.GetProperty("schemaVersion").GetInt32() == 1, "界面台账样本或schema不一致。");
        var current = Array(progress, "impact");
        Require(current.Length == 1140, "当前RMI登记项必须完整保留1140项。");
        var registry = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var wireKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in current)
        {
            var channel = NormalizeChannel(Text(row, "channel"));
            var ordinal = row.GetProperty("ordinal").GetInt32();
            var wireId = row.GetProperty("wire_id").GetInt32();
            Require(ordinal >= 0 && wireId is >= 0 and <= ushort.MaxValue, "无效RMI身份。");
            Require(Text(row, "direction") is "c2s" or "s2c", "RMI方向未明确。");
            Require(registry.TryAdd($"{channel}:{ordinal}", row) && wireKeys.Add($"{channel}:{wireId}"), "RMI登记主键或消息编号重复。");
        }
        foreach (var (channel, count) in new[] { ("Login", 9), ("World", 139), ("Zone", 992) })
            Require(Enumerable.Range(0, count).All(index => registry.ContainsKey($"{channel}:{index}")) &&
                registry.Keys.Count(id => id.StartsWith(channel + ":", StringComparison.Ordinal)) == count, $"{channel}登记序号不完整。");
        var annotations = Index(Array(catalog, "annotations"), registry, checkFactory: true);
        var classifications = Index(Array(workbench, "items"), registry, checkFactory: false);
        var modules = Array(workbench, "modules");
        var moduleLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var module in modules)
            Require(moduleLabels.TryAdd(Text(module, "id"), Text(module, "label")), "业务模块主键重复。");
        Require(moduleLabels.ContainsKey("unknown"), "缺少待确认业务模块。");
        var chains = Array(workbench, "chains").Select(item => item.Clone()).ToArray();
        var chainLookup = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
        var chainIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chain in chains)
        {
            Require(chainIds.Add(Text(chain, "id")) && moduleLabels.ContainsKey(Text(chain, "moduleId")), "链路主键或模块无效。");
            var chainMessages = Strings(chain, "messageIds").ToHashSet(StringComparer.Ordinal);
            foreach (var id in chainMessages)
            {
                Require(registry.ContainsKey(id), "链路引用了未知RMI身份。");
                if (!chainLookup.TryGetValue(id, out var links)) chainLookup[id] = links = [];
                links.Add(chain);
            }
            foreach (var step in Array(chain, "steps"))
                Require(Strings(step, "messageIds").All(id => registry.ContainsKey(id) && chainMessages.Contains(id)), "链路步骤引用了未知或未归属此链路的RMI身份。");
        }

        var items = new List<RmiWorkbenchItem>(1140);
        var details = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (id, row) in registry)
        {
            annotations.TryGetValue(id, out var annotation);
            classifications.TryGetValue(id, out var classification);
            var annotated = annotation.ValueKind == JsonValueKind.Object;
            var implementation = Object(annotation, "implementation");
            var clientValidation = Object(annotation, "clientValidation");
            var codec = Boolean(implementation, "codecImplemented");
            var handling = Text(implementation, "handling", "unknown");
            var stage = handling switch
            {
                "partial" => "connected",
                "parsedOnly" => "parsedOnly",
                "rejectOnly" => "rejectOnly",
                "unimplemented" when codec == true => "codecOnly",
                "unimplemented" => "unimplemented",
                _ => "unknown"
            };
            var overrideReason = Text(classification, "overrideReason");
            var stageOverride = Text(classification, "stageOverride");
            if (stageOverride.Length > 0)
            {
                Require(Stages.Contains(stageOverride) && overrideReason.Length > 0 && annotated, "状态补正缺少明确依据。");
                stage = stageOverride;
            }
            var moduleId = Text(classification, "moduleId", "unknown");
            Require(moduleLabels.ContainsKey(moduleId), "RMI分类引用了未知模块。");
            var name = Text(annotation, "analysisName");
            var direction = Text(row, "direction");
            var wireId = row.GetProperty("wire_id").GetInt32();
            var mappings = Array(row, "v15Mappings").Select(mapping => mapping.Clone()).ToArray();
            var v15Status = mappings.Any(mapping => Text(mapping, "mapping_status") == "confirmed_business") ? "confirmed" :
                mappings.Any(mapping => Text(mapping, "mapping_status") == "business_candidate") ? "candidate" :
                mappings.Any(mapping => Text(mapping, "mapping_status") == "sequence_candidate") ? "sequence" : "unknown";
            var links = chainLookup.GetValueOrDefault(id) ?? [];
            var evidence = Object(annotation, "evidence");
            var documents = Strings(evidence, "documents");
            var sourceFiles = Strings(evidence, "sourceFiles");
            if (stageOverride.Length > 0) documents = documents.Append(WorkbenchPath).Distinct().ToArray();
            if (NormalizeChannel(Text(row, "channel")) == "World" && row.GetProperty("wire_id").GetInt32() == 38752 && stageOverride == "connected")
                sourceFiles = sourceFiles.Append("src/server/Services/Impact.Game/Characters/CharacterSession.cs")
                    .Append("src/server/Services/Impact.Game/Composition/LocalServer.cs").Distinct().ToArray();
            var searchText = string.Join(" ", new[] { name, Text(classification, "displayName"), Text(implementation, "scope"),
                    moduleId, moduleLabels[moduleId], handling, overrideReason, Text(row, "factory_rva"), Text(row, "factory_va") }
                .Concat(documents).Concat(sourceFiles)
                .Concat(links.SelectMany(link => Array(link, "steps")).SelectMany(step =>
                    Array(step, "sourceFiles").Select(file => Text(file, "path")).Concat(Strings(step, "documents"))))
                .Concat(mappings.Select(mapping => Text(mapping, "v15_class"))));
            var item = new RmiWorkbenchItem(id, NormalizeChannel(Text(row, "channel")), row.GetProperty("ordinal").GetInt32(), wireId,
                direction, name, Text(classification, "displayName", name.Length > 0 ? name : $"{(direction == "c2s" ? "C" : "S")}{wireId} · 待确认"),
                moduleId, moduleLabels[moduleId], Text(classification, "classificationBasis", "unknown"), stage == "connected", stage,
                StageLabel(stage), annotated, codec, Text(annotation, "wireStatus", "unknown"), Text(annotation, "semanticStatus", "unknown"),
                Text(clientValidation, "status", "unknown"), v15Status, links.Select(link => Text(link, "id")).Distinct().ToArray(),
                Text(row, "factory_rva"), Text(row, "factory_va"), Text(annotation, "layout"), handling,
                stageOverride.Length > 0 ? WorkbenchPath : CatalogPath, overrideReason, searchText);
            items.Add(item);
            details[id] = new
            {
                item,
                implementationScope = stageOverride.Length > 0 ? overrideReason : Text(implementation, "scope"),
                annotationImplementationScope = Text(implementation, "scope"),
                clientValidationScope = Text(clientValidation, "scope"),
                fields = Array(annotation, "fields").Select(field => field.Clone()).ToArray(),
                localPolicies = Strings(implementation, "localPolicies"),
                v15Mappings = mappings,
                evidence = new { documents, sourceFiles, addresses = Strings(evidence, "addresses") },
                chains = links.ToArray(),
                overrideReason,
                chainSource = WorkbenchPath
            };
        }
        var connected = items.Count(item => item.Connected);
        var inputs = InputPaths.Select((path, index) => new
        {
            label = index switch { 0 => "完整登记与V15对应快照", 1 => "当前客户端语义注解", _ => "业务分类与链路台账" },
            path,
            sha256 = Hash(path),
            lastModifiedUtc = stamps[index].LastWriteUtc
        }).ToArray();
        var summary = new
        {
            total = items.Count,
            connected,
            connectedPercent = Math.Round(100.0 * connected / items.Count, 4),
            annotated = items.Count(item => item.Annotated),
            codecImplemented = items.Count(item => item.CodecImplemented == true),
            clientValidatedSubset = items.Count(item => item.ClientValidation == "confirmedSubset"),
            c2s = items.Count(item => item.Direction == "c2s"),
            s2c = items.Count(item => item.Direction == "s2c"),
            connectedC2s = items.Count(item => item.Connected && item.Direction == "c2s"),
            connectedS2c = items.Count(item => item.Connected && item.Direction == "s2c"),
            chainCount = chains.Length,
            gameVersion = "18.0.1.58",
            gameSha256 = GameHash,
            v15Sha256 = Text(progress.GetProperty("identity"), "v15Sha256"),
            inputs,
            classificationNotice = Text(workbench, "classificationNotice", "业务分类按当前注解人工复核；未注解项保持待确认。V15顺序候选不作为当前功能定名或移植完成证据。"),
            snapshotNotice = "此页是本地资料与实现证据台账。已接入仅指已具备业务子集或实际下发路径；不代表完整功能、全量移植或实机验收。",
            stageCounts = items.GroupBy(item => item.Stage).ToDictionary(group => group.Key, group => group.Count()),
            byChannel = items.GroupBy(item => item.Channel).Select(group => new
            {
                channel = group.Key,
                total = group.Count(),
                connected = group.Count(item => item.Connected),
                connectedC2s = group.Count(item => item.Connected && item.Direction == "c2s"),
                connectedS2c = group.Count(item => item.Connected && item.Direction == "s2c")
            }).ToArray()
        };
        var moduleOverview = modules.Select(module => new
        {
            id = Text(module, "id"),
            label = Text(module, "label"),
            description = Text(module, "description"),
            total = items.Count(item => item.ModuleId == Text(module, "id")),
            connected = items.Count(item => item.ModuleId == Text(module, "id") && item.Connected)
        }).ToArray();
        return new Snapshot(new { summary, modules = moduleOverview, items = items.ToArray(), chains }, details);
    }

    private Dictionary<string, JsonElement> Index(JsonElement[] elements, Dictionary<string, JsonElement> registry, bool checkFactory)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            var id = $"{NormalizeChannel(Text(element, "channel"))}:{element.GetProperty("ordinal").GetInt32()}";
            Require(result.TryAdd(id, element) && registry.ContainsKey(id), "重复或未登记的注解/分类身份。");
            var row = registry[id];
            Require(element.GetProperty("wireId").GetInt32() == row.GetProperty("wire_id").GetInt32(), "注解/分类消息编号与完整登记不一致。");
            if (checkFactory)
                Require(Text(element, "direction") == Text(row, "direction") &&
                    Hex(Text(element, "factoryRva")) == Hex(Text(row, "factory_rva")), "注解工厂或方向与完整登记不一致。");
        }
        return result;
    }

    private JsonDocument ReadJson(string relative)
    {
        var path = ResolveSafePath(relative);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Require(stream.Length <= 32 * 1024 * 1024, "RMI输入超过32MiB限制。");
        return JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 64 });
    }

    private FileStamp Stamp(string relative)
    {
        var info = new FileInfo(ResolveSafePath(relative));
        if (!info.Exists) throw new FileNotFoundException($"缺少RMI输入：{relative}");
        return new FileStamp(info.Length, info.LastWriteTimeUtc);
    }

    private string Hash(string relative)
    {
        using var stream = new FileStream(ResolveSafePath(relative), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private string ResolveSafePath(string relative)
    {
        relative = ValidateRelativePath(relative);
        var absolute = Path.GetFullPath(Path.Combine(workspace, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!absolute.StartsWith(workspace.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("文件路径必须位于当前工作区。");
        var cursor = workspace;
        if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("不允许读取符号链接或重解析点。");
        foreach (var part in relative.Split('/'))
        {
            cursor = Path.Combine(cursor, part);
            if ((File.Exists(cursor) || Directory.Exists(cursor)) && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("不允许读取符号链接或重解析点。");
        }
        return absolute;
    }

    private static string ValidateRelativePath(string path)
    {
        if (Path.IsPathRooted(path) || path.Contains(':') || path.Contains('\0')) throw new ArgumentException("不允许使用绝对路径。");
        var normalized = path.Replace('\\', '/');
        if (normalized.Split('/').Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.')))
            throw new ArgumentException("不允许路径遍历或无效路径片段。");
        return normalized;
    }

    private static string NormalizeChannel(string channel) => channel.ToLowerInvariant() switch
    {
        "login" => "Login",
        "world" => "World",
        "zone" => "Zone",
        _ => throw new ArgumentException("RMI通道必须是Login、World或Zone。")
    };
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    private static ulong Hex(string value) => ulong.Parse(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    private static string Text(JsonElement parent, string property, string fallback = "") => parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : fallback;
    private static bool? Boolean(JsonElement parent, string property) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) ?
        value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
    private static JsonElement Object(JsonElement parent, string property) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.Object ? value : default;
    private static JsonElement[] Array(JsonElement parent, string property) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [];
    private static string[] Strings(JsonElement parent, string property) => Array(parent, property).Select(item => item.GetString() ?? "").Where(value => value.Length > 0).ToArray();
    private static string StageLabel(string stage) => stage switch
    {
        "connected" => "业务子集已接入",
        "parsedOnly" => "仅解析/记录",
        "rejectOnly" => "仅拒绝",
        "codecOnly" => "仅编码器",
        "unimplemented" => "未接入",
        _ => "待确认"
    };

    private sealed record FileStamp(long Length, DateTime LastWriteUtc);
    private sealed record Snapshot(object Overview, Dictionary<string, object> Details);
}

internal sealed record RmiWorkbenchItem(string Id, string Channel, int Ordinal, int WireId, string Direction, string Name,
    string DisplayName, string ModuleId, string ModuleLabel, string ClassificationBasis, bool Connected, string Stage,
    string StageLabel, bool Annotated, bool? CodecImplemented, string WireStatus, string SemanticStatus, string ClientValidation,
    string V15Status, string[] ChainIds, string FactoryRva, string FactoryVa, string Layout, string DeclaredHandling, string StageSource,
    string OverrideReason, string SearchText);

internal sealed class RmiWorkbenchUnavailableException(string message, Exception innerException) : Exception(message, innerException)
{
}
