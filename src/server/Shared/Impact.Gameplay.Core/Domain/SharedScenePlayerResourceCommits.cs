namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record PlayerResourceScope(Entry Player, int ThreadId)
    {
        internal SceneKnownEnchantState? Enchants { get; init; }
        internal SceneBuffRemovalCommit? BuffRemoval { get; init; }
    }
    private readonly Dictionary<ScenePlayerLease, PlayerResourceScope> playerResourceScopes = new();
    private readonly Dictionary<int, ScenePlayerLease> resourceCallbackThreads = new();

    private bool PlayerResourcesPending(ScenePlayerLease lease) => playerResourceScopes.ContainsKey(lease)
        || TryPlayer(lease, out var reservedPlayer) && ActorReserved(reservedPlayer)
        || TryPlayer(lease, out var player) && player.MemoryCommitFaulted
        || pendingDurablePublications.ContainsKey(lease) || pendingChargeCleanups.ContainsKey(lease)
        || pendingCastEffectCleanups.ContainsKey(lease) || PlayerEffectsReserved(lease);
    private bool PlayerEffectsReserved(ScenePlayerLease lease)
        => combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime)
            && runtime.IsOwnerReserved(new(lease.ActorId, lease.Token));
    private bool OwnsPlayerResourceCallback(ScenePlayerLease lease) =>
        resourceCallbackThreads.TryGetValue(Environment.CurrentManagedThreadId, out var owner) && owner == lease;

    // Called only from a single scene-gate scope. The reservation protects this
    // player's resource phases, not other players or incoming damage. Callbacks
    // retain their existing owner/expected-gear/transaction checks. Reentry is
    // limited to the explicit read-only profile projection/preflight APIs.
    private T RunPlayerResourceCommit<T>(ScenePlayerLease lease, Entry player, Func<T> commit, bool combatResource = false,
        SceneBuffRemovalCommit? buffRemoval = null, bool ownsEffectReservation = false)
    {
        RequireNoHealthTransaction();
        if (!Monitor.IsEntered(gate) || playerResourceScopes.ContainsKey(lease) || pendingDurablePublications.ContainsKey(lease)
            || !ownsEffectReservation && PlayerEffectsReserved(lease))
            throw new InvalidOperationException("Player resources require an exclusive qualified reservation.");
        var thread = Environment.CurrentManagedThreadId;
        playerResourceScopes.Add(lease, new(player, thread)
        {
            BuffRemoval = buffRemoval,
            Enchants = player.KnownEnchants.Freeze()
        });
        resourceCallbackThreads.Add(thread, lease);
        Monitor.Exit(gate);
        try
        {
            // A recursively held scene gate would defeat the isolation. Reject
            // it before committing anything. Live HP remains scene-owned.
            if (Monitor.IsEntered(gate))
                throw new InvalidOperationException("Resource persistence cannot run under a recursive scene gate.");
            return commit();
        }
        finally
        {
            Monitor.Enter(gate);
            resourceCallbackThreads.Remove(thread);
            playerResourceScopes.Remove(lease);
        }
    }

    private bool StillOwnsResourcePlayer(ScenePlayerLease lease, Entry player) =>
        TryPlayer(lease, out var current) && ReferenceEquals(current, player);

    // Ordinary strict progress/health receipts reserve only their role. Storage
    // runs outside the world gate; incoming damage and all other players continue.
    // Buff consumption captures instance identities and rebases after storage.
    private bool TryCommitPlayerDurableState<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist, out SceneHealthCommit<T>? commit,
        IReadOnlyList<uint>? removeCombatEffects = null, bool growth = true)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); commit = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            var captured = player.Actor;
            var removal = PreparePlayerBuffRemoval(player, lease, removeCombatEffects);
            var percent = playerFury.TryGetValue(lease, out var owner) ? owner.CommittedAttackPercent : 0;
            var saved = RunPlayerResourceCommit(lease, player, () =>
            {
                try
                {
                    var receipt = persist(captured, percent);
                    if (removal.Authority is { Authorized: false })
                        throw new InvalidDataException("Persistence did not authorize its prepared Buff removal before committing.");
                    return receipt;
                }
                finally { removal.Authority?.Close(); }
            }, buffRemoval: removal.Authority);
            if (saved.MaxHp == 0 || saved.CurrentHp > saved.MaxHp
                || saved.CommittedProfile is { } validated && (validated.CurrentHp != saved.CurrentHp || validated.MaxHp != saved.MaxHp))
                throw new InvalidDataException("Durable scene receipt contains invalid HP bounds or disagrees with its profile.");
            if (!StillOwnsResourcePlayer(lease, player))
            {
                // The transaction already succeeded. A detached lease must not
                // update its replacement or turn this result into a retriable failure.
                commit = new(saved.Result, new(lease.ActorId, captured.CurrentHp, captured.CurrentHp,
                    captured.MaxHp, 0, 0, version, captured.Death)) { ScenePublished = false };
                return true;
            }
            CharacterInitialProfile? applied = null;
            SceneHealthChange change = new(lease.ActorId, player.Actor.CurrentHp, player.Actor.CurrentHp,
                player.Actor.MaxHp, 0, 0, version, player.Actor.Death);
            bool Publish()
            {
                if (!TryPublishPlayerBuffRemoval(lease, removal)) return false;
                var before = player.Actor.CurrentHp;
                if (saved.CommittedProfile is { } profile)
                {
                    applied = ApplyPlayerResourceProfile(player, profile, growth);
                    var after = player.Actor.CurrentHp;
                    change = new(lease.ActorId, before, after, player.Actor.MaxHp,
                        before > after ? before - after : 0, after > before ? after - before : 0, version, player.Actor.Death);
                }
                else
                {
                    // Apply the intended HP delta to the latest life state. Damage
                    // during I/O survives; an already dead player is never revived.
                    var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : saved.MaxHp;
                    var next = before == 0 && captured.CurrentHp != 0 || saved.CurrentHp == 0 ? 0u
                        : (uint)Math.Clamp((long)before + (long)saved.CurrentHp - captured.CurrentHp, 0L, maximum);
                    change = CommitHealth(player, next, maximum, null);
                }
                return true;
            }
            var published = PublishDurablePlayerReceipt(lease, player, Publish);
            UpdateActors();
            commit = new(saved.Result, change) { AppliedProfile = applied, ScenePublished = published };
            return true;
        }
    }

    // Receipt HP describes the transaction's observation, not the latest world
    // HP. Keep damage/healing/death during I/O, rebuild the current temporary
    // attribute sources, and acknowledge no older checkpoint.
    private CharacterInitialProfile ApplyPlayerResourceProfile(Entry player, CharacterInitialProfile profile,
        bool growth = false)
    {
        var hp = player.Actor.CurrentHp;
        var leveledUp = growth && profile.Level > player.Actor.Level;
        var projected = profile with { CurrentHp = Math.Min(hp, profile.MaxHp) };
        ApplyCommittedProfile(player, projected, projected.CurrentHp, projected.MaxHp);
        var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : profile.MaxHp;
        var current = CharacterGrowthProcessor.HealthAfterGrowth(hp, maximum, leveledUp, runtimeDetached: false);
        CommitHealth(player, current, maximum, null);
        return projected with { CurrentHp = current };
    }

    // Equipment rebuilds keep the original persistence callback and atomic
    // transaction, while only their capture/publication holds the scene gate.
    public bool TryCommitPlayerEquipment<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist, out SceneHealthCommit<T>? commit)
    {
        ArgumentNullException.ThrowIfNull(persist);
        return TryCommitPlayerDurableState(lease, (actor, percent) =>
        {
            var saved = persist(actor, percent);
            if (saved.CommittedProfile is null)
                throw new InvalidDataException("Equipment persistence must return its qualified committed profile.");
            return saved;
        }, out commit, growth: false);
    }
}
