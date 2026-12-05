namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // A qualification read never advances world time. Lease/token and actual
    // incarnation are distinct values and are both carried by the router.
    internal bool TryReadPlayerCommandIncarnation(ScenePlayerLease lease, out Guid incarnation)
    {
        lock (gate)
        {
            incarnation = Guid.Empty;
            if (!TryPlayer(lease, out var player)) return false;
            incarnation = player.Incarnation;
            return true;
        }
    }
}
