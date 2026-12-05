using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientResourceRecord(int SourceRow, string[] Fields, string? EntryKey = null,
    string? ValueRaw = null, string? RawText = null);
public sealed record ClientResourceTable(string SqlTable, string Section, string Version, int Columns,
    IReadOnlyList<ClientResourceRecord> Records, string[]? TranslationLayout = null);
public sealed record ClientResourceSource(string Name, string Kind, string? VirtualPath, string ResourceHash,
    string Sha256, string Encoding, string? SceneKey, byte[] Payload, IReadOnlyList<ClientResourceTable> Tables);
public sealed record ClientMapSceneLink(uint MapClientId, string SceneKey);
public sealed record ClientResourceDataset(string Sample, string GameSha256, string PackageIndexSha256,
    string SourceSummaryJson, IReadOnlyList<ClientResourceSource> Sources, IReadOnlyList<ClientMapSceneLink> MapScenes);

public static class ClientResourceDatasetLoader
{
    public static ClientResourceDataset Load(string exportDirectory, string sampleDirectory)
    {
        var summary = File.ReadAllText(Path.Combine(exportDirectory, "summary.json"));
        using var document = JsonDocument.Parse(summary);
        var root = document.RootElement;
        if (root.GetProperty("format_version").GetInt32() != 3)
            throw new InvalidDataException("Full reference imports require export format 3.");
        var sample = root.GetProperty("sample").GetString()!;
        if (sample != Path.GetFileName(Path.GetFullPath(sampleDirectory).TrimEnd(Path.DirectorySeparatorChar)))
            throw new InvalidDataException("Export and snapshot identities differ.");
        var game = root.GetProperty("game_sha256").GetString()!;
        var index = root.GetProperty("packageindex_sha256").GetString()!;
        CheckFile(Path.Combine(sampleDirectory, "game.bin"), game);
        CheckFile(Path.Combine(sampleDirectory, "packageindex"), index);
        var manifestPath = Path.Combine(sampleDirectory, "manifest.json");
        CheckFile(manifestPath, root.GetProperty("manifest_sha256").GetString()!);
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var files = manifest.RootElement.GetProperty("files").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("path").GetString()!, entry => entry.GetProperty("sha256").GetString()!);
        if (files.GetValueOrDefault("game.bin") != game || files.GetValueOrDefault("packageindex") != index)
            throw new InvalidDataException("Snapshot manifest does not identify the expected client.");
        var checkedContainers = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var sources = new List<ClientResourceSource>();
        foreach (var entry in root.GetProperty("sources").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var hash = entry.GetProperty("resource_hash").GetString()!;
            if (!names.Add(name) || !hashes.Add(hash) || !Regex.IsMatch(hash, "^[0-9a-f]{16}$"))
                throw new InvalidDataException("Duplicate source or invalid resource hash.");
            var container = entry.GetProperty("container").GetString()!;
            var containerHash = entry.GetProperty("container_sha256").GetString()!;
            if (files.GetValueOrDefault(container) != containerHash)
                throw new InvalidDataException("Container differs from snapshot manifest.");
            if (checkedContainers.Add(container)) CheckFile(Inside(sampleDirectory, container), containerHash);
            var payload = File.ReadAllBytes(Inside(exportDirectory, entry.GetProperty("file").GetString()!));
            var sha = entry.GetProperty("sha256").GetString()!;
            if (payload.Length != entry.GetProperty("uncompressed_size").GetInt32() || ClientDatasetLoader.Hash(payload) != sha)
                throw new InvalidDataException($"Exported resource differs: {name}");
            var kind = entry.GetProperty("kind").GetString()!;
            if (kind is not ("data" or "config" or "scene")) throw new InvalidDataException("Unknown resource kind.");
            var codec = ResolveExportEncoding(payload, entry.GetProperty("encoding").GetString()!);
            var tables = Parse(name, kind, payload, codec, entry.GetProperty("translation").GetBoolean());
            sources.Add(new ClientResourceSource(name, kind, entry.GetProperty("virtual_path").GetString(), hash,
                sha, codec, entry.TryGetProperty("scene_key", out var scene) ? scene.GetString() : null, payload, tables));
        }
        var links = root.GetProperty("map_scene_links").EnumerateArray().Select(entry => new ClientMapSceneLink(
            entry.GetProperty("map_client_id").GetUInt32(), entry.GetProperty("scene_key").GetString()!)).ToArray();
        if (links.Select(link => link.MapClientId).Distinct().Count() != links.Length ||
            links.Any(link => sources.All(source => source.SceneKey != link.SceneKey)))
            throw new InvalidDataException("Map/scene associations are duplicated or missing their resources.");
        return new ClientResourceDataset(sample, game, index, summary, sources, links);
    }

    public static string ResolveExportEncoding(byte[] payload, string declared)
    {
        if (declared != "latin-1") return declared;
        // Legacy exports tested Python Big5 rather than Windows CP950 and
        // mislabeled entire resources when they contained CP950 extensions.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        foreach (var (name, decoder) in new (string, Encoding)[]
        {
            ("utf-8-sig", new UTF8Encoding(false, true)),
            ("big5", Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback))
        })
        {
            try { _ = decoder.GetString(payload); return name; }
            catch (DecoderFallbackException) { }
        }
        return declared;
    }

    public static IReadOnlyList<ClientResourceTable> Parse(string name, string kind, byte[] payload,
        string encoding = "utf-8-sig", bool translation = false)
        => ParseCore(name, kind, payload, encoding, translation, null);

    // Keep server reference layouts out of the canonical client table namespace.
    public static ClientResourceTable ParseServerReferenceTable(string name, byte[] payload, string encoding)
    {
        var tableName = "server_reference_" + ClientResourceNaming.Identifier(Path.GetFileNameWithoutExtension(name));
        return ParseCore(name, "data", payload, encoding, false, tableName).Single();
    }

    private static IReadOnlyList<ClientResourceTable> ParseCore(string name, string kind, byte[] payload,
        string encoding, bool translation, string? tableName)
    {
        Encoding decoder;
        if (encoding == "utf-8-sig") decoder = new UTF8Encoding(false, true);
        else if (encoding == "big5")
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            decoder = Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        }
        else if (encoding == "latin-1") decoder = Encoding.Latin1;
        else throw new InvalidDataException("Unsupported source encoding.");
        var text = decoder.GetString(payload).TrimStart('\uFEFF');
        var header = Regex.Match(text, @"^\|?(V[^|,\r\n]+)\|([0-9]+)\|");
        if (kind == "data" && header.Success)
        {
            var tokens = text.TrimStart('|').Split('|');
            var width = int.Parse(tokens[1], CultureInfo.InvariantCulture);
            if (width is < 1 or > 1800 || !string.IsNullOrWhiteSpace(tokens[^1]) || (tokens.Length - 3) % width != 0)
                throw new InvalidDataException($"Incomplete fixed-column resource: {name}");
            var first = 2;
            string[]? layout = null;
            if (translation)
            {
                if (tokens.Length < width + 3) throw new InvalidDataException("Missing translation layout.");
                layout = tokens.AsSpan(first, width).ToArray();
                layout[0] = layout[0].Trim('\r', '\n');
                if (layout[0] != "1" || layout.Any(value => !uint.TryParse(value, out _)))
                    throw new InvalidDataException("Invalid translation layout.");
                first += width;
            }
            var rows = new List<ClientResourceRecord>();
            for (var position = first; position < tokens.Length - 1; position += width)
            {
                var fields = tokens.AsSpan(position, width).ToArray();
                fields[0] = fields[0].Trim('\r', '\n');
                rows.Add(new ClientResourceRecord(rows.Count, fields));
            }
            return [new ClientResourceTable(tableName ?? ClientResourceNaming.Table(name, kind), "", tokens[0], width, rows, layout)];
        }
        var comma = Regex.Match(text, @"^(V[^,\r\n]+),([0-9]+),");
        if (kind == "data" && comma.Success)
        {
            var width = int.Parse(comma.Groups[2].Value, CultureInfo.InvariantCulture);
            if (width is < 1 or > 1800) throw new InvalidDataException("Invalid comma table width.");
            var rows = new List<ClientResourceRecord>();
            var lines = text.Split('\n');
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                var fields = line.Split(',');
                if (fields.Length == width + 1 && fields[^1] == "") fields = fields[..^1];
                if (fields.Length != width) throw new InvalidDataException($"Comma row width differs in {name}:{i + 1}");
                rows.Add(new ClientResourceRecord(rows.Count, fields, RawText: line));
            }
            return [new ClientResourceTable(tableName ?? ClientResourceNaming.Table(name, kind), "", comma.Groups[1].Value, width, rows)];
        }
        if (kind == "data") throw new InvalidDataException($"Unsupported data resource format: {name}");
        var sections = new Dictionary<string, List<ClientResourceRecord>>(StringComparer.Ordinal);
        var current = "preamble";
        var sourceLines = text.Split('\n');
        for (var i = 0; i < sourceLines.Length; i++)
        {
            var line = sourceLines[i].TrimEnd('\r');
            var section = Regex.Match(line, @"^\[([^\]]+)\](?:,)?\s*$");
            if (section.Success)
            {
                current = section.Groups[1].Value;
                sections.TryAdd(current, []);
                continue;
            }
            if (string.IsNullOrWhiteSpace(line)) continue;
            sections.TryAdd(current, []);
            string? key = null, value = null;
            string[] fields;
            var equals = line.IndexOf('=');
            if (kind == "config" && equals >= 0)
            {
                key = line[..equals];
                value = line[(equals + 1)..];
                fields = [key, .. value.Split(',')];
            }
            else
            {
                fields = line.Split(',');
                if (fields.Length > 1 && fields[^1] == "") fields = fields[..^1];
            }
            sections[current].Add(new ClientResourceRecord(i, fields, key, value, line));
        }
        if (sections.Count == 0) sections.Add(current, []);
        if (kind == "config")
        {
            var all = sections.SelectMany(section => section.Value).OrderBy(row => row.SourceRow).ToArray();
            // Keep the exact source section on each row through separate layouts, sharing the resource's SQL table.
            var width = Math.Max(1, all.Length == 0 ? 0 : all.Max(row => row.Fields.Length));
            return sections.Select(section => new ClientResourceTable(ClientResourceNaming.Table(name, kind),
                section.Key, "ini", width, section.Value)).ToArray();
        }
        return sections.Select(section => new ClientResourceTable("scene_" + ClientResourceNaming.Identifier(section.Key),
            section.Key, "scene", Math.Max(1, section.Value.Count == 0 ? 0 : section.Value.Max(row => row.Fields.Length)), section.Value)).ToArray();
    }

    private static string Inside(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (Path.IsPathRooted(relative) || !full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Resource path escapes its snapshot/export.");
        return full;
    }

    private static void CheckFile(string path, string sha)
    {
        using var stream = File.OpenRead(path);
        if (!string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)), sha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Snapshot hash differs: {path}");
    }
}

