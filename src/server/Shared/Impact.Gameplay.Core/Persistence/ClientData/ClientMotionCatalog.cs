using System.Globalization;
using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record MotionCatalogIssue(string SourceTable, string ClientKey, int SourceRow,
    int SourceColumn, string RawValue, string Detail);

public sealed record MotionTimelineLookup(MotionTimelineDefinition? Definition, string? Detail);
public sealed record BiologyMotionLookup(BiologyMotionDefinition? Definition, string? Detail);

public sealed class ClientMotionCatalog
{
    private readonly ConcurrentDictionary<(string Model, int Action), MotionTimelineLookup> timelines = new();
    private readonly ClientDefinitionCache<string, bool> loadedModels = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<MotionCatalogIssue> timelineIssues = new();
    private readonly ClientResourceCatalog resources;
    private readonly ClientResourceSourceInfo? motionSource;
    private readonly ConcurrentQueue<MotionCatalogIssue> modelIssues = new();
    private readonly ClientDefinitionCache<uint, bool> loadedPictures = new();
    private readonly ConcurrentDictionary<uint, BiologyMotionLookup> models = new();
    private readonly ClientResourceSourceInfo? biologySource;
    private readonly string? motionSourceFailure;
    private readonly string? biologySourceFailure;
    private readonly Lazy<IReadOnlyList<MotionCatalogIssue>> auditIssues;
    // Explicit catalog audits retain whole-source diagnostics. Gameplay Get
    // calls only qualify their selected immutable model/action or picture.
    public IReadOnlyList<MotionCatalogIssue> Issues => auditIssues.Value;

