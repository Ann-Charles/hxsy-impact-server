using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace Impact.Server.Persistence.ClientData;

internal sealed class ClientResourceDirectory
{
    private sealed record Manifest(int FormatVersion, string GameSha256, string PackageIndexSha256,
        Source[] Sources, ClientMapSceneLink[] MapScenes, BinaryResource[] Collisions, BinaryResource[] Models,
        string CutscenesSha256, SupplementalAsset[]? SupplementalAssets = null);
    private sealed record Source(string Name, string Kind, string ResourceHash, string Sha256,
        string Encoding, bool Translation, string File, string? SceneKey);
    private sealed record BinaryResource(string Name, string ResourceHash, string Sha256, string File,
        string Container, string ContainerSha256, long Offset, int CompressedSize, int UncompressedSize,
        string IndexChecksumRaw, string IndexStampRaw);
    private sealed record SupplementalAsset(string Kind, string ResourceHash, string Sha256, string File,
        string? Container, string? ContainerSha256, long Offset, int CompressedSize, int UncompressedSize,
        string? IndexChecksumRaw, string? IndexStampRaw);

    private sealed class Table(ClientResourceTable layout, int sourceIndex)
    {
        internal ClientResourceTable Layout { get; } = layout;
        internal ClientResourceRow[] Rows { get; } = layout.Records.Select(record =>
        {
            var key = record.Fields[0];
            return new ClientResourceRow(((long)sourceIndex << 32) + record.SourceRow + 1, key,
                key.Length <= 10 && uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null,
                record.SourceRow, record.Fields, record.EntryKey, record.ValueRaw, record.RawText);
        }).ToArray();
    }

    private sealed class LoadedSource(ClientResourceSourceInfo info, Table[] tables)
    {
        internal ClientResourceSourceInfo Info { get; } = info;
        internal Table[] Tables { get; } = tables;
        internal readonly Lazy<ILookup<uint?, ClientResourceRow>> ById = new(() => tables.SelectMany(table => table.Rows).ToLookup(row => row.ClientId));
        internal readonly Lazy<ILookup<string, ClientResourceRow>> ByKey = new(() => tables.SelectMany(table => table.Rows).ToLookup(row => row.ClientKey));
    }

    private readonly string root;
    private readonly Manifest manifest;
    private readonly Dictionary<string, (Source Entry, Lazy<LoadedSource> Data)> sources;
    private readonly Dictionary<uint, string> mapScenes;
    private readonly Dictionary<string, BinaryResource> collisions;
    private readonly Dictionary<string, Lazy<ClientKfmResourceStore.Archive>> models;
    private readonly Dictionary<string, SupplementalAsset> supplementalAssets;
    private readonly Lazy<ILookup<uint, uint>> biologyMaps;
    private readonly Lazy<Dictionary<string, ClientCutsceneTiming>> cutscenes;
    private readonly Lazy<IReadOnlyDictionary<string, ClientPackageResource>> packageResources;
    private readonly Lazy<IReadOnlyList<ClientFortuneBagSnapshot>> fortunes;

