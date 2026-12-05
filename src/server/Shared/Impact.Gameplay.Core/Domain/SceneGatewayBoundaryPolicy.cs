namespace Impact.Server.Domain;

public readonly record struct SceneGatewayBoundaryObservation(bool Occupied, bool Fires);

public static class SceneGatewayBoundaryPolicy
{
    // Current canonical areas pair raw0 entry/start and raw1 exit/stop roots.
    // This is a server boundary candidate, not a renamed confirmed C column.
    // Keep a firing edge pending until the original common operation completes;
    // an aborted capture must not consume the boundary. Unknown operations
    // continue to retain their original source through the common coordinator.
    public static SceneGatewayBoundaryObservation Observe(bool firesOnLeave, bool occupied, bool inside)
        => firesOnLeave ? inside ? new(true, false) : new(occupied, occupied)
            : inside ? new(occupied, !occupied) : new(false, false);

    public static bool CommittedOccupancy(bool firesOnLeave) => !firesOnLeave;
}
