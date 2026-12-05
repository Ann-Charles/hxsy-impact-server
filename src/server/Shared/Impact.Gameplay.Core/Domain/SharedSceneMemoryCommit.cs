using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private long memoryCommitSequence;
    private bool memoryCommitInProgress;
    private SceneMemoryCommitIdentity? preparedMemoryPreflight;

    private SceneMemoryCommitAuthority PrepareMemoryCommit(ScenePlayerLease lease, Entry player,
        string kind, bool attributes, bool requiresAlive, bool itemControl,
        Action<Action> install, Func<bool>? validate = null, IReadOnlyList<Entry>? affected = null)
    {
        if (!Monitor.IsEntered(gate)) throw new InvalidOperationException("Scene proposal capture needs the scene boundary.");
        var actor = player.Actor;
        var identity = new SceneMemoryCommitIdentity(Guid.NewGuid(), kind, Key, lease, player.Incarnation,
            actor.CombatCacheRevision, actor.OffensiveCacheRevision, actor.Attributes?.Revision ?? 0,
            actor.Attributes?.Generation ?? Guid.Empty);
        var effectOwner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var knownEnchants = attributes ? player.KnownEnchants : null;
        var effectRuntime = attributes && combatEffectOwners.TryGetValue(effectOwner, out var capturedRuntime)
            ? capturedRuntime : null;
        var effectInstances = effectRuntime?.Snapshot(effectOwner).ToArray();
        bool AttributeDependenciesCurrent()
        {
            if (!attributes) return true;
            if (player.KnownEnchants.IsComplete != knownEnchants!.IsComplete
                || player.KnownEnchants.Stacks.Count != knownEnchants.Stacks.Count
                || knownEnchants.Stacks.Any(pair => player.KnownEnchants.Stacks.GetValueOrDefault(pair.Key) != pair.Value)) return false;
            if (!combatEffectOwners.TryGetValue(effectOwner, out var currentRuntime)) return effectRuntime is null;
            return ReferenceEquals(currentRuntime, effectRuntime)
                && currentRuntime.Snapshot(effectOwner).SequenceEqual(effectInstances!);
        }
        return new(identity, (authority, acceptAssets) =>
        {
            // Role calculation may own its memory gate. Never block that role
            // or a scene while acquiring the other participant's authority.
            if (!Monitor.TryEnter(gate))
                throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.Busy, "scene-memory-commit-busy");
            try
            {
                if (!MemoryCommitDependencyCurrent(identity, player, attributes, requiresAlive, itemControl)
                    || !AttributeDependenciesCurrent()
                    || validate is not null && !validate())
                    throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.StaleDependency,
                        "scene-memory-commit-dependency-changed");
                var next = checked(memoryCommitSequence + 1);
                memoryCommitInProgress = true;
                try { RunPreparedMemoryPreflight(identity, () => { install(acceptAssets); return true; }); }
                finally { memoryCommitInProgress = false; }
                if (!authority.AcceptanceStarted)
                    throw new InvalidOperationException("Scene installation did not accept its complete owner proposal.");
                var receipt = new SceneMemoryCommitReceipt(identity, next);
                memoryCommitSequence = next;
                player.LastMemoryCommit = receipt;
                return receipt;
            }
            finally { Monitor.Exit(gate); }
        }, _ =>
        {
            player.MemoryCommitFaulted = true;
            foreach (var participant in affected ?? []) participant.MemoryCommitFaulted = true;
        });
    }

    private bool MemoryCommitDependencyCurrent(SceneMemoryCommitIdentity identity, Entry player,
        bool attributes, bool requiresAlive = false, bool itemControl = false)
        => !healthTransactionInProgress && !memoryCommitInProgress && StillOwnsResourcePlayer(identity.Player, player)
            && player.Incarnation == identity.ActorIncarnation && !player.MemoryCommitFaulted
            && (!requiresAlive || player.Actor.IsAlive)
            && (!attributes || player.Actor.CombatCacheRevision == identity.CombatCacheRevision
                && player.Actor.OffensiveCacheRevision == identity.OffensiveCacheRevision
                && (player.Actor.Attributes?.Revision ?? 0) == identity.AttributeRevision
                && (player.Actor.Attributes?.Generation ?? Guid.Empty) == identity.AttributeGeneration)
            && (!itemControl || player.CombatControls.IsComplete
                && player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) == 0);

    private T ReadPreparedMemoryProfile<T>(SceneMemoryCommitIdentity identity, Entry player, Func<T> read)
    {
        if (!Monitor.TryEnter(gate))
            throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.Busy, "scene-memory-preview-busy");
        try
        {
            if (!MemoryCommitDependencyCurrent(identity, player, attributes: true))
                throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.StaleDependency,
                    "scene-memory-preview-dependency-changed");
            return RunPreparedMemoryPreflight(identity, read);
        }
        finally { Monitor.Exit(gate); }
    }

    // Only the private proposal executor grants this internal qualification
    // scope. Public scene entry points keep their ordinary no-reentry guard.
    private T RunPreparedMemoryPreflight<T>(SceneMemoryCommitIdentity identity, Func<T> operation)
    {
        if (!Monitor.IsEntered(gate) || !SceneMemoryProfileCommit.IsActive || !OwnsPlayerResourceCallback(identity.Player))
            throw new InvalidOperationException("Prepared scene preflight requires its exact synchronous resource owner.");
        var previous = preparedMemoryPreflight;
        preparedMemoryPreflight = identity;
        try { return operation(); }
        finally { preparedMemoryPreflight = previous; }
    }

    private bool OwnsPreparedMemoryPreflight() => preparedMemoryPreflight is { } identity
        && Monitor.IsEntered(gate) && SceneMemoryProfileCommit.IsActive && OwnsPlayerResourceCallback(identity.Player);

    public bool TryReadPlayerMemoryCommit(ScenePlayerLease lease,
        [NotNullWhen(true)] out SceneMemoryCommitReceipt? receipt)
    {
        lock (gate)
        {
            receipt = TryPlayer(lease, out var player) ? player.LastMemoryCommit : null;
            return receipt is not null;
        }
    }
}
