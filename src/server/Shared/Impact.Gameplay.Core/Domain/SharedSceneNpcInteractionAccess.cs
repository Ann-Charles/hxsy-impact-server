namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public SceneNpcInteractionContext? CaptureNpcInteraction(ScenePlayerLease source, uint actorId, uint biologyId, bool visible)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(source, out var player) || !actors.TryGetValue(actorId, out var target)
                || NpcInteractionState.ValidateTarget(player.Actor, PublishedActor(target), actorId, visible, biologyId) is null) return null;
            return new(source, Key, actorId, biologyId, target.Incarnation);
        }
    }

    // The callback owns its database transaction and performs no transport/scene calls.
    // Exact lease, scene and NPC incarnation remain valid throughout that commit.
    public T CommitNpcInteraction<T>(SceneNpcInteractionContext context, bool visible, Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (context.Scene != Key || !TryPlayer(context.PlayerLease, out var player)
                || !actors.TryGetValue(context.ActorId, out var target) || target.Incarnation != context.Incarnation
                || NpcInteractionState.ValidateTarget(player.Actor, PublishedActor(target), context.ActorId, visible, context.BiologyId) is null)
                throw new InvalidDataException("NPC interaction lease, incarnation or range expired.");
            healthTransactionInProgress = true;
            try { return operation(); }
            finally { healthTransactionInProgress = false; }
        }
    }
}