public static class ClientResourceNaming
{
    public static string DatabaseFile(string version, string? packageIndexSha256 = null)
    {
        if (!Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.Revision < 0)
            throw new ArgumentException("Use the four-part client version.");
        if (packageIndexSha256 is not null && !Regex.IsMatch(packageIndexSha256, "^[0-9a-f]{64}$"))
            throw new ArgumentException("Use the complete lowercase package-index SHA-256.");
        var revision = packageIndexSha256 is null ? "" : "_idx_" + packageIndexSha256[..12];
        return $"impact_client_{parsed.Major}_{parsed.Minor}_{parsed.Build}_{parsed.Revision}{revision}.db";
    }

    public static string Table(string source, string kind)
    {
        if (source.StartsWith("resource_", StringComparison.Ordinal)) return "data_unresolved_" + source[9..];
        var stem = Path.GetFileNameWithoutExtension(source);
        if (kind == "config") return "config_" + Identifier(stem);
        if (stem.StartsWith("C_", StringComparison.Ordinal)) return "data_" + Identifier(stem[2..]);
        if (stem.StartsWith("T_", StringComparison.Ordinal)) return "text_" + Identifier(stem[2..]);
        throw new InvalidDataException("Unknown data filename convention.");
    }

    public static string Identifier(string value)
    {
        var snake = Regex.Replace(value, "([A-Z]+)([A-Z][a-z])", "$1_$2");
        snake = Regex.Replace(snake, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
        if (!Regex.IsMatch(snake, "^[a-z0-9_]+$"))
            return "section_" + ClientDatasetLoader.Hash(Encoding.UTF8.GetBytes(value))[..16];
        return snake;
    }
}
