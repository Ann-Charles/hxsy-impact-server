namespace Impact.Server.Domain;

public sealed record ScenePlayerMovementObservation(bool Accepted, SharedSceneActor Player)
{
    public bool DeferredByReservation { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private static bool MovementAllowed(CandidateEffectControlSnapshot controls)
        => controls.TryGet(CandidateEffectControl.NoMove, out var count) && count == 0;

    // Invoked by the effect owner under the scene gate AFTER HP and the effect
    // graph are published. That owner writes CombatControls and owns expiry.
    private void ApplyCommittedMovementControl(CombatEffectEntity owner,
        CandidateEffectControlSnapshot controls, bool executeNoMove)
    {
        if (!actors.TryGetValue(owner.ActorId, out var entry)
            || (entry.Token ?? entry.Incarnation) != owner.Incarnation) return;
        SetActorMovementBlocked(entry, !MovementAllowed(controls));
        if (executeNoMove)
        {
            entry.Actor = entry.Actor with
            { MovementStopSequence = checked(entry.Actor.MovementStopSequence + 1) };
            version++;
        }
    }

    private void SetActorMovementBlocked(Entry entry, bool blocked)
    {
        blocked |= elapsed < entry.GeneratorActionUntil || entry.MonsterSkill is not null
            || elapsed < entry.ForcedMoveUntil || elapsed < entry.NativeFloatUntil;
        if (entry.Ai is { } ai)
        {
            ai.SetMovementBlocked(ActorAge(entry), blocked);
            if (entry.Actor.Position == ai.Position && entry.Actor.PatrolMotion == ai.Motion
                && entry.Actor.AiState == ai.State) return;
            entry.Actor = entry.Actor with { Position = ai.Position, PatrolMotion = ai.Motion, AiState = ai.State };
            version++;
        }
        else if (entry.Patrol is { } patrol)
        {
            patrol.SetMovementBlocked(ActorAge(entry), blocked);
            // Death owns the actor's terminal Stop; a retained private segment
            // can never overwrite that published terminal motion.
            if (!entry.Actor.IsAlive) return;
            if (entry.Actor.Position == patrol.Position && entry.Actor.PatrolMotion == patrol.Motion) return;
            entry.Actor = entry.Actor with { Position = patrol.Position, PatrolMotion = patrol.Motion };
            version++;
        }
    }
}
