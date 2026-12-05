namespace Impact.Server.Domain;

// Defaults name their reference source. Unknown is a hold condition, never infinite guard.
public enum SceneOrdinaryAiGuardDefault { Unknown, V15Ordinary45, V15Boss75 }
public enum SceneOrdinaryAiReturnPolicy { Unknown, GroupNoneBirth, GroupAttackStart }

// Caller maps current typed source fields to these explicitly labelled V15 candidate meanings.
// These are business predicates, never current client runtime flag bits.
public sealed record SceneOrdinaryAiCandidateFlags(bool DisableGuard, bool GuardFromBirth,
    bool NoAttack, bool NoMeleeAttack, bool SkipReturnRecovery);

public sealed record SceneOrdinaryAiProfile(float WalkSpeed, float RunSpeed, float MaxAttackRange,
    float BodyRadius, float GuardRadius, SceneOrdinaryAiGuardDefault GuardDefault,
    SceneOrdinaryAiReturnPolicy ReturnPolicy, SceneOrdinaryAiCandidateFlags CandidateFlags)
{
    // Current AI original9 BYTE, interpreted as signed by the V15 reference.
    public sbyte KeepDistanceChance { get; init; }
    public IReadOnlyList<sbyte>? KeepDistanceHpThresholds { get; init; }

    public float? EffectiveGuardRadius => GuardRadius > 0 ? GuardRadius : GuardDefault switch
    {
        SceneOrdinaryAiGuardDefault.V15Ordinary45 => 45,
        SceneOrdinaryAiGuardDefault.V15Boss75 => 75,
        _ => null
    };
}
