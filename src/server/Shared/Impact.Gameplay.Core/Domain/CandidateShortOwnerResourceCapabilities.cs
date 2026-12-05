namespace Impact.Server.Domain;

// Current3025/3032 compile the same typed resource operation into Once and
// Periodic. A finite carrier no longer than one interval represents one
// admission attempt; its sole final dispatch must not repeat that operation.
// This is an explicit local lifecycle policy, not a raw flag or effect-ID rule.
public static class CandidateShortOwnerResourceCapabilities
{
    public static bool IsShortFiniteCarrier(CandidateCombatEffectProgram program, TimeSpan lifetime)
        => program.Gaps.Count == 0 && program.Definition.Kind == 1
            && lifetime > TimeSpan.Zero && program.Definition.CandidatePeriodTenths > 0
            && lifetime <= TimeSpan.FromMilliseconds(program.Definition.CandidatePeriodTenths * 100L);

    public static bool IsPositiveOwnerResource(CandidateEffectOnceCommand command)
        => command is CandidateEffectGrudgeCommand { Delta: > 0 }
            or CandidateEffectBloodEnergyCommand { Delta: > 0 };

    // Record only after the complete Once phase returned successfully. An
    // operation suppressed by the resource's own burst rule was still tried;
    // a restored instance, or a Once phase that never ran, has no such proof.
    internal static CandidateCombatEffectInstance RecordOnceAttempts(CandidateCombatEffectInstance instance,
        CandidateCombatEffectProgram program)
    {
        if (instance.ExpiresAt is not { } expiry || !IsShortFiniteCarrier(program, expiry - instance.AppliedAt))
            return instance;
        var attempted = program.Once.Where(IsPositiveOwnerResource).ToArray();
        return attempted.Length == 0 ? instance : instance with
        { AttemptedShortOwnerResources = Array.AsReadOnly(attempted) };
    }

    internal static bool IsRepeatedFinalAttempt(CandidateCombatEffectInstance instance,
        CandidateCombatEffectProgram program, CandidateEffectOnceCommand command, TimeSpan now)
        => instance.ExpiresAt is { } expiry && now >= expiry
            && IsShortFiniteCarrier(program, expiry - instance.AppliedAt)
            && IsPositiveOwnerResource(command) && program.Once.Contains(command)
            && instance.AttemptedShortOwnerResources.Contains(command);
}
