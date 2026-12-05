using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

// Local operation state, separate from archived scene definitions and Mission scripts.
// A static initialRunning=1 is not an operator's decision to open a seasonal activity.
public sealed record SceneActivitySchedule(bool Enabled = false,
    DateTimeOffset? StartsUtc = null, DateTimeOffset? EndsUtc = null)
{
    public bool IsOpen(DateTimeOffset now) => Enabled
        && (StartsUtc is null || now >= StartsUtc)
        && (EndsUtc is null || now < EndsUtc);
}

public sealed record SceneActivityBinding(string ActivityKey, uint PlacementId, uint BiologyClientId);
public sealed record SceneActivityPlacement(string ActivityKey, LocalScenePlacement Placement);

public sealed class SceneActivityPolicy
{
    private readonly IReadOnlyDictionary<uint, SceneActivityBinding> bindings;
    private readonly Func<IReadOnlyDictionary<string, SceneActivitySchedule>> schedules;
    public string Source { get; }
    public IReadOnlyCollection<string> ActivityKeys { get; }

    public SceneActivityPolicy(IEnumerable<SceneActivityBinding> bindings,
        Func<IReadOnlyDictionary<string, SceneActivitySchedule>> schedules, string source)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(schedules);
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("An activity state source is required.", nameof(source));
        var entries = bindings.ToArray();
        if (entries.Any(binding => string.IsNullOrWhiteSpace(binding.ActivityKey)
            || binding.PlacementId == 0 || binding.BiologyClientId == 0)
            || entries.Select(binding => binding.PlacementId).Distinct().Count() != entries.Length)
            throw new InvalidDataException("Activity placement bindings require unique current placement IDs and biology references.");
        this.bindings = new ReadOnlyDictionary<uint, SceneActivityBinding>(entries.ToDictionary(binding => binding.PlacementId));
        this.schedules = schedules;
        Source = source;
        ActivityKeys = Array.AsReadOnly(entries.Select(binding => binding.ActivityKey).Distinct(StringComparer.Ordinal).ToArray());
    }

    public SceneActivityBinding? GetBinding(SceneBiologyPlacement placement)
    {
        if (placement.ClientId is not { } key || !bindings.TryGetValue(key, out var binding)) return null;
        if (binding.BiologyClientId != placement.BiologyClientId)
            throw new InvalidDataException($"Activity binding {key} does not match its canonical biology reference.");
        return binding;
    }

    public IReadOnlyDictionary<string, bool> ReadOpenStates(DateTimeOffset now)
    {
        var current = schedules();
        // Unknown/missing operation state is closed, never automatically enabled.
        return new ReadOnlyDictionary<string, bool>(ActivityKeys.ToDictionary(key => key,
            key => current.TryGetValue(key, out var schedule) && schedule.IsOpen(now), StringComparer.Ordinal));
    }
}
