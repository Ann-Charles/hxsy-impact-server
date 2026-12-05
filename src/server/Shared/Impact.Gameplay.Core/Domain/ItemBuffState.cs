namespace Impact.Server.Domain;

// A persisted, supported item effect. InstanceId is a business DB identity, not a client
// template ID or a wire handle. ExpiresUtcMs uses the server clock for reconnect reconciliation.
public sealed record ItemBuffState(long InstanceId, uint EffectId, long ExpiresUtcMs)
{
    public bool HpRecoveryOnly { get; init; }
}

// Actual committed HP, after the maximum/death checks, rather than the effect's nominal amount.
public sealed record ItemRecoveryTick(uint EffectId, int DueTicks, uint RestoredHp);
