namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Reuse the published player presence index and its immutable actor record.
    // This is a display observation, never an authority for a GM mutation. The
    // exact lease and a second index read exclude a detached/replaced entry;
    // no scene tick or database callback is driven by opening the GM page.
    public bool TryReadGmPlayer(ScenePlayerLease lease, out SharedSceneActor? actor)
    {
        actor = null;
        if (!chatPlayers.TryGetValue(lease.ActorId, out var entry) || entry.Token != lease.Token) return false;
        var published = entry.Actor;
        if (!chatPlayers.TryGetValue(lease.ActorId, out var current) || !ReferenceEquals(current, entry)) return false;
        actor = published;
        return true;
    }
}
