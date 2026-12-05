namespace Impact.Server.Domain;

// Single-use, synchronous scene capability. It never authorizes persistence:
// business database entry checks IsActive before acquiring any connection.
public sealed class SceneMemoryProfileCommit
{
    [ThreadStatic] private static int activeDepth;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Func<CharacterInitialProfile, IReadOnlyList<uint>?, uint> project;
    private readonly Action<CharacterInitialProfile, Action, IReadOnlyList<uint>?> commit;
    private readonly SceneMemoryCommitAuthority authority;
    private bool active = true;
    private bool committing;
    private bool invoked;
    internal static bool IsActive => activeDepth != 0;
    internal bool Committed { get; private set; }
    internal CharacterInitialProfile? AcceptedProfile { get; private set; }
    public SceneMemoryCommitIdentity Identity => authority.Identity;
    public SceneMemoryCommitReceipt? Receipt => authority.Receipt;

    // Shared by profile and effect-only memory owner commits.
    internal static IDisposable EnterOperation() => new OperationScope();
    private sealed class OperationScope : IDisposable
    {
        private readonly int thread = Environment.CurrentManagedThreadId;
        private bool closed;
        internal OperationScope() => activeDepth++;
        public void Dispose()
        {
            if (closed) return;
            if (thread != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("Scene memory operation thread differs.");
            closed = true; activeDepth--;
        }
    }

    internal SceneMemoryProfileCommit(Func<CharacterInitialProfile, IReadOnlyList<uint>?, uint> project,
        Action<CharacterInitialProfile, Action, IReadOnlyList<uint>?> commit, SceneMemoryCommitAuthority authority)
    {
        this.project = project; this.commit = commit; this.authority = authority; activeDepth++;
    }
    private void RequireActive()
    {
        if (!active || thread != Environment.CurrentManagedThreadId || invoked || Committed || committing)
            throw new InvalidOperationException("Memory profile capability is closed, reused or owned by another thread.");
    }
    public uint ProjectCurrentHp(CharacterInitialProfile proposed)
        => ProjectCurrentHp(proposed, null);
    public uint ProjectCurrentHp(CharacterInitialProfile proposed, IReadOnlyList<uint>? removeEffects)
    { RequireActive(); return project(proposed, removeEffects); }
    public void Commit(CharacterInitialProfile proposed, Action acceptAssets, IReadOnlyList<uint>? removeEffects = null)
    {
        RequireActive(); ArgumentNullException.ThrowIfNull(acceptAssets);
        invoked = true; committing = true;
        try
        {
            commit(proposed, acceptAssets, removeEffects);
            AcceptedProfile = proposed; Committed = true;
        }
        finally { committing = false; }
    }
    internal void Close()
    {
        if (!active) return;
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Memory profile capability thread differs.");
        active = false; activeDepth--;
    }
}

public sealed partial class SharedSceneInstance
{
    // Capture/reserve one player, calculate outside the scene, then try the
    // common scene/role commit. Factory/effect precompilation keeps its trusted
    // atomic path for now; it does not authorize SQL or wait for another gate.
    public bool TryCommitPlayerMemoryEquipment<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, float, SceneMemoryProfileCommit, ScenePersistedHealth<T>> accept,
        out SceneHealthCommit<T>? commit, bool growth = false, bool resetFury = false, bool restoreLivingHealth = false)
    {
        ArgumentNullException.ThrowIfNull(accept);
        lock (gate)
        {
            RequireNoHealthTransaction(); commit = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            var captured = player.Actor;
            var percent = playerFury.TryGetValue(lease, out var fury) ? fury.CommittedAttackPercent : 0;
            if (resetFury && fury is not null)
            {
                _ = checked(fury.AttributeRevision + 1);
                _ = checked(playerFurySequence + 2);
            }
            CharacterInitialProfile? applied = null;
            SceneHealthChange? change = null;
            CharacterInitialProfile? pendingProfile = null;
            IReadOnlyList<uint>? pendingRemovals = null;
            using var authority = PrepareMemoryCommit(lease, player, growth ? "growth-profile" : "equipment-profile",
                attributes: true, requiresAlive: false, itemControl: false, acceptAssets =>
            {
                var proposed = pendingProfile ?? throw new InvalidOperationException("The exact memory profile was not prepared.");
                _ = PreviewMemoryProfile(player, proposed, lease, pendingRemovals, resetFury);
                if (resetFury && fury is not null)
                { _ = checked(fury.AttributeRevision + 1); _ = checked(playerFurySequence + 2); }
                CommitMemoryProfileAttributes(player, lease, proposed, acceptAssets, pendingRemovals, resetFury);
                // Incoming damage may continue during role calculation, and
                // Buff recycling may commit End/child health in this same cut.
                // Merge after both: the latest dead state must stay dead.
                var before = player.Actor.CurrentHp;
                ApplyCommittedProfile(player, proposed, proposed.CurrentHp, proposed.MaxHp, attributesPrepared: true);
                var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : proposed.MaxHp;
                var hp = restoreLivingHealth && before > 0 ? maximum
                    : CharacterGrowthProcessor.HealthAfterGrowth(before, maximum,
                        growth && proposed.Level > captured.Level, runtimeDetached: false);
                change = CommitHealth(player, hp, maximum, null);
                applied = proposed with { CurrentHp = hp, MaxHp = maximum };
                if (resetFury && fury is not null) PublishMemoryFuryReset(lease, fury, applied);
            });
            var scope = new SceneMemoryProfileCommit((proposed, removeEffects) =>
                ReadPreparedMemoryProfile(authority.Identity, player, () =>
                {
                    var maximum = PreviewMemoryProfile(player,
                        proposed with { CurrentHp = Math.Min(proposed.CurrentHp, proposed.MaxHp) },
                        lease, removeEffects, resetFury);
                    return Math.Min(player.Actor.CurrentHp, Math.Min(maximum, proposed.MaxHp));
                }), (proposed, acceptAssets, removeEffects) =>
            {
                pendingProfile = proposed;
                pendingRemovals = removeEffects is null ? null : Array.AsReadOnly(removeEffects.ToArray());
                authority.CommitAssetProposal(acceptAssets);
            }, authority);
            ScenePersistedHealth<T> accepted;
            try { accepted = RunPlayerResourceCommit(lease, player, () => accept(captured, percent, scope)); }
            catch (SceneMemoryCommitRejectedException) when (!authority.AcceptanceStarted) { return false; }
            finally { scope.Close(); }
            if (!scope.Committed || accepted.CommittedProfile is null || scope.AcceptedProfile != accepted.CommittedProfile
                || accepted.CurrentHp != accepted.CommittedProfile.CurrentHp || accepted.MaxHp != accepted.CommittedProfile.MaxHp)
            {
                if (authority.AcceptanceStarted) player.MemoryCommitFaulted = true;
                throw new InvalidDataException("Memory equipment receipt did not use its exact single-use scene commit.");
            }
            commit = new(accepted.Result, change!) { AppliedProfile = applied, CommonCommit = authority.Receipt };
            return true;
        }
    }

