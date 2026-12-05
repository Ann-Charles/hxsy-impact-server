using System.Collections.ObjectModel;
using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Operation assignments/status only. NPC definitions and spawn eligibility stay in
// the hash-checked ClientSceneCatalog. The client C_Activity table is not a calendar.
public sealed class ClientSceneActivityCatalog : IAsyncDisposable
{
    private readonly ClientResourceCatalog resources;
    private readonly string settingsPath;
    private readonly string expectedGameSha256;
    private readonly string expectedPackageIndexSha256;
    private readonly TimeProvider timeProvider;
    private readonly Action<string>? log;
    private readonly Settings initial;
    private readonly string bindingIdentity;
    private sealed record ActivitySnapshot(IReadOnlyDictionary<string, SceneActivitySchedule> Schedules, long ReadAt);
    private readonly ConfigurationSnapshot<ActivitySnapshot> snapshot;
    private static readonly IReadOnlyDictionary<string, SceneActivitySchedule> Closed =
        new ReadOnlyDictionary<string, SceneActivitySchedule>(new Dictionary<string, SceneActivitySchedule>());
    private string? lastError;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public ClientSceneActivityCatalog(ClientResourceCatalog resources, string settingsPath,
        string expectedGameSha256, string expectedPackageIndexSha256,
        string? templatePath = null, Action<string>? log = null, TimeProvider? timeProvider = null, bool startPolling = false)
    {
        this.resources = resources ?? throw new ArgumentNullException(nameof(resources));
        this.settingsPath = settingsPath;
        this.expectedGameSha256 = expectedGameSha256;
        this.expectedPackageIndexSha256 = expectedPackageIndexSha256;
        this.log = log;
        this.timeProvider = timeProvider ?? TimeProvider.System;
        if (!File.Exists(settingsPath))
        {
            if (templatePath is null || !File.Exists(templatePath))
                throw new InvalidDataException("Scene activities need an explicit operation configuration or its reviewed template.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!);
            File.Copy(templatePath, settingsPath, overwrite: false);
        }
        initial = ReadSettings();
        bindingIdentity = BindingsIdentity(initial);
        snapshot = new(_ => ReadCurrentSnapshot(), startPolling, log);
    }

    public SceneActivityPolicy? GetPolicy(SceneMapData map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var entry = initial.Maps.SingleOrDefault(entry => entry.MapClientId == map.MapClientId);
        if (entry is null) return null;
        if (entry.SceneKey != map.SceneKey || resources.GetSourceInfo(map.SceneKey + ".ini") is not { } source
            || !string.Equals(entry.SceneSourceSha256, source.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scene activity assignments do not match the current canonical scene source.");
        var placements = map.Biology.Where(placement => placement.ClientId.HasValue)
            .GroupBy(placement => placement.ClientId!.Value).ToDictionary(group => group.Key,
            group => group.ToArray());
        var bindings = entry.Activities.SelectMany(activity => activity.Placements.Select(placement =>
            new SceneActivityBinding(activity.Key, placement.PlacementId, placement.BiologyClientId))).ToArray();
        foreach (var binding in bindings)
            if (!placements.TryGetValue(binding.PlacementId, out var rows) || rows.Length != 1
                || rows[0].BiologyClientId != binding.BiologyClientId)
                throw new InvalidDataException($"Activity '{binding.ActivityKey}' placement {binding.PlacementId} is absent or differs from the canonical map.");
        return new(bindings, ReadCurrentSchedules, settingsPath);
    }

    public bool Reload() => snapshot.Reload();
    public ValueTask DisposeAsync() => snapshot.DisposeAsync();

    private IReadOnlyDictionary<string, SceneActivitySchedule> ReadCurrentSchedules()
    {
        // Schedule UTC windows are evaluated by the scene; a published value
        // does not expire merely because no operator edit occurred. Explicit
        // reload of malformed/missing input still publishes Closed below.
        return snapshot.Current.Schedules;
    }

    private ActivitySnapshot ReadCurrentSnapshot()
    {
        var startedAt = timeProvider.GetTimestamp();
        try
        {
            var settings = ReadSettings();
            if (BindingsIdentity(settings) != bindingIdentity)
                throw new InvalidDataException("Changing activity placement membership or source identity requires a server restart.");
            var schedules = ReadSchedules(settings);
            lastError = null;
            return new(schedules, startedAt);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            if (lastError != error.Message) log?.Invoke("scene activity configuration closed: " + error.Message);
            lastError = error.Message;
            return new(Closed, timeProvider.GetTimestamp());
        }
    }

    private Settings ReadSettings()
    {
        var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath), Json)
            ?? throw new InvalidDataException("Scene activity configuration is empty.");
        if (!string.Equals(settings.GameSha256, expectedGameSha256, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(settings.PackageIndexSha256, expectedPackageIndexSha256, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(settings.PolicySource) || settings.Maps is null
            || settings.Maps.Any(map => map is null)
            || settings.Maps.Select(map => map.MapClientId).Distinct().Count() != settings.Maps.Length)
            throw new InvalidDataException("Scene activity configuration has a stale dataset identity, missing policy source or ambiguous maps.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var map in settings.Maps)
        {
            if (map.MapClientId == 0 || string.IsNullOrWhiteSpace(map.SceneKey)
                || string.IsNullOrWhiteSpace(map.SceneSourceSha256) || map.SceneSourceSha256.Length != 64
                || map.SceneSourceSha256.Any(character => !Uri.IsHexDigit(character))
                || map.Activities is null || map.Activities.Any(activity => activity is null))
                throw new InvalidDataException("Scene activity map/source identity is invalid.");
            var placementIds = new HashSet<uint>();
            foreach (var activity in map.Activities)
            {
                if (string.IsNullOrWhiteSpace(activity.Key) || !keys.Add(activity.Key)
                    || string.IsNullOrWhiteSpace(activity.AssignmentSource) || activity.Placements is null
                    || activity.Placements.Length == 0
                    || activity.Placements.Any(placement => placement is null)
                    || activity.StartsUtc is { Offset: var startOffset } && startOffset != TimeSpan.Zero
                    || activity.EndsUtc is { Offset: var endOffset } && endOffset != TimeSpan.Zero
                    || activity.StartsUtc is { } start && activity.EndsUtc is { } end && start >= end
                    || activity.Placements.Any(placement => placement.PlacementId == 0
                        || placement.BiologyClientId == 0 || !placementIds.Add(placement.PlacementId)))
                    throw new InvalidDataException("Activity assignments require unique keys/current references, valid UTC windows and a policy source.");
            }
        }
        return settings;
    }

    private static IReadOnlyDictionary<string, SceneActivitySchedule> ReadSchedules(Settings settings) =>
        new ReadOnlyDictionary<string, SceneActivitySchedule>(settings.Maps.SelectMany(map => map.Activities)
            .ToDictionary(activity => activity.Key, activity => new SceneActivitySchedule(activity.Enabled,
                activity.StartsUtc, activity.EndsUtc), StringComparer.Ordinal));

    private static string BindingsIdentity(Settings settings) => JsonSerializer.Serialize(new
    {
        settings.GameSha256,
        settings.PackageIndexSha256,
        settings.PolicySource,
        Maps = settings.Maps.Select(map => new
        {
            map.MapClientId,
            map.SceneKey,
            map.SceneSourceSha256,
            Activities = map.Activities.Select(activity => new { activity.Key, activity.AssignmentSource, activity.Placements })
        })
    });

    private sealed record Settings(string GameSha256, string PackageIndexSha256, string PolicySource, MapSettings[] Maps);
    private sealed record MapSettings(uint MapClientId, string SceneKey, string SceneSourceSha256, ActivitySettings[] Activities);
    private sealed record ActivitySettings(string Key, string AssignmentSource, PlacementSettings[] Placements,
        bool Enabled = false, DateTimeOffset? StartsUtc = null, DateTimeOffset? EndsUtc = null);
    private sealed record PlacementSettings(uint PlacementId, uint BiologyClientId);
}
