namespace Impact.Server.Domain;

public enum NpcDialogueActionKind { Talk, Shop, QuestItemTransfer }

public sealed record NpcDialogueOption(uint MenuDialogueId, NpcDialogueActionKind Kind,
    uint NextDialogueId = 0, ushort StoreId = 0, string ShopType = "")
{
    public Quests.QuestItemTransfer? QuestTransfer { get; init; }
    // Current native tokens -1..-9 use the packet text, except -3 (mission lookup).
    public string MenuText { get; init; } = "";
}

public sealed record NpcDialogueDefinition(uint BiologyId, uint GreetingDialogueId,
    IReadOnlyList<NpcDialogueOption> Options, IReadOnlyList<string> Issues);

public sealed record NpcDialogueContext(uint ActorId, NpcDialogueDefinition Definition)
{
    public SceneNpcInteractionContext? Authority { get; init; }
}

public sealed record SceneNpcInteractionContext(ScenePlayerLease PlayerLease, SceneInstanceKey Scene,
    uint ActorId, uint BiologyId, Guid Incarnation);

// V15 supplies the conversation/selection state machine and 10-unit square range candidate.
// Current Impact identities, definitions and packet layouts are mapped independently.
public sealed class NpcInteractionState
{
    private NpcDialogueContext? pending;

    internal NpcDialogueContext? Current => pending;

    public void Open(uint actorId, NpcDialogueDefinition definition, SceneNpcInteractionContext? authority = null) =>
        pending = new(actorId, definition) { Authority = authority };
    public void Clear() => pending = null;

    // Consume before evaluating the selected action. A replay cannot reuse the previous menu.
    public NpcDialogueContext? Take() { var result = pending; pending = null; return result; }

    public static SharedSceneActor? ValidateTarget(SharedSceneObservation observation, uint actorId,
        bool visible, uint? expectedBiologyId = null)
    {
        if (!visible || !observation.Player.IsAlive) return null;
        return ValidateTarget(observation.Player, observation.Scene.Actors.FirstOrDefault(actor => actor.ActorId == actorId),
            actorId, visible, expectedBiologyId);
    }

    // Snapshot and narrow scene consumers share the identical qualification.
    // The caller supplies an actual published target, not a client projection.
    public static SharedSceneActor? ValidateTarget(SharedSceneActor player, SharedSceneActor? target, uint actorId,
        bool visible, uint? expectedBiologyId = null)
    {
        if (!visible || !player.IsAlive) return null;
        if (target is null || target.ActorId != actorId || target.Kind != SceneActorKind.Biology || !target.IsAlive
            || target.IsOffensiveTarget || (expectedBiologyId is not null && target.BiologyId != expectedBiologyId))
            return null;
        var origin = player.Position;
        var position = target.Position;
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y)
            || !float.IsFinite(position.X) || !float.IsFinite(position.Y)
            || Math.Abs((double)origin.X - position.X) > 10 || Math.Abs((double)origin.Y - position.Y) > 10)
            return null;
        return target;
    }
}
