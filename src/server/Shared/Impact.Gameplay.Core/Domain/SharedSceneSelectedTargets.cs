using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed record SceneSelectedTarget(CombatEffectEntity Target, long Generation);

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<ScenePlayerLease, SceneSelectedTarget> playerSummonTargets = new();
    private readonly Dictionary<ScenePlayerLease, IReadOnlySet<CombatEffectEntity>> playerSelectedTargetInterest = new();
    private long playerSelectedTargetGeneration;

    // Trusted world callers still share the same selection. A connected view's
    // last successfully published membership, when present, remains mandatory.
    public void SetPlayerSummonTarget(ScenePlayerLease owner, uint target)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            SetPlayerSelectedTargetCore(owner, target);
        }
    }

    public void SetPlayerSummonTarget(ScenePlayerLease owner, uint target,
        IReadOnlySet<CombatEffectEntity> publishedInterest)
    {
        ArgumentNullException.ThrowIfNull(publishedInterest);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(owner, out _)) { RetirePlayerTargetSelectionOwnerCore(owner); return; }
            var reportedInterest = publishedInterest.ToFrozenSet();
            // The input read can precede a newer successful view removal.
            // Never roll that synchronized membership back to its old set.
            playerSelectedTargetInterest.TryAdd(owner, reportedInterest);
            if (target != 0 && (!actors.TryGetValue(target, out var entry) || !reportedInterest.Contains(Entity(entry))))
            { ClearPlayerSelectedTargetCore(owner); return; }
            SetPlayerSelectedTargetCore(owner, target);
        }
    }

    // The view calls this only after native birth/removal publication. It never
    // lends the world its mutable view state or requires a world-to-view lock.
    public void UpdatePlayerSelectedTargetInterest(ScenePlayerLease owner,
        IReadOnlySet<CombatEffectEntity> publishedInterest)
    {
        ArgumentNullException.ThrowIfNull(publishedInterest);
        lock (gate)
        {
            if (!TryPlayer(owner, out _)) { RetirePlayerTargetSelectionOwnerCore(owner); return; }
            playerSelectedTargetInterest[owner] = publishedInterest.ToFrozenSet();
            TryResolvePlayerSelectedTargetCore(owner, out _, out _, out _);
        }
    }

    public bool TryReadPlayerSelectedTarget(ScenePlayerLease owner,
        [NotNullWhen(true)] out SceneSelectedTarget? selection)
    {
        lock (gate) return TryResolvePlayerSelectedTargetCore(owner, out selection, out _, out _);
    }

    public bool IsPlayerSelectedTargetCurrent(ScenePlayerLease owner, SceneSelectedTarget expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        lock (gate) return TryValidatePlayerSelectedTargetCore(owner, expected, out _, out _);
    }

    private void SetPlayerSelectedTargetCore(ScenePlayerLease owner, uint target)
    {
        if (!TryPlayer(owner, out var player)) { RetirePlayerTargetSelectionOwnerCore(owner); return; }
        if (!player.Actor.IsAlive || MapActorRetiring(player) || mapInitializingPlayers.Contains(owner))
        { ClearPlayerSelectedTargetCore(owner); return; }
        if (target == 0 || !actors.TryGetValue(target, out var entry)
            || !PlayerSelectedTargetEligibleCore(owner, entry, out _))
        { ClearPlayerSelectedTargetCore(owner); return; }
        var entity = Entity(entry);
        if (playerSummonTargets.TryGetValue(owner, out var current) && current.Target == entity) return;
        playerSummonTargets[owner] = new(entity, checked(++playerSelectedTargetGeneration));
    }

    private bool PlayerSelectedTargetEligibleCore(ScenePlayerLease owner, Entry target, out string? reason)
    {
        reason = !target.Actor.IsAlive ? "selected-target-dead"
            : !target.Actor.IsOffensiveTarget ? "selected-target-not-offensive"
            : MapActorRetiring(target) ? "selected-target-retiring"
            : PublishedActor(target) is null ? "selected-target-unpublished"
            : target.Token is { } token && mapInitializingPlayers.Contains(new(target.Actor.ActorId, token))
                ? "selected-target-initializing"
            : playerSelectedTargetInterest.TryGetValue(owner, out var interest) && !interest.Contains(Entity(target))
                ? "selected-target-outside-published-interest" : null;
        return reason is null;
    }

    private bool TryResolvePlayerSelectedTargetCore(ScenePlayerLease owner,
        [NotNullWhen(true)] out SceneSelectedTarget? selection, [NotNullWhen(true)] out Entry? target,
        out string? reason)
    {
        selection = null; target = null;
        if (!TryPlayer(owner, out var player))
        {
            RetirePlayerTargetSelectionOwnerCore(owner);
            reason = "selected-target-owner-unavailable"; return false;
        }
        if (!player.Actor.IsAlive || MapActorRetiring(player) || mapInitializingPlayers.Contains(owner))
        {
            ClearPlayerSelectedTargetCore(owner);
            reason = "selected-target-owner-unavailable"; return false;
        }
        if (!playerSummonTargets.TryGetValue(owner, out var current))
        { reason = "selected-target-unavailable"; return false; }
        if (!TryControlOwner(current.Target, out var resolved))
        {
            ClearPlayerSelectedTargetCore(owner);
            reason = "selected-target-identity-changed"; return false;
        }
        if (!PlayerSelectedTargetEligibleCore(owner, resolved!, out reason))
        { ClearPlayerSelectedTargetCore(owner); return false; }
        selection = current; target = resolved!; reason = null; return true;
    }

    private bool TryValidatePlayerSelectedTargetCore(ScenePlayerLease owner, SceneSelectedTarget expected,
        [NotNullWhen(true)] out Entry? target, out string? reason)
    {
        if (!TryResolvePlayerSelectedTargetCore(owner, out var current, out target, out reason)) return false;
        if (current == expected) return true;
        target = null; reason = "selected-target-selection-changed"; return false;
    }

    private void ClearPlayerSelectedTargetCore(ScenePlayerLease owner)
    {
        if (!playerSummonTargets.ContainsKey(owner)) return;
        checked { playerSelectedTargetGeneration++; }
        playerSummonTargets.Remove(owner);
    }

    private void RetirePlayerTargetSelectionOwnerCore(ScenePlayerLease owner)
    {
        ClearPlayerSelectedTargetCore(owner);
        playerSelectedTargetInterest.Remove(owner);
        var entity = new CombatEffectEntity(owner.ActorId, owner.Token);
        foreach (var lease in playerSummonTargets.Where(pair => pair.Value.Target == entity).Select(pair => pair.Key).ToArray())
            ClearPlayerSelectedTargetCore(lease);
    }

    private void PrunePlayerSelectedTargetsCore()
    {
        foreach (var owner in playerSummonTargets.Keys.ToArray())
            TryResolvePlayerSelectedTargetCore(owner, out _, out _, out _);
        foreach (var owner in playerSelectedTargetInterest.Keys.Where(owner => !TryPlayer(owner, out _)).ToArray())
            RetirePlayerTargetSelectionOwnerCore(owner);
    }
}
