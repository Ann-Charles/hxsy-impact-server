namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public bool TrySetPlayerMount(ScenePlayerLease lease, SceneMountSource? source, uint nodeType, out string? diagnostic)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            diagnostic = "mount-owner-busy-or-unavailable";
            if (!TryPlayer(lease, out var player) || PlayerResourcesPending(lease) || ActorClockReserved(player)) return false;
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            if (!combatEffectOwners.TryGetValue(owner, out var runtime)) return false;
            if (source is null) return RemoveMountCore(lease, player, runtime, out diagnostic);
            diagnostic = "mount-owner-dead-loading-or-controlled";
            if (!player.Actor.IsAlive || !player.CombatControls.IsComplete || playerGathering.ContainsKey(lease)
                || playerTargetSkills.ContainsKey(lease) || playerOrdinaryAttacks.ContainsKey(lease)
                || player.ActiveAirMotion is { } flight && flight.Until > elapsed
                || player.NativeFloatUntil > elapsed || player.ForcedMoveUntil > elapsed
                || ((runtime.ProfessionResource(owner)?.Forms ?? 0) & 2) != 0
                || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoMove) != 0
                || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0) return false;
            if (elapsed < player.MountInputReadyAt) { diagnostic = "mount-input-cooldown"; return false; }
            if (source.ExpiresUtcSeconds != 0 && source.ExpiresUtcSeconds <= (epochUtc + elapsed).ToUnixTimeSeconds())
            { diagnostic = "mount-item-expired"; return false; }
            if (!MountAllowed(source.Definition, nodeType, PlayerInCombat(lease)))
            { diagnostic = "mount-combat-or-node-restriction"; return false; }
            if (player.Actor.Mount is { } mounted)
            {
                diagnostic = mounted.Source.InstanceId == source.InstanceId ? null : "mount-already-active";
                return diagnostic is null;
            }
            var previous = player.MountSource;
            player.MountSource = source;
            try
            {
                var proposal = runtime.PrepareBatch([new(source.Definition.EffectId, owner, owner, player.Actor.Level, 1, -2)
                    { EquippedRideQualified = true }], elapsed);
                if (!proposal.Result.Accepted || proposal.Result.Outcomes.Any(o => !o.Accepted || o.Suppressed)
                    || !TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
                { diagnostic = proposal.Result.Reason ?? "mount-complete-effect-commit-refused"; return false; }
                if (player.Actor.IsSitting) { player.Actor = player.Actor with { IsSitting = false }; version++; }
                player.MountInputReadyAt = elapsed + TimeSpan.FromSeconds(1);
                diagnostic = null;
                return true;
            }
            finally { if (player.Actor.Mount?.Source != source) player.MountSource = previous; }
        }
    }

    private static bool MountAllowed(MountDefinition definition, uint nodeType, bool inCombat)
        => !definition.Restrictions.Any(value => value switch
        {
            3 => inCombat,
            4 => nodeType is 3 or 8 or 13 or 14,
            5 => nodeType is 4 or 5 or 10,
            6 => nodeType is 1 or 2,
            7 => nodeType == 9, 8 => nodeType == 7, 9 => nodeType == 6,
            _ => false // Current client restriction switch ignores reserved1/2.
        });

    private bool RemoveMountCore(ScenePlayerLease lease, Entry player, CandidateCombatEffectRuntime runtime, out string? diagnostic)
    {
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        if (runtime.ReadRide(owner) is not { } active) { player.MountSource = null; diagnostic = null; return true; }
        var removal = runtime.PrepareInstanceRemoval(owner, [active.Instance.InstanceId]);
        var accepted = removal.Result.Accepted && TryCommitCombatEffectStateCore(removal, null, null, false, advanceActors: false);
        diagnostic = accepted ? null : "mount-removal-unavailable";
        return accepted;
    }

    // Runtime membership is the lifetime truth; models do not keep a second
    // bool/expiry clock. Called by the common effect commit for changed owners.
    private void SynchronizeMountState(CombatEffectEntity owner, CandidateCombatEffectRuntime runtime)
    {
        if (!TryControlOwner(owner, out var player) || player!.Actor.Kind != SceneActorKind.Player) return;
        var active = runtime.ReadRide(owner);
        var state = active is { } ride && player.MountSource is { } source
            && source.Definition.EffectId == ride.Instance.Definition.EffectId
            ? new SceneMountState(source, ride.Instance.InstanceId, ride.Ride) : null;
        if (player.Actor.Mount != state) { player.Actor = player.Actor with { Mount = state }; version++; }
        if (state is null) player.MountSource = null;
    }

    public void DismountForCombat(ScenePlayerLease lease)
    {
        lock (gate)
            if (TryPlayer(lease, out var player) && !ActorClockReserved(player))
            {
                if (player.Actor.IsSitting) { player.Actor = player.Actor with { IsSitting = false }; version++; }
                if (player.MountSource?.Definition.Restrictions.Contains(3u) == true
                    && combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime))
                    if (!RemoveMountCore(lease, player, runtime, out var diagnostic)) throw new InvalidDataException(diagnostic);
            }
    }

    public bool TrySetPlayerSitting(ScenePlayerLease lease, bool sitting, out string? diagnostic)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            diagnostic = "sit-owner-unavailable";
            if (!TryPlayer(lease, out var player) || ActorClockReserved(player) || !player.Actor.IsAlive) return false;
            if (!sitting)
            {
                if (player.Actor.IsSitting) { player.Actor = player.Actor with { IsSitting = false }; version++; }
                diagnostic = null;
                return true;
            }
            if (PlayerInCombat(lease)) { diagnostic = "sit-in-combat"; return false; }
            if (player.Actor.Mount is not null) { diagnostic = "sit-while-mounted"; return false; }
            if (playerGathering.ContainsKey(lease) || playerTargetSkills.ContainsKey(lease)
                || playerOrdinaryAttacks.ContainsKey(lease)
                || player.ActiveAirMotion is { } flight && flight.Until > elapsed
                || player.NativeFloatUntil > elapsed || player.ForcedMoveUntil > elapsed)
            { diagnostic = "sit-action-active"; return false; }
            if (!player.Actor.IsSitting) { player.Actor = player.Actor with { IsSitting = true }; version++; }
            diagnostic = null;
            return true;
        }
    }

    public bool ClearPlayerSitting(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player) || !player.Actor.IsSitting) return false;
            player.Actor = player.Actor with { IsSitting = false };
            version++;
            return true;
        }
    }

    private void AdvanceMountLifecycles()
    {
        foreach (var player in actors.Values.Where(p => p.MountSource is not null && p.Token.HasValue).ToArray())
        {
            if (ActorClockReserved(player)) continue;
            var source = player.MountSource!;
            var lease = new ScenePlayerLease(player.Actor.ActorId, player.Token!.Value);
            // Combat uses the existing authoritative engagement observation.
            // Avoid the compatibility on-demand clock while already in a Tick.
            var combat = PlayerInCombat(lease);
            if (!player.Actor.IsAlive || source.ExpiresUtcSeconds != 0 && source.ExpiresUtcSeconds <= (epochUtc + elapsed).ToUnixTimeSeconds()
                || combat && source.Definition.Restrictions.Contains(3u))
                if (combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime))
                    _ = RemoveMountCore(lease, player, runtime, out _);
        }
    }

    public SceneMapPreparedMountRemoval? PrepareMapMountEquipment(SceneMapActionReservation reservation, InventoryItem? equipped)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                RequireMapBusinessOwner(reservation.Source, out var player);
                if (player.MountSource is not { } source || equipped is { } item && item.InstanceId == source.InstanceId
                    && item.TemplateId == source.Definition.TemplateId && item.ExpiresUtcSeconds == source.ExpiresUtcSeconds) return null;
                var owner = new CombatEffectEntity(reservation.Source.ActorId, reservation.Source.Token);
                if (!combatEffectOwners.TryGetValue(owner, out var runtime) || runtime.ReadRide(owner) is not { } active) return null;
                return new SceneMapPreparedMountRemoval(
                    PrepareMapEffectBatch(reservation, runtime.PrepareInstanceRemoval(owner, [active.Instance.InstanceId])),
                    owner, active.Instance.InstanceId);
            }
        });

    public void ValidateMapMountEquipment(SceneMapPreparedMountRemoval removal) => ValidateMapEffectBatch(removal.Before);

    public void InstallMapMountEquipment(SceneMapPreparedMountRemoval removal)
    {
        lock (gate)
        {
            var before = removal.Before;
            if (before.Scene != this || before.Root != executingMapReservation || removal.Installed)
                throw new InvalidDataException("mount-removal-changed-original-reservation");
            // Rebase the captured instance removal, not the old whole-owner
            // image. A class/item/profile cut in this same root may have changed
            // other effects or already removed it. Newly granted instances survive.
            // Qualified mounts contain only2134/2051, so this cannot reroll or
            // execute an End child, cost or persistence operation after commit.
            var proposal = before.Original.Runtime.PrepareInstanceRemoval(removal.Owner, [removal.Instance]);
            if (!proposal.Result.Accepted || !TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
                throw new InvalidDataException("mount-exact-instance-removal-unavailable");
            removal.Installed = true;
        }
    }
}