    internal ClientResourceDirectory(string root, string game, string index)
    {
        this.root = Path.GetFullPath(root);
        var path = Path.Combine(this.root, "manifest.json");
        if (!File.Exists(path)) throw new FileNotFoundException("Runtime Data manifest is missing. Prepare the Data directory before starting the servers.", path);
        manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path)) ?? throw new InvalidDataException("Empty Data manifest.");
        if (manifest.FormatVersion != 1 || manifest.GameSha256 != game || manifest.PackageIndexSha256 != index)
            throw new InvalidDataException("Data directory client identity or format differs.");
        sources = manifest.Sources.Select((source, offset) => (source, data: new Lazy<LoadedSource>(() => Load(source, offset))))
            .ToDictionary(pair => pair.source.Name, pair => (pair.source, pair.data), StringComparer.Ordinal);
        mapScenes = manifest.MapScenes.ToDictionary(link => link.MapClientId, link => link.SceneKey);
        if (mapScenes.Count == 0 || mapScenes.Values.Any(scene => !sources.TryGetValue(scene + ".ini", out var entry)
            || entry.Entry.Kind != "scene" || entry.Entry.SceneKey != scene))
            throw new InvalidDataException("Data manifest has missing map scenes.");
        collisions = manifest.Collisions.ToDictionary(entry => entry.Name, StringComparer.OrdinalIgnoreCase);
        supplementalAssets = (manifest.SupplementalAssets ?? []).ToDictionary(asset => asset.ResourceHash, StringComparer.Ordinal);
        models = manifest.Models.Select((entry, offset) => (entry.Name, data: new Lazy<ClientKfmResourceStore.Archive>(() => ReadModel(entry, offset + 1))))
            .ToDictionary(pair => pair.Name, pair => pair.data, StringComparer.Ordinal);
        biologyMaps = new(BuildBiologyMaps);
        cutscenes = new(ReadCutscenes);
        packageResources = new(ReadPackageResources);
        fortunes = new(ReadFortuneSnapshots);
    }

    internal string? GetSceneForMap(uint mapId) => mapScenes.GetValueOrDefault(mapId);
    internal IEnumerable<uint> MapIds => mapScenes.Keys;
    internal IReadOnlyList<uint> GetMapsContainingBiology(uint id) => biologyMaps.Value[id].ToArray();
    internal ClientResourceSourceInfo? GetSourceInfo(string name) => Get(name)?.Info;
    internal IReadOnlyList<string> GetSourcesForSection(string section) => sources.Values
        .Where(source => source.Entry.Kind == "config" && source.Data.Value.Tables.Any(table => table.Layout.Section == section && table.Rows.Length > 0))
        .Select(source => source.Entry.Name).Order(StringComparer.Ordinal).ToArray();

    internal IReadOnlyList<ClientResourceRow> Read(string name, string? section, string? keyColumn, object? key,
        int? ordinal, bool numeric, char? prefix)
    {
        var source = Get(name);
        if (source is null) return [];
        var tables = source.Tables.Where(table => section is null || table.Layout.Section == section).ToArray();
        if (tables.Length == 0) return [];
        if (tables.Select(table => table.Layout.SqlTable).Distinct().Skip(1).Any())
            throw new InvalidOperationException("Select a section when querying a scene resource.");

        IEnumerable<ClientResourceRow> rows = tables.SelectMany(table => table.Rows);
        if (ordinal is { } column)
        {
            if (column < 1 || column > tables[0].Layout.Columns)
                throw new InvalidDataException($"resource/{name}/column{column}: current-field-mapping-unavailable");
            rows = rows.Where(row => row.Fields.Length >= column && Matches(row.Fields[column - 1], key, numeric, prefix));
        }
        else if (keyColumn == "client_id") rows = source.ById.Value[checked((uint)(long)key!)];
        else if (keyColumn == "client_key") rows = source.ByKey.Value[(string)key!];

        return rows.OrderBy(row => row.SourceRow).Select(row => row with { Fields = (string[])row.Fields.Clone() }).ToArray();
    }

    private static bool Matches(string value, object? key, bool numeric, char? prefix)
    {
        if (prefix is { } leading)
        {
            if (value.Length == 0 || value[0] != leading) return false;
            value = value[1..];
        }
        if (!numeric) return string.Equals(value, (string)key!, StringComparison.Ordinal);
        // Preserve the numeric-prefix comparison used by SQLite CAST for source ordinal lookups.
        var text = value.AsSpan().TrimStart();
        var end = text.Length > 0 && text[0] is '+' or '-' ? 1 : 0;
        while (end < text.Length && char.IsAsciiDigit(text[end])) end++;
        if (end == 0 || end == 1 && text[0] is '+' or '-') return (long)key! == 0;
        return long.TryParse(text[..end], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number == (long)key!;
    }

    internal IReadOnlyDictionary<string, ClientPackageResource> GetPackageResources() => packageResources.Value;
    internal IReadOnlyList<ClientFortuneBagSnapshot> GetFortuneSnapshots() => fortunes.Value;
    internal ClientCutsceneTiming? GetCutscene(string stem, string path)
    {
        if (cutscenes.Value.TryGetValue(path, out var qualified)) return qualified;
        var hash = ClientPackageResourceIndex.ResourceHash(path).ToString("x16");
        if (!supplementalAssets.TryGetValue(hash, out var supplemental) || supplemental.Kind != "cutscene") return null;
        var payload = ReadFile(supplemental.File, supplemental.Sha256);
        return ClientCutsceneTimingCatalog.ReadTiming(stem, hash, supplemental.Sha256, payload,
            manifest.GameSha256, manifest.PackageIndexSha256);
    }
    internal IEnumerable<ClientKfmResourceStore.Archive> GetModels(string? path = null) => path is null
        ? models.Values.Select(model => model.Value) : models.TryGetValue(path, out var model) ? [model.Value] : [];

    internal ClientCollisionArchive? GetCollision(string name)
    {
        if (!collisions.TryGetValue(name, out var entry))
        {
            var hash = ClientPackageResourceIndex.ResourceHash(ClientSceneCollisionResourceStore.VirtualPath(name)).ToString("x16");
            if (!supplementalAssets.TryGetValue(hash, out var extra) || extra.Kind != "collision"
                || extra.Container is null || extra.ContainerSha256 is null || extra.IndexChecksumRaw is null || extra.IndexStampRaw is null)
                return null;
            entry = new(name, hash, extra.Sha256, extra.File, extra.Container, extra.ContainerSha256,
                extra.Offset, extra.CompressedSize, extra.UncompressedSize, extra.IndexChecksumRaw, extra.IndexStampRaw);
        }
        return ClientSceneCollisionResourceStore.Validate(new(entry.Name, entry.ResourceHash, entry.Sha256,
            entry.Container, entry.ContainerSha256, entry.Offset, entry.CompressedSize, entry.IndexChecksumRaw,
            entry.IndexStampRaw, ReadFile(entry.File, entry.Sha256, entry.UncompressedSize)));
    }

    private LoadedSource? Get(string name) => sources.TryGetValue(name, out var entry) ? entry.Data.Value : null;

    private LoadedSource Load(Source entry, int index)
    {
        var bytes = ReadFile(entry.File, entry.Sha256);
        var encoding = ClientResourceDatasetLoader.ResolveExportEncoding(bytes, entry.Encoding);
        var layouts = ClientResourceDatasetLoader.Parse(entry.Name, entry.Kind, bytes, encoding, entry.Translation);
        var info = new ClientResourceSourceInfo(entry.Name, layouts[0].Version, layouts.Max(table => table.Columns), entry.Sha256, entry.ResourceHash);
        return new(info, layouts.Select(layout => new Table(layout, index)).ToArray());
    }

    private ILookup<uint, uint> BuildBiologyMaps()
    {
        var refs = new List<(uint Biology, uint Map)>();
        foreach (var group in mapScenes.GroupBy(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal))
        {
            var source = sources[group.Key + ".ini"];
            var data = source.Data.IsValueCreated ? source.Data.Value : Load(source.Entry, 0);
            var biology = data.Tables.SingleOrDefault(table => table.Layout.Section == "biology");
            if (biology is null) continue;
            foreach (var id in biology.Rows.Where(row => row.Fields.Length > ClientSceneCoreFieldEvidence.BiologyTemplateIndex)
                .Select(row => row.Fields[ClientSceneCoreFieldEvidence.BiologyTemplateIndex]).Distinct(StringComparer.Ordinal))
                if (uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var clientId))
                    foreach (var map in group) refs.Add((clientId, map));
        }
        return refs.Distinct().OrderBy(entry => entry.Map).ToLookup(entry => entry.Biology, entry => entry.Map);
    }

    private ClientKfmResourceStore.Archive ReadModel(BinaryResource entry, long id) => ClientKfmResourceStore.Validate(id,
        new(entry.Name, entry.ResourceHash, entry.Sha256, entry.Container, entry.ContainerSha256, entry.Offset,
            entry.CompressedSize, entry.UncompressedSize, entry.IndexChecksumRaw, entry.IndexStampRaw,
            ReadFile(entry.File, entry.Sha256, entry.UncompressedSize)));

    private Dictionary<string, ClientCutsceneTiming> ReadCutscenes()
    {
        var data = JsonSerializer.Deserialize<ClientCutsceneImportManifest>(ReadFile("cutscene/manifest.json", manifest.CutscenesSha256))
            ?? throw new InvalidDataException("Empty cutscene manifest.");
        if (data.GameSha256 != manifest.GameSha256 || data.PackageIndexSha256 != manifest.PackageIndexSha256)
            throw new InvalidDataException("Cutscene file identity differs.");
        return data.Resources.ToDictionary(resource => ClientCutsceneTimingCatalog.VirtualPath(resource.Stem),
            resource => ClientCutsceneTimingCatalog.Validate(resource, data.GameSha256, data.PackageIndexSha256), StringComparer.Ordinal);
    }

    private IReadOnlyList<ClientFortuneBagSnapshot> ReadFortuneSnapshots()
    {
        var path = Path.Combine(root, "db", "fortune-content.json");
        if (!File.Exists(path)) return [];
        var snapshots = JsonSerializer.Deserialize<ClientFortuneBagSnapshotInput[]>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("Empty fortune content file.");
        return snapshots.Select((input, index) =>
        {
            if (input.GameSha256 != manifest.GameSha256 || input.PackageIndexSha256 != manifest.PackageIndexSha256)
                throw new InvalidDataException("Fortune content identity differs.");
            return ClientFortuneBagResourceStore.Validate(index + 1, input).Snapshot;
        }).ToArray();
    }

    private IReadOnlyDictionary<string, ClientPackageResource> ReadPackageResources()
    {
        var bytes = ReadFile("packageindex", manifest.PackageIndexSha256);
        if (bytes.Length < 4 || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x20190503 || (bytes.Length - 4) % 24 != 0)
            throw new InvalidDataException("Data package index format differs.");
        var entries = new Dictionary<ulong, (uint Offset, uint Size)>();
        for (var i = 4; i < bytes.Length; i += 24)
        {
            var key = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(i));
            entries.Add(key, (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 8)) ^ (uint)key,
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i + 12)) ^ (uint)key));
        }
        return new[] { "C_Item.ini", "C_ItemMall.ini" }.SelectMany(name => Get(name)?.Tables ?? [])
            .SelectMany(table => table.Rows).Where(row => row.Fields.Length == 69)
            .Select(row => ClientPackageResourceIndex.ItemIconPath(row.Fields[1])).OfType<string>().Distinct(StringComparer.Ordinal)
            .ToDictionary(path => path, path =>
            {
                var hash = ClientPackageResourceIndex.ResourceHash(path);
                var present = entries.TryGetValue(hash, out var entry);
                return new ClientPackageResource(path, hash.ToString("x16"), present, present ? entry.Offset : null, present ? entry.Size : null);
            }, StringComparer.Ordinal);
    }

    private byte[] ReadFile(string relative, string sha256, int? size = null)
    {
        var path = Path.GetFullPath(relative, root);
        if (Path.IsPathRooted(relative) || !path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Data path escapes its directory: {relative}");
        var bytes = File.ReadAllBytes(path);
        if (size is { } expected && bytes.Length != expected || ClientDatasetLoader.Hash(bytes) != sha256)
            throw new InvalidDataException($"Data file hash or size differs: {relative}");
        return bytes;
    }
}
