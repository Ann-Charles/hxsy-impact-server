namespace Impact.Server.Domain;

public enum SceneOrdinaryAiPhase { Roam, Hunt, CombatAwaitExecution, Return, Hold, Dead }
public enum SceneOrdinaryAiReason
{
    None, TargetLost, TargetLeaseChanged, TargetDead, TargetPositionUnsupported,
    GuardExceeded, GuardDefaultUnknown, ReturnPolicyUnknown,
    NoAttack, NoMeleeAttack, MotionGoalUnsupported
}

// Lease identity prevents a replacement login with the same actorId inheriting combat.
public sealed record SceneOrdinaryAiTargetIdentity(uint ActorId, Guid LeaseToken);

public sealed record SceneOrdinaryAiTarget(SceneOrdinaryAiTargetIdentity Identity, ScenePoint Position,
    float Radius, bool IsAlive = true)
{
    public uint ActorId => Identity.ActorId;
    public Guid LeaseToken => Identity.LeaseToken;

    public SceneOrdinaryAiTarget(uint actorId, Guid leaseToken, ScenePoint position, float radius, bool isAlive = true)
        : this(new SceneOrdinaryAiTargetIdentity(actorId, leaseToken), position, radius, isAlive) { }
}

public sealed record SceneOrdinaryAiState(SceneOrdinaryAiPhase Phase, SceneOrdinaryAiTargetIdentity? TargetIdentity,
    ScenePoint AttackStart, ScenePoint? ReturnGoal,
    SceneOrdinaryAiReason Reason, int RetainedPatrolSourceSlot, long ReturnCompletions)
{
    public ScenePoint? KeepDistanceGoal { get; init; }
    public string? KeepDistanceIssue { get; init; }
}
