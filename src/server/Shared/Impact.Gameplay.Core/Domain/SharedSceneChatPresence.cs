namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Chat may lose a message on a concurrent move/detach. This read must never
    // wait for the scene gate or a storage callback. All movement producers
    // already replace the same immutable Actor (normal, cast, knockback, revive).
    public bool TryReadChatPosition(ScenePlayerLease lease, out ScenePoint position)
    {
        position = default;
        if (!chatPlayers.TryGetValue(lease.ActorId, out var entry) || entry.Token != lease.Token) return false;
        var actor = entry.Actor;
        if (!chatPlayers.TryGetValue(lease.ActorId, out var current) || !ReferenceEquals(current, entry)) return false;
        position = actor.Position;
        return true;
    }
}
