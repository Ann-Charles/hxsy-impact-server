namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public bool TryApplyPlayerSceneAction(ScenePlayerLease lease, SceneGeneratorAction action)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            UpdateActors();
            if (!player.Actor.IsAlive) return false;
            return ApplyGeneratorEventAction(action);
        }
    }

    // Authoritative event transport bypasses player movement restrictions but
    // preserves lease/liveness and commits location before changing scene XY.
    public bool TryTransportPlayer(ScenePlayerLease lease, ScenePoint position, Action persist)
        => TryTransportPlayer(lease, position, persist, out _);

    public bool TryTransportPlayer(ScenePlayerLease lease, ScenePoint position, Action persist, out bool scenePublished)
    {
        ArgumentNullException.ThrowIfNull(persist);
        if (!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        lock (gate)
        {
            RequireNoHealthTransaction(); scenePublished = false;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            if (!player.Actor.IsAlive) return false;
            RunPlayerResourceCommit(lease, player, () => { persist(); return true; });
            // Position was durably accepted. Do not move a replacement or
            // return a retriable failure after the transaction succeeded.
            if (!StillOwnsResourcePlayer(lease, player)) return true;
            playerOrdinaryAttacks.Remove(lease); CancelPlayerTargetSkill(lease);
            InterruptGather(lease.ActorId);
            player.Actor = player.Actor with { Position = position,
                MovementStopSequence = checked(player.Actor.MovementStopSequence + 1) };
            version++; scenePublished = true;
            return true;
        }
    }
}
