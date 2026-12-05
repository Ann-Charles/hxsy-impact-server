namespace Impact.Server.Domain;

public sealed record FashionAbility(ushort Preset, ushort Part, ushort Tier, uint ComboId = 0, ushort PendingComboId = 0);

// Impact58 AbilityReplaceWnd: five preset buttons, three quality tiers per part.
// Active and pending records are independent; pending never contributes attributes.
public sealed record FashionAbilityState
{
    public ushort SelectedPreset { get; init; }
    public long SwitchReadyUtcMs { get; init; }
    public IReadOnlyList<FashionAbility> Entries { get; init; } = [];
    public void Validate()
    {
        if (SelectedPreset > 4 || SwitchReadyUtcMs < 0 || Entries is null || Entries.Count > 75
            || Entries.Any(e => e.Preset > 4 || e.Part is < 31 or > 35 || e.Tier > 2 || e.ComboId > ushort.MaxValue)
            || Entries.Select(e => (e.Preset, e.Part, e.Tier)).Distinct().Count() != Entries.Count)
            throw new InvalidDataException("fashion-ability-state-invalid");
    }
    public FashionAbilityState Freeze()
    {
        Validate();
        return this with { Entries = Array.AsReadOnly(Entries.OrderBy(e => e.Preset).ThenBy(e => e.Part).ThenBy(e => e.Tier).ToArray()) };
    }
    public bool Equals(FashionAbilityState? other) => other is not null && SelectedPreset == other.SelectedPreset
        && SwitchReadyUtcMs == other.SwitchReadyUtcMs && Entries.SequenceEqual(other.Entries);
    public override int GetHashCode() => HashCode.Combine(SelectedPreset, SwitchReadyUtcMs, Entries.Count);
}