    private uint PreviewMemoryProfile(Entry player, CharacterInitialProfile proposed, ScenePlayerLease lease,
        IReadOnlyList<uint>? removeEffects, bool resetFury = false)
    {
        if (proposed.Level == 0 || proposed.MaxHp == 0 || proposed.CurrentHp > proposed.MaxHp)
            throw new InvalidDataException("Memory profile has invalid level or HP bounds.");
        if (!PlayerCombatCacheSnapshot.TryCreate(proposed, out var defense)
            || !PlayerOffensiveCacheSnapshot.TryCreate(proposed, out var offense))
            throw new InvalidDataException("Memory profile combat caches are not qualified.");
        // SynchronizePlayerFuryProfile uses these exact native widths.
        if (player.Token is { } token && playerFury.ContainsKey(new(player.Actor.ActorId, token)))
        {
            _ = checked((byte)proposed.Level); _ = checked((short)proposed.Level);
            _ = checked((int)proposed.DerivedField72); _ = checked((int)proposed.DerivedField32);
            _ = checked((int)proposed.DerivedField48); _ = checked((int)proposed.DerivedField52);
        }
        _ = checked(player.Actor.CombatCacheRevision + 2);
        _ = checked(player.Actor.OffensiveCacheRevision + 2);
        _ = checked((player.Actor.Attributes?.Revision ?? 0) + 1);
        if (proposed.AttributeBuildPlan is { } plan && player.OwnsAttributeCore)
            return PreviewMemoryAttributePlan(player, lease, plan, removeEffects, resetFury).Core?.MaxHp
                ?? throw new InvalidDataException("Memory profile compiled core is unavailable.");
        if (player.AttributeBuildPlan is not null || !player.OwnsAttributeCore)
            throw new InvalidDataException("Memory profile requires its complete owned attribute build plan.");
        _ = PlayerCombatAttributeCore.FromCaches(proposed.Level, proposed.MaxHp, offense, defense);
        return proposed.MaxHp;
    }

