namespace Impact.Server.Domain;

public sealed record CandidateEffectAttributeCommand(int SourceSlot, ushort NativeCode);

// This is an explicit local policy, not an inferred official stacking rule.
// The adapter owns the override slot for this exact incarnation's lifetime;
// its stable baseline must include any external override before registration.
public enum CandidateEffectAttributePolicy { LatestActiveApplication }
public sealed record CandidateEffectAttributeQualification(ushort BaselineOverride,
    CandidateEffectAttributePolicy Policy, bool OwnsOverrideSlot, bool CanExecute, string Provenance);

public sealed record CandidateEffectAttributeSnapshot(ushort? NativeOverride, string? Provenance)
{
    public bool Qualified => (NativeOverride is <= 6 or ushort.MaxValue) && !string.IsNullOrWhiteSpace(Provenance);
    public static CandidateEffectAttributeSnapshot Unknown { get; } = new(null, null);

    public CurrentBiologyAttributeResolution Resolve(CurrentBiologyAttributeInputs templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        return CurrentBiologyAttributeSelection.Resolve(templates with { RuntimeOverride = NativeOverride });
    }
}
