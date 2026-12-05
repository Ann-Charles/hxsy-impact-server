using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private SceneBuffRemovalCommit? activeBuffRemoval;

    // Only the synchronous durable callback may obtain the prepared removal
    // authority. CaptureCommittedPlayerEnchants still returns the pre-removal facts.
    public SceneBuffRemovalCommit? CaptureCommittedPlayerBuffRemoval(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if ((!healthTransactionInProgress && !OwnsPlayerResourceCallback(lease)) || !TryPlayer(lease, out _))
                throw new InvalidDataException("Buff removal authority requires the live persistence scope.");
            if (OwnsPlayerResourceCallback(lease) && playerResourceScopes.TryGetValue(lease, out var scope))
                return scope.BuffRemoval;
            return activeBuffRemoval?.Lease == lease ? activeBuffRemoval : null;
        }
    }

    private bool PersistPlayerHealthWithBuffRemoval<T>(Entry player, ScenePlayerLease lease,
        Func<SharedSceneActor, ScenePersistedHealth<T>> persist, IReadOnlyList<uint>? removeIds,
        out ScenePersistedHealth<T>? persisted, bool authorizeRemoval = true)
    {
        // Memory-only producers keep atomic graph publication under the gate,
        // sharing the same identity/producer qualification as durable producers.
        var removal = PreparePlayerBuffRemoval(player, lease, removeIds, authorizeRemoval);
        var authority = removal.Authority;
        CandidateEffectBatchProposal? proposal = null;
        IReadOnlyList<CurrentEffectBuffNotification> notifications = [];
        if (removal.Instances.Length != 0 && combatEffectOwners.TryGetValue(removal.Owner, out var runtime))
        {
            proposal = runtime.PrepareInstanceRemoval(removal.Owner, removal.Instances);
            notifications = PrepareCombatBuffPublication(proposal);
        }
        ScenePersistedHealth<T>? saved = null;
        void Persist()
        {
            healthTransactionInProgress = true; activeBuffRemoval = authority;
            try
            {
                saved = persist(player.Actor);
                // Contract: authorize the exact effects BEFORE the durable
                // commit, just as the profile is validated before commit.
                if (authority is { Authorized: false })
                    throw new InvalidDataException("Persistence did not authorize its prepared Buff removal before committing.");
            }
            finally { authority?.Close(); activeBuffRemoval = null; healthTransactionInProgress = false; }
        }
        var committed = proposal is null || TryCommitCombatEffects(proposal, Persist);
        if (proposal is null) Persist();
        if (committed && proposal is not null)
        {
            foreach (var affected in proposal.ProposedKnownStates.Keys)
                if (TryControlOwner(affected, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![affected];
            ApplyCommittedCombatEffectControls(proposal);
            ApplyCommittedCombatBuffs(notifications);
        }
        persisted = saved;
        return committed;
    }
}
