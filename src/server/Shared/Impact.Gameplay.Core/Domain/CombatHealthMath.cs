namespace Impact.Server.Domain;

public readonly record struct HealthAmount(uint CurrentHp, uint ActualAmount)
{
    internal uint? PreparedDamage { get; init; }
    internal CandidateEffectHealthResolution? Resolution { get; init; }
}

// Ordinary HP arithmetic only. Damage and recovery amounts are supplied by server logic.
public static class CombatHealthMath
{
    // All scene damage producers use the authoritative target before persistence.
    // Explicit health assignment, healing and resurrection retain their own semantics.
    public static HealthAmount Damage(SharedSceneActor target, uint serverCalculatedDamage) =>
        Damage(target.CurrentHp, target.Kind == SceneActorKind.Player && target.GmGodMode ? 0u : serverCalculatedDamage);

    public static HealthAmount Damage(uint currentHp, uint serverCalculatedDamage)
    {
        var actual = Math.Min(currentHp, serverCalculatedDamage);
        return new(currentHp - actual, actual);
    }

    public static HealthAmount Heal(uint currentHp, uint maxHp, uint serverCalculatedRecovery)
    {
        if (maxHp == 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
        // Existing profiles can be over maximum. Neither registration nor recovery silently lowers HP.
        // Ordinary recovery does not revive; a separate resurrection transition would be required.
        if (currentHp == 0 || currentHp >= maxHp) return new(currentHp, 0);
        var actual = Math.Min(maxHp - currentHp, serverCalculatedRecovery);
        return new(currentHp + actual, actual);
    }
}
