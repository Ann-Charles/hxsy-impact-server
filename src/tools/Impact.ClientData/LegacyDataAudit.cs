using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Persistence.ClientData;

namespace Impact.ClientData;

internal sealed record LegacyDataReport(string DataDirectory, string GameSha256, string PackageIndexSha256,
    IReadOnlyList<LegacyDataFile> Files);

internal sealed record LegacyDataFile(string Path, long Bytes, string Sha256,
    string? CurrentName, string? CurrentSha256, string Match,
    string? Encoding = null, string? Version = null, int? Columns = null,
    string? CurrentVersion = null, int? CurrentColumns = null,
    IReadOnlyDictionary<string, int>? RowsBySection = null, string? ParseError = null);

internal static class LegacyDataAudit
{
    private sealed record SupplementalManifest(SupplementalFile[]? SupplementalAssets);
    private sealed record SupplementalFile(string Kind, string ResourceHash, string Sha256);
    private static readonly Regex TableHeader = new(@"^\|?V[^|,\r\n]+(?:\||,)[0-9]+(?:\||,)", RegexOptions.CultureInvariant);

    internal static LegacyDataReport Create(string dataDirectory, string currentDirectory, ClientResourceCatalog current)
    {
        var root = Path.GetFullPath(dataDirectory);
        var manifest = JsonSerializer.Deserialize<SupplementalManifest>(File.ReadAllBytes(Path.Combine(currentDirectory, "manifest.json")))
            ?? throw new InvalidDataException("Current Data manifest is empty.");
        var supplemental = (manifest.SupplementalAssets ?? []).ToDictionary(file => file.ResourceHash, StringComparer.Ordinal);
        var files = new List<LegacyDataFile>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { "db", "scene", "NodeMap" })
        {
            var directory = new DirectoryInfo(Path.Combine(root, folder));
            if (!directory.Exists)
                throw new DirectoryNotFoundException($"Legacy data folder is missing: {directory.FullName}");
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Legacy data folder is a link: {directory.FullName}");
            foreach (var file in directory.EnumerateFiles().OrderBy(file => file.Name, StringComparer.Ordinal))
            {
                var extension = file.Extension.ToLowerInvariant();
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || !IsResource(folder, extension)) continue;
                var path = folder + "/" + file.Name;
                if (!paths.Add(path)) throw new InvalidDataException($"Ambiguous legacy asset path: {path}");
                files.Add(Read(file, path, folder, extension, current, supplemental));
            }
        }
        return new(root, current.GameSha256, current.PackageIndexSha256, files.AsReadOnly());
    }

    private static bool IsResource(string folder, string extension) => folder switch
    {
        "db" => extension == ".ini",
        "scene" => extension is ".ini" or ".csm",
        "NodeMap" => extension is ".smp" or ".fsmp" or ".pgp" or ".ssmp",
        _ => false
    };

    private static LegacyDataFile Read(FileInfo file, string path, string folder, string extension,
        ClientResourceCatalog current, IReadOnlyDictionary<string, SupplementalFile> supplemental)
    {
        if (extension is ".smp" or ".fsmp")
        {
            var payload = File.ReadAllBytes(file.FullName);
            var hash = Hash(payload);
            var peer = current.GetSceneCollisionResource(file.Name);
            var result = Describe(path, payload.LongLength, hash, peer?.Input.ResourceName, peer?.Input.Sha256);
            try { return result with { Version = ClientSmpReader.Read(payload).Version }; }
            catch (InvalidDataException error) { return result with { ParseError = error.Message }; }
        }
        if (extension != ".ini")
        {
            using var stream = file.OpenRead();
            var virtualDirectory = folder == "scene" ? "data/scene/" : "map/sknodemap/";
            var key = ClientPackageResourceIndex.ResourceHash(virtualDirectory + file.Name.ToLowerInvariant()).ToString("x16");
            var expectedKind = extension switch { ".csm" => "scene-script", ".pgp" => "path-map", _ => "collision" };
            var peer = supplemental.GetValueOrDefault(key);
            var currentHash = peer?.Kind == expectedKind ? peer.Sha256 : null;
            return Describe(path, stream.Length, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(),
                currentHash is null ? null : file.Name, currentHash);
        }

        var bytes = File.ReadAllBytes(file.FullName);
        var scene = folder == "scene";
        var name = scene ? Path.GetFileNameWithoutExtension(file.Name).ToUpperInvariant() + ".ini" : file.Name;
        var serverTable = !scene && name.StartsWith("S_", StringComparison.OrdinalIgnoreCase);
        var peerInfo = current.GetSourceInfo(serverTable ? "C_" + name[2..] : name);
        var description = Describe(path, bytes.LongLength, Hash(bytes), peerInfo?.Name, peerInfo?.Sha256,
            sameSourceKind: !serverTable) with
        {
            CurrentVersion = !scene ? peerInfo?.Version : null,
            CurrentColumns = !scene ? peerInfo?.ColumnCount : null
        };
        var encoding = ClientResourceDatasetLoader.ResolveExportEncoding(bytes, "latin-1");
        description = description with { Encoding = encoding };
        try
        {
            var prefixBytes = bytes.AsSpan(0, Math.Min(bytes.Length, 128));
            if (prefixBytes.StartsWith(Encoding.UTF8.Preamble)) prefixBytes = prefixBytes[Encoding.UTF8.Preamble.Length..];
            var prefix = Encoding.ASCII.GetString(prefixBytes);
            if (!scene && TableHeader.IsMatch(prefix))
            {
                var table = ClientResourceDatasetLoader.ParseServerReferenceTable(file.Name, bytes, encoding);
                return description with { Version = table.Version, Columns = table.Columns,
                    RowsBySection = new Dictionary<string, int> { ["table"] = table.Records.Count } };
            }

            var sections = ClientResourceDatasetLoader.Parse(file.Name, scene ? "scene" : "config", bytes, encoding);
            var globals = sections.FirstOrDefault(section => section.Section == "globe_data")?.Records;
            var version = globals is { Count: 1 } ? globals[0].Fields.ElementAtOrDefault(3) : null;
            return description with { Version = version,
                RowsBySection = sections.ToDictionary(section => section.Section, section => section.Records.Count) };
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException or DecoderFallbackException)
        {
            return description with { ParseError = error.Message };
        }
    }

    private static LegacyDataFile Describe(string path, long bytes, string hash, string? currentName, string? currentHash,
        bool sameSourceKind = true) => new(path, bytes, hash, currentName, currentHash,
        currentName is null ? "no-current-comparison" : !sameSourceKind ? "table-name-reference"
        : hash == currentHash ? "identical-bytes" : "same-name-different-bytes");

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
