using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientCutsceneTiming(string Stem, double TimeLengthSeconds, double StartTimeRaw,
    double RepeatStartTimeRaw, string ResourceHash, string PayloadSha256, string GameSha256, string PackageIndexSha256)
{
    public TimeSpan NaturalDuration => StartTimeRaw == 0 && RepeatStartTimeRaw == 0
        ? TimeSpan.FromSeconds(TimeLengthSeconds)
        : throw new InvalidDataException($"cutscene-nonzero-start-or-repeat-not-qualified/{Stem}");
}

public sealed record ClientCutsceneSourceReference(string SceneKey, string EventKey, string SourceTable,
    string SourceTableSha256, string RawMacro);
public sealed record ClientCutsceneResourceInput(string Stem, string ResourceHash, string Sha256,
    string ContainerPath, string ContainerSha256, long ContainerOffset, int CompressedSize, byte[] Payload)
{
    public int UncompressedSize { get; init; }
    public string IndexChecksumRaw { get; init; } = "";
    public string IndexStampRaw { get; init; } = "";
    public IReadOnlyList<ClientCutsceneSourceReference> References { get; init; } = [];
}
public sealed record ClientCutsceneImportManifest(string GameSha256, string PackageIndexSha256,
    IReadOnlyList<ClientCutsceneResourceInput> Resources)
{
    public string Installation { get; init; } = "";
}

// Current .58 14129F580 resolves stem+.txt in cutscene; 1412A0A80
// loads named header values and 1412A1A30 naturally stops at TimeLength.
// A caller's observed movie name selects canonical archived bytes, not a
// filename-to-seconds table or the export manifest used during installation.
public sealed class ClientCutsceneTimingCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<string, ClientCutsceneTiming> timings = new(StringComparer.Ordinal);

    public ClientCutsceneTiming Get(string stem) => timings.GetOrAdd(VirtualPath(stem), _ => Load(stem));

    private ClientCutsceneTiming Load(string stem)
    {
        if (resources.Files is { } files) return files.GetCutscene(stem, VirtualPath(stem))
            ?? throw new InvalidDataException("cutscene-resource-not-archived/" + stem);
#if HXSY_SQLITE_COMPATIBILITY
        using var db = ClientDataImporter.Connect(resources.DatabasePath, SqliteOpenMode.ReadOnly);
        ClientDataImporter.ValidateIdentity(db, resources.GameSha256, resources.PackageIndexSha256);
        var archived = ClientCutsceneResourceStore.Read(db, VirtualPath(stem));
        if (archived.Count != 1) throw new InvalidDataException("cutscene-resource-not-archived/" + stem);
        var timing = Validate(archived[0].Input, resources.GameSha256, resources.PackageIndexSha256);
        if (timing != archived[0].Timing) throw new InvalidDataException("cutscene-archived-header-or-sample-differs/" + stem);
        return timing;
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public static string VirtualPath(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem) || stem.Length > 128 || stem.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new InvalidDataException("cutscene-stem-unqualified");
        return "cutscene/" + stem.ToLowerInvariant() + ".txt";
    }

    internal static ClientCutsceneTiming Validate(ClientCutsceneResourceInput input, string game, string index)
    {
        if (input.Payload.Length is <= 0 or > 16 * 1024 * 1024 || input.UncompressedSize != input.Payload.Length
            || input.ContainerOffset < 0 || input.CompressedSize is <= 0 or > 16 * 1024 * 1024 || !Hex(input.ContainerSha256, 64)
            || !Hex(game, 64) || !Hex(index, 64) || !Hex(input.IndexChecksumRaw, 8) || !Hex(input.IndexStampRaw, 8)
            || input.References.Count is < 1 or > 4096
            || input.ResourceHash != ClientPackageResourceIndex.ResourceHash(VirtualPath(input.Stem)).ToString("x16")
            || input.Sha256 != Convert.ToHexString(SHA256.HashData(input.Payload)).ToLowerInvariant())
            throw new InvalidDataException("cutscene-resource-provenance-differs/" + input.Stem);
        return ReadTiming(input.Stem, input.ResourceHash, input.Sha256, input.Payload, game, index);
    }

    internal static ClientCutsceneTiming ReadTiming(string stem, string resourceHash, string payloadHash, byte[] payload,
        string game, string index)
    {
        var length = Array.IndexOf(payload, (byte)'\n'); if (length < 0) length = payload.Length;
        if (length > 4096 || payload.AsSpan(0, length).ToArray().Any(value => value > 127))
            throw new InvalidDataException("cutscene-header-length-or-encoding-unqualified");
        var header = Encoding.ASCII.GetString(payload, 0, length).TrimEnd('\r');
        const string prefix = "[CutScene]<";
        if (!header.StartsWith(prefix, StringComparison.Ordinal) || !header.EndsWith('>'))
            throw new InvalidDataException("cutscene-header-shape-unqualified/" + stem);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var text in header[prefix.Length..^1].Split(','))
        {
            var pair = text.Split('=', 2);
            if (pair.Length != 2 || !fields.TryAdd(pair[0], pair[1]))
                throw new InvalidDataException("cutscene-duplicate-or-malformed-header-field");
        }
        double Number(string key) => fields.TryGetValue(key, out var raw)
            && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw new InvalidDataException("cutscene-header-value-unqualified/" + key);
        var duration = Number("TimeLength"); var start = Number("StartTime"); var repeat = Number("RepeatStartTime");
        if (duration is <= 0 or > 3600 || start < 0 || repeat < 0)
            throw new InvalidDataException("cutscene-header-time-range-unqualified/" + stem);
        return new(stem, duration, start, repeat, resourceHash, payloadHash, game, index);
    }

#if HXSY_SQLITE_COMPATIBILITY
    public static int AppendManifest(string database, string gameSha256, string packageIndexSha256, string manifestPath)
        => ClientCutsceneResourceStore.AppendManifest(database, gameSha256, packageIndexSha256, manifestPath);

#endif
    private static bool Hex(string value, int length) => value.Length == length && value.All(char.IsAsciiHexDigit);
}