    public ClientMotionCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        this.resources = resources;
        var issues = new List<MotionCatalogIssue>();
        var motion = resources.GetSourceInfo("Motion.ini");
        motionSource = motion;
        motionSourceFailure = ValidateSource(resources, motion, "Motion.ini", 19, 106);
        var biology = resources.GetSourceInfo("BiologyList.ini");
        biologySource = biology;
        biologySourceFailure = ValidateSource(resources, biology, "BiologyList.ini", 27, 104);
        auditIssues = new(() =>
        {
            var audit = new List<MotionCatalogIssue>();
            if (motionSourceFailure is null) ReadTimelines(resources, motionSource!, audit, null);
            if (biologySourceFailure is null) ReadModels(resources, biologySource!, audit, null);
            return audit.AsReadOnly();
        });
    }

    // Native actor lookup lowercases ASCII only (0x140238E00). Source keys are
    // stored unchanged and are compared ordinally; DBnn is a row key, not an ID.
    public MotionTimelineLookup Get(string modelKey, int actionId)
    {
        if (motionSourceFailure is not null) return new(null, motionSourceFailure);
        if (string.IsNullOrEmpty(modelKey) || actionId < 0)
            return new(null, "A nonempty original model key and nonnegative action ID are required.");
        var key = (AsciiLower(modelKey), actionId);
        loadedModels.Get(key.Item1, model =>
        {
            var issues = new List<MotionCatalogIssue>();
            ReadTimelines(resources, motionSource!, issues, model);
            foreach (var issue in issues) timelineIssues.Enqueue(issue);
            return true;
        });
        return timelines.TryGetValue(key, out var value) ? value
            : new(null, $"Motion.ini has no unambiguous model/action '{key.Item1}'/{actionId}.");
    }

    // The picture is already selected by the actor appearance policy. This does
    // not choose a body variant, interpret BiologyList speed, or use BoundInfo's
    // NIF path as an animation resource.
    public BiologyMotionLookup GetBiology(uint pictureId)
    {
        if (biologySourceFailure is not null) return new(null, biologySourceFailure);
        loadedPictures.Get(pictureId, picture =>
        {
            var issues = new List<MotionCatalogIssue>();
            ReadModels(resources, biologySource!, issues, picture);
            foreach (var issue in issues) modelIssues.Enqueue(issue);
            return true;
        });
        return models.TryGetValue(pictureId, out var value) ? value
            : new(null, $"BiologyList.ini has no unambiguous selected picture {pictureId}.");
    }

    private void ReadTimelines(ClientResourceCatalog resources, ClientResourceSourceInfo source,
        List<MotionCatalogIssue> issues, string? model)
    {
        var infos = Group(model is null ? resources.GetSection(source.Name, "KEY_INFO")
            : resources.GetBySourceColumn(source.Name, "KEY_INFO", 2, model), 5, source.Name, issues);
        var keys = Group(model is null ? resources.GetSection(source.Name, "KEY_Table")
            : resources.GetBySourceColumn(source.Name, "KEY_Table", 2, model), 19, source.Name, issues);
        foreach (var (key, rows) in infos)
        {
            if (rows.Count != 1)
            {
                timelines[key] = new(null, $"Motion.ini model/action '{key.Model}'/{key.Action} has {rows.Count} KEY_INFO rows.");
                continue;
            }
            var info = rows[0];
            if (!Number(info.Fields[3], out var count))
            {
                Add(issues, source.Name, info, 4, "Declared text-key count requires a nonnegative int32.");
                timelines[key] = new(null, "Invalid declared text-key count.");
                continue;
            }
            var entries = keys.GetValueOrDefault(key) ?? [];
            if (entries.Count != count)
            {
                timelines[key] = new(null, $"Motion.ini '{key.Model}'/{key.Action} declares {count} keys but contains {entries.Count}; no key was fabricated.");
                continue;
            }
            var typed = new List<MotionTextKeyDefinition>();
            var valid = true;
            foreach (var entry in entries)
            {
                if (!float.TryParse(entry.Fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var time)
                    || !float.IsFinite(time) || time < 0)
                {
                    Add(issues, source.Name, entry, 4, "Text-key time requires finite nonnegative float seconds.");
                    valid = false;
                    continue;
                }
                typed.Add(new(time, entry.Fields[4], entry.ClientKey, entry.SourceRow,
                    Array.AsReadOnly(entry.Fields.ToArray())));
            }
            timelines[key] = valid ? new(new(key.Model, key.Action, count, info.Fields[4],
                info.ClientKey, info.SourceRow, Array.AsReadOnly(info.Fields.ToArray()), typed.AsReadOnly(),
                source.Name, source.Version, 106, source.Sha256, source.ResourceHash), null)
                : new(null, "Invalid text-key time; this model/action timeline was omitted.");
        }
        foreach (var (key, entries) in keys.Where(pair => !infos.ContainsKey(pair.Key)))
            foreach (var entry in entries)
                Add(issues, source.Name, entry, 3, $"Model/action '{key.Model}'/{key.Action} has no KEY_INFO declaration.");
    }

    private void ReadModels(ClientResourceCatalog resources, ClientResourceSourceInfo source,
        List<MotionCatalogIssue> issues, uint? selectedPicture)
    {
        var pictureKey = selectedPicture.GetValueOrDefault();
        var prefix = pictureKey >= 1_000_000 ? 'n' : 'm';
        var suffix = pictureKey >= 1_000_000 ? pictureKey - 1_000_000 : pictureKey;
        var allResources = selectedPicture is null
            ? resources.GetModelResources().ToDictionary(item => item.VirtualPath, StringComparer.Ordinal) : null;
        var seenPictures = new HashSet<uint>();
        foreach (var row in selectedPicture is null ? resources.GetSection(source.Name, "Table")
            : resources.GetByPrefixedNumericSourceColumn(source.Name, "Table", 2, prefix, suffix))
        {
            if (row.Fields.Length != 27 || !Picture(row.Fields[1], out var picture))
            {
                Add(issues, source.Name, row, 2, "BiologyList requires 27 fields and an original lowercase m/n picture key.");
                continue;
            }
            var file = row.Fields[2];
            // A verified original KFM supplies the actual NIF basename. Sources
            // not yet archived retain an explicitly unconfirmed filename link.
            var basename = file.Replace('\\', '/').Split('/')[^1];
            var dot = basename.LastIndexOf('.');
            var modelKey = dot > 0 && basename[dot..].Equals(".kfm", StringComparison.OrdinalIgnoreCase)
                ? AsciiLower(basename[..dot]) : "";
            ClientKfmResource? modelResource = null;
            try
            {
                var path = ClientKfmPrefixReader.NormalizeVirtualPath("biology/" + file);
                modelResource = allResources is null ? resources.GetModelResource(path) : allResources.GetValueOrDefault(path);
                if (modelResource is not null) modelKey = modelResource.Prefix.ModelKey;
            }
            catch (InvalidDataException)
            {
                modelKey = "";
            }
            BiologyMotionLookup value;
            if (modelKey.Length == 0)
            {
                Add(issues, source.Name, row, 3, "Selected model requires a nonempty .kfm filename.");
                value = new(null, "Invalid selected KFM filename.");
            }
            else value = new(new(picture, row.Fields[1], file, modelKey, row.SourceRow,
                Array.AsReadOnly(row.Fields.ToArray()), source.Name, source.Version, 104,
                source.Sha256, source.ResourceHash, modelResource), null);
            models[picture] = !seenPictures.Add(picture)
                ? new(null, $"BiologyList.ini selected picture {picture} has duplicate or numeric-alias rows.") : value;
        }
    }

    private static Dictionary<(string Model, int Action), List<ClientResourceRow>> Group(
        IReadOnlyList<ClientResourceRow> rows, int width, string source, List<MotionCatalogIssue> issues)
    {
        var result = new Dictionary<(string Model, int Action), List<ClientResourceRow>>();
        foreach (var row in rows)
        {
            if (row.Fields.Length != width || row.EntryKey is null || !row.EntryKey.StartsWith("DB", StringComparison.Ordinal)
                || row.Fields[1].Length == 0 || !Number(row.Fields[2], out var action))
            {
                Add(issues, source, row, 3, $"Expected a {width}-field DB row, model key and nonnegative int32 action ID.");
                continue;
            }
            var key = (row.Fields[1], action);
            if (!result.TryGetValue(key, out var entries)) result[key] = entries = [];
            entries.Add(row);
        }
        return result;
    }

    private static string? ValidateSource(ClientResourceCatalog resources, ClientResourceSourceInfo? source,
        string name, int width, int formatVersion)
    {
        if (source is null) return $"{name} is absent from the client reference database.";
        if (source.Version != "ini" || source.ColumnCount != width
            || !Hex(source.Sha256, 64) || !Hex(source.ResourceHash, 16))
            return $"{name} requires the current ini/{width} layout and valid source identity.";
        var versions = resources.GetSection(name, "INFO").Where(row => row.EntryKey == "Version").ToArray();
        return versions.Length == 1 && versions[0].Fields.Length == 2
            && Number(versions[0].Fields[1], out var parsed) && parsed == formatVersion ? null
            : $"{name} requires one INFO Version={formatVersion} record.";
    }

    private static bool Picture(string key, out uint picture)
    {
        picture = 0;
        if (key.Length < 2 || key[0] is not ('m' or 'n')
            || !uint.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value > int.MaxValue) return false;
        if (key[0] == 'n')
        {
            if (value > int.MaxValue - 1_000_000) return false;
            value += 1_000_000;
        }
        picture = value;
        return true;
    }

    private static bool Number(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
    private static bool Hex(string value, int length) => value.Length == length && value.All(Uri.IsHexDigit);
    private static string AsciiLower(string text) => string.Concat(text.Select(value => value is >= 'A' and <= 'Z' ? (char)(value + 32) : value));
    private static void Add(List<MotionCatalogIssue> issues, string source, ClientResourceRow row, int column, string detail) =>
        issues.Add(new(source, row.ClientKey, row.SourceRow, column,
            row.Fields.Length >= column ? row.Fields[column - 1] : "", detail));
}
