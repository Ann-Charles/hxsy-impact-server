namespace Impact.Server.Domain;

public sealed record ScenePlayerBusinessVisibility(ScenePlayerLease Observer, CombatEffectEntity Target,
    IReadOnlySet<CombatEffectEntity> Interest);

public sealed partial class SharedSceneInstance
{
    // Server business interest is not proof of a peer appearance packet. The
    // same map instance owns every candidate and its current positive player
    // lease. Native biology membership remains separate from this category.
    public IReadOnlyList<CombatEffectEntity> ReadPlayerBusinessInterest(ScenePlayerLease observer,
        IReadOnlySet<CombatEffectEntity> retained, LocalScenePolicy viewPolicy)
    {
        ArgumentNullException.ThrowIfNull(retained); ArgumentNullException.ThrowIfNull(viewPolicy);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(observer, out var source) || !PlayerBusinessInterestEligible(source)
                || PublishedActor(source) is not { IsAlive: true } publishedObserver) return [];
            var players = actors.Values.Where(entry => entry.Actor.ActorId != observer.ActorId && PlayerBusinessInterestEligible(entry))
                .Select(entry => (Entity: Entity(entry), Published: PublishedActor(entry)))
                .Where(value => value.Published is { IsAlive: true }).ToDictionary(value => value.Entity.ActorId);
            var selected = LocalSceneInterestSelection.Select(players.Values.Select(value => new LocalSceneInterestCandidate(
                value.Entity.ActorId, value.Published!.Position, retained.Contains(value.Entity))), publishedObserver.Position, viewPolicy);
            return selected.Select(actorId => players[actorId].Entity).ToArray();
        }
    }

    // A caster's own native action is distinct from broadcasting a peer's
    // appearance/action. Only the captured player recipient and same current
    // lease, team and business interest can authorize this own-source exit.
    public bool OwnsFriendlyPlayerSkillAction(ScenePlayerLease observer, ScenePlayerTargetSkillEvent item,
        LocalScenePolicy viewPolicy)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            var plan = item.Plan;
            if (plan.Source != observer || item.Kind is not (SceneOrdinaryCombatEventKind.Preparing or SceneOrdinaryCombatEventKind.Started)
                || !plan.Profile.Definition.IsFriendlyTargetEffectCast
                || plan.Profile.FriendlyBusinessVisibility is not { } capture || capture.Observer != observer
                || plan.Profile.FriendlyTarget is not { } target || capture.Target != target
                || target.ActorId != plan.TargetActorId || target.Incarnation != plan.TargetIncarnation
                || !TryPlayer(observer, out var caster) || !TryControlOwner(target, out var recipient)
                || recipient!.Token != target.Incarnation || !FriendlyPlayers(caster, recipient)) return false;
            return ReadPlayerBusinessInterest(observer, capture.Interest, viewPolicy).Contains(target);
        }
    }

    private bool PlayerBusinessInterestEligible(Entry entry)
        => entry.Actor.Kind == SceneActorKind.Player && entry.Actor.ActorId is > 0 and <= int.MaxValue
            && entry.CharacterId is > 0 && entry.Token is { } token && token != Guid.Empty && entry.Actor.IsAlive
            && !mapInitializingPlayers.Contains(new(entry.Actor.ActorId, token)) && !MapActorRetiring(entry);
}
