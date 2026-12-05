namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record PreparedPlayerBuffRemoval(CombatEffectEntity Owner, Guid[] Instances,
        SceneBuffRemovalCommit? Authority);
    private sealed record DurablePlayerPublication(Entry Player, Func<bool> Publish, IDisposable? Cleanup);
    private readonly Dictionary<ScenePlayerLease, DurablePlayerPublication> pendingDurablePublications = new();

    private PreparedPlayerBuffRemoval PreparePlayerBuffRemoval(Entry player, ScenePlayerLease lease,
        IReadOnlyList<uint>? removeIds, bool authorize = true)
    {
        var ids = removeIds?.Distinct().ToArray() ?? [];
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        if (ids.Length == 0) return new(owner, [], null);
        if (ids.Contains(0u) || !player.KnownEnchants.IsComplete)
            throw new InvalidDataException("Buff recycling requires known current effect identities and counts.");
        Guid[] instances = [];
        if (combatEffectOwners.TryGetValue(owner, out var runtime))
        {
            var current = runtime.Snapshot(owner);
            foreach (var id in ids)
                if (player.KnownEnchants.Stacks.GetValueOrDefault(id)
                    != current.Where(e => e.Definition.EffectId == id).Sum(e => (int)e.Stack))
                    throw new InvalidDataException($"Buff effect={id}: recycling owner is not the common runtime.");
            instances = current.Where(e => ids.Contains(e.Definition.EffectId)).Select(e => e.InstanceId).ToArray();
            var proposal = runtime.PrepareInstanceRemoval(owner, instances);
            if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal))
                throw new InvalidDataException("Buff recycling proposal or owner baseline is unqualified.");
            _ = PrepareCombatBuffPublication(proposal);
        }
        else if (ids.Any(id => player.KnownEnchants.Stacks.GetValueOrDefault(id) != 0))
            throw new InvalidDataException("Buff recycling runtime owner is unavailable.");
        return new(owner, instances, authorize ? new(lease, player.CharacterId!.Value, ids) : null);
    }

    private bool TryPublishPlayerBuffRemoval(ScenePlayerLease lease, PreparedPlayerBuffRemoval removal)
    {
        if (removal.Instances.Length == 0 || !combatEffectOwners.TryGetValue(removal.Owner, out var runtime)) return true;
        if (!runtime.Snapshot(removal.Owner).Any(e => removal.Instances.Contains(e.InstanceId))) return true;
        // Never publish the pre-I/O whole-graph snapshot: other owners, expiry
        // and incoming grants have continued. Rebase only captured instances.
        var proposal = runtime.PrepareInstanceRemoval(removal.Owner, removal.Instances);
        if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal)) return false;
        var notifications = PrepareCombatBuffPublication(proposal);
        if (!TryCommitCombatEffects(proposal, () => { }, mayCommitHealth: false)) return false;
        foreach (var affected in proposal.ProposedKnownStates.Keys)
            if (TryControlOwner(affected, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![affected];
        ApplyCommittedCombatEffectControls(proposal);
        ApplyCommittedCombatBuffs(notifications);
        return true;
    }

    private bool PublishDurablePlayerReceipt(ScenePlayerLease lease, Entry player, Func<bool> publish, IDisposable? cleanup = null)
    {
        try { if (publish()) { cleanup?.Dispose(); return true; } }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
        {
            combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                "durable-player-publication-pending: " + error.Message));
            while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
        }
        // The durable operation already succeeded. Retry only publication;
        // block this role's next resource mutation, never repeat storage.
        pendingDurablePublications[lease] = new(player, publish, cleanup);
        return false;
    }

    private void DiscardDurablePlayerPublication(ScenePlayerLease lease)
    {
        if (pendingDurablePublications.Remove(lease, out var pending)) pending.Cleanup?.Dispose();
    }

    private void RetryDurablePlayerPublications(ScenePlayerLease? retiringOwner = null)
    {
        foreach (var (lease, pending) in pendingDurablePublications.ToArray())
        {
            if (retiringOwner is { } owner && lease != owner) continue;
            if (!StillOwnsResourcePlayer(lease, pending.Player)) { DiscardDurablePlayerPublication(lease); continue; }
            if (PublishDurablePlayerReceipt(lease, pending.Player, pending.Publish, pending.Cleanup)) pendingDurablePublications.Remove(lease);
        }
    }
}