    private PlayerBattleAttributeSnapshot PreviewMemoryAttributePlan(Entry player, ScenePlayerLease lease,
        PlayerAttributeBuildPlan plan, IReadOnlyList<uint>? removeEffects, bool resetFury)
    {
        var now = timeProvider.GetUtcNow();
        if (resetFury)
        {
            if (removeEffects is { Count: > 0 }) throw new InvalidDataException("Fury reset cannot combine an unprepared combat removal.");
            return playerFury.ContainsKey(lease)
                ? player.BuffAttributes!.PreviewSnapshot(BuffAttributeProducer.Fury, [], now, plan)
                : plan.Preview(player.AttributeFactory!, now);
        }
        if (removeEffects is not { Count: > 0 }) return plan.Preview(player.AttributeFactory!, now);
        var removal = PreparePlayerBuffRemoval(player, lease, removeEffects, authorize: false);
        if (removal.Instances.Length == 0) return plan.Preview(player.AttributeFactory!, now);
        if (!combatEffectOwners.TryGetValue(removal.Owner, out var runtime))
            throw new InvalidDataException("Memory Buff recycling owner runtime is unavailable.");
        var proposal = runtime.PrepareInstanceRemoval(removal.Owner, removal.Instances);
        if (!proposal.CanCommit || !proposal.ProposedAttributeSources.TryGetValue(removal.Owner, out var sources))
            throw new InvalidDataException("Memory Buff recycling preview baseline is unavailable.");
        return player.BuffAttributes!.PreviewSnapshot(BuffAttributeProducer.Combat,
            ProjectCombatBuffAttributes(player, sources), now, plan);
    }

    private void CommitMemoryProfileAttributes(Entry player, ScenePlayerLease lease, CharacterInitialProfile proposed,
        Action acceptAssets, IReadOnlyList<uint>? removeEffects, bool resetFury)
    {
        if (resetFury)
        {
            if (removeEffects is { Count: > 0 } || proposed.AttributeBuildPlan is not { } resetPlan)
                throw new InvalidDataException("Memory Fury reset requires its exact complete attribute plan.");
            if (playerFury.TryGetValue(lease, out var owner))
            {
                var revision = checked(owner.AttributeRevision + 1);
                player.BuffAttributes!.ApplySnapshot(new(lease.ActorId, lease.Token), BuffAttributeProducer.Fury,
                    revision, [], acceptAssets, resetPlan);
                owner.AttributeRevision = revision;
            }
            else resetPlan.PublishWithOwner(player.AttributeFactory!, acceptAssets);
            return;
        }
        if (removeEffects is { Count: > 0 })
        {
            // Freeze exact current effect instances. No store callback and no
            // effect publication may occur before the complete asset proposal.
            var removal = PreparePlayerBuffRemoval(player, lease, removeEffects, authorize: false);
            if (removal.Instances.Length != 0)
            {
                if (proposed.AttributeBuildPlan is not { } removalPlan
                    || !combatEffectOwners.TryGetValue(removal.Owner, out var runtime))
                    throw new InvalidDataException("Memory Buff recycling requires the owned complete attribute plan and effect runtime.");
                var proposal = runtime.PrepareInstanceRemoval(removal.Owner, removal.Instances);
                if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal))
                    throw new InvalidDataException("Memory Buff recycling owner baseline is unavailable.");
                var notifications = PrepareCombatBuffPublication(proposal);
                // The same factory batch contains the final equipment/growth
                // sources and final Buff sources. Its owner action accepts assets
                // only after every affected factory compiled all future frames.
                if (!TryCommitCombatEffects(proposal, acceptAssets, mayCommitHealth: false,
                    compiledPlanOwner: removal.Owner, compiledPlan: removalPlan))
                    throw new InvalidDataException("Memory Buff recycling proposal did not commit.");
                foreach (var affected in proposal.ProposedKnownStates.Keys)
                    if (TryControlOwner(affected, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![affected];
                ApplyCommittedCombatEffectControls(proposal);
                ApplyCommittedCombatBuffs(notifications);
                return;
            }
        }
        if (proposed.AttributeBuildPlan is { } plan)
            plan.PublishWithOwner(player.AttributeFactory!, acceptAssets);
        else
        {
            PlayerCombatCacheSnapshot.TryCreate(proposed, out var defense);
            PlayerOffensiveCacheSnapshot.TryCreate(proposed, out var offense);
            var core = PlayerCombatAttributeCore.FromCaches(proposed.Level, proposed.MaxHp, offense, defense);
            player.AttributeFactory!.ApplyCompiledBatch([], _ => core, acceptAssets);
        }
    }

    private void PublishMemoryFuryReset(ScenePlayerLease lease, PlayerFuryOwner owner, CharacterInitialProfile profile)
    {
        // Sources and the complete profile were already prepared together. This
        // final state reset does not call the Fury recalculation callback again.
        var update = ResetFuryResources(owner);
        owner.PendingUpdate = null; owner.CommittedValue = 0; owner.CommittedTier = null; owner.CommittedAttackPercent = 0;
        playerFuryEvents.Enqueue(new(++playerFurySequence, elapsed, lease, update, profile));
        while (playerFuryEvents.Count > CombatJournalLimit) playerFuryEvents.Dequeue();
        playerFury.Remove(lease); version++;
    }
}
