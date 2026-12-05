using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Self item Once outcomes, cooldown/consumption and lasting roots belong
    // to one role proposal. Actual roots are captured from this fixed effect
    // graph and are excluded from the separate transient event producer.
    public bool TryCommitMemoryItemEffectState(ScenePlayerLease lease, CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffBinding> bindings,
        Action<SharedSceneActor, IReadOnlyList<ItemSceneEventReference>, Action<Action>> acceptOwner)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(acceptOwner);
        var self = new CombatEffectEntity(lease.ActorId, lease.Token);
        if (proposal.Result.WorldActions.Any(a => a.Command is CandidateEffectSceneEventCommand && (a.Caster != self || a.Target != self))
            || proposal.Result.Transitions.Any(t => t.Owner != self)) return false;
        var roots = proposal.Result.WorldActions.Where(a => a.Command is CandidateEffectSceneEventCommand)
            .Select(a => (CandidateEffectSceneEventCommand)a.Command)
            .Select(c => new ItemSceneEventReference(c.MapId, c.EventId)).ToArray();
        SharedSceneActor captured;
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player) || !player.Actor.IsAlive
                || !player.CombatControls.IsComplete || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0)
                return false;
            captured = player.Actor;
        }
        // The core captures its own current owner and can release its one scene
        // gate for the role's pure calculation; do not hold a recursive gate.
        return TryCommitCombatEffectStateCore(proposal, bindings, null, sceneEventsPersisted: true,
            advanceActors: false, memoryOwner: lease, memoryItem: true,
            acceptMemory: commitScene => acceptOwner(captured, Array.AsReadOnly(roots), commitScene));
    }

    public bool TryCheckpointPlayerMemoryItemEffects(ScenePlayerLease lease, long knownRevision,
        Action<IReadOnlyList<CandidateCombatEffectInstance>, TimeSpan, long, Action<Action>> acceptOwner)
    {
        ArgumentNullException.ThrowIfNull(acceptOwner);
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)
                || !combatEffectOwners.TryGetValue(owner, out var runtime)) return false;
            var revision = runtime.PersistentRevision(owner);
            if (revision == knownRevision) return true;
            var instances = runtime.PersistentSnapshot(owner);
            var capturedElapsed = elapsed;
            return AcceptMemoryItemLifecycle(lease, player, "item-effect-checkpoint",
                commitScene => acceptOwner(instances, capturedElapsed, revision, commitScene),
                validate: () => combatEffectOwners.TryGetValue(owner, out var current)
                    && ReferenceEquals(current, runtime) && current.PersistentRevision(owner) == revision);
        }
    }

    public bool TryCheckpointProducedPlayerMemoryEvents(ScenePlayerLease lease,
        Action<IReadOnlyList<ItemSceneEventReference>, Action<Action>> acceptOwner)
    {
        ArgumentNullException.ThrowIfNull(acceptOwner);
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)
                || !producedPlayerEvents.TryGetValue(lease, out var pending) || pending.Count == 0) return false;
            var captured = Array.AsReadOnly(pending.ToArray());
            return AcceptMemoryItemLifecycle(lease, player, "produced-event-checkpoint",
                commitScene => acceptOwner(captured, commitScene),
                install: () => pending.RemoveRange(0, captured.Count),
                validate: () => producedPlayerEvents.TryGetValue(lease, out var current)
                    && ReferenceEquals(current, pending) && pending.Count >= captured.Count
                    && pending.Take(captured.Count).SequenceEqual(captured));
        }
    }

    private bool AcceptMemoryItemLifecycle(ScenePlayerLease lease, Entry player, string kind,
        Action<Action<Action>> acceptOwner, Action? install = null, Func<bool>? validate = null)
    {
        using var authority = PrepareMemoryCommit(lease, player, kind, attributes: false,
            requiresAlive: false, itemControl: false, acceptAssets =>
        {
            acceptAssets(); install?.Invoke();
        }, validate);
        try
        {
            RunPlayerResourceCommit(lease, player, () =>
            {
                using var memory = SceneMemoryProfileCommit.EnterOperation();
                acceptOwner(authority.CommitAssetProposal);
                return true;
            });
        }
        catch (SceneMemoryCommitRejectedException) when (!authority.AcceptanceStarted) { return false; }
        if (authority.State != SceneMemoryCommitState.Committed)
            throw new InvalidOperationException("The memory item lifecycle owner did not accept its proposal.");
        return true;
    }
}
