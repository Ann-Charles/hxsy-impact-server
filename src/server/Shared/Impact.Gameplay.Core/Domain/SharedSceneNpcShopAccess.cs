namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Admission is a short scene observation. A qualified ordinary purchase
    // then belongs to the character asset owner and cannot hold this gate over I/O.
    public uint AdmitNpcShopPurchase(NpcShopContext context, bool visible)
    {
        ArgumentNullException.ThrowIfNull(context);
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(context.PlayerLease, out var player) || player.Actor.CurrentHp == 0
                || !actors.TryGetValue(context.ActorId, out var target)
                || !context.Matches(player.Actor, PublishedActor(target), visible,
                    context.PlayerLease, Key, target.Incarnation))
                throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidContext);
            return player.Actor.CurrentHp;
        }
    }
    public bool TryCreateNpcShopContext(ScenePlayerLease source, uint actorId, uint biologyId,
        bool visible, NpcDialogueOption option, out NpcShopContext? context)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            context = null;
            if (option.Kind != NpcDialogueActionKind.Shop || option.StoreId == 0
                || !TryPlayer(source, out var player) || !actors.TryGetValue(actorId, out var target)) return false;
            if (NpcInteractionState.ValidateTarget(player.Actor, PublishedActor(target), actorId, visible, biologyId) is null) return false;
            context = new(actorId, biologyId, target.Incarnation, source, Key, option.StoreId, option.ShopType);
            return true;
        }
    }

    // Compatibility callers share the same admission point. Persistence never
    // runs under the scene gate; later scene changes do not revoke admission.
    public T CommitNpcShopPurchase<T>(NpcShopContext context, bool visible, Func<T> purchase)
    {
        ArgumentNullException.ThrowIfNull(purchase);
        AdmitNpcShopPurchase(context, visible);
        return purchase();
    }
}
