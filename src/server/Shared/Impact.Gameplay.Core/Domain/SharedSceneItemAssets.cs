using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Inventory/wallet/cooldown-only item proposals preserve the live HP and
    // compiled attributes. The current scene lease still owns admission; no
    // persistence, transport or later fallible profile publication runs here.
    public bool TryCommitPlayerMemoryAssets<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, Action<Action>, T> calculate,
        [NotNullWhen(true)] out T? receipt) where T : class
    {
        ArgumentNullException.ThrowIfNull(calculate);
        lock (gate)
        {
            RequireNoHealthTransaction(); receipt = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            if (!player.Actor.IsAlive || !player.CombatControls.IsComplete
                || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0) return false;
            var captured = player.Actor;
            using var authority = PrepareMemoryCommit(lease, player, "item-assets", attributes: false,
                requiresAlive: true, itemControl: true, accept => accept());
            try
            {
                receipt = RunPlayerResourceCommit(lease, player, () =>
                {
                    using var memory = SceneMemoryProfileCommit.EnterOperation();
                    return calculate(captured, authority.CommitAssetProposal);
                });
            }
            catch (SceneMemoryCommitRejectedException) when (!authority.AcceptanceStarted) { return false; }
            if (authority.State != SceneMemoryCommitState.Committed || receipt is null)
            {
                if (authority.AcceptanceStarted) player.MemoryCommitFaulted = true;
                throw new InvalidOperationException("The memory asset owner did not return its accepted receipt.");
            }
            return true;
        }
    }
}
