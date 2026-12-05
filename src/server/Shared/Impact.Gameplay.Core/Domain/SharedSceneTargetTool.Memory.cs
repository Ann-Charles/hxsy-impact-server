using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // This scope holds only a bounded in-memory operation. Target qualification,
    // source consumption, cooldown and quest credit are accepted before the
    // terminal scene publication, under the same live target incarnation.
    public bool TryCommitTargetToolMemory<T>(ScenePlayerLease lease, uint targetId, TargetToolDefinition definition,
        Func<ToolTargetAuthority, Action<Action>, T> accept, [NotNullWhen(true)] out T? result, out string? diagnostic) where T : class
    {
        ArgumentNullException.ThrowIfNull(definition); ArgumentNullException.ThrowIfNull(accept);
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors(); result = null;
            if (!TryQualifyTargetTool(lease, targetId, definition, out var player, out var target, out diagnostic)) return false;
            if (!player.CombatControls.IsComplete || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0)
            { diagnostic = "tool-item-control-unavailable"; return false; }
            if (biologyDeaths.ContainsKey(targetId) || deathSequence == long.MaxValue || version == long.MaxValue)
                throw new InvalidDataException("Tool target death publication is not qualified.");
            _ = elapsed + TimeSpan.FromMilliseconds(policy.BiologyDeathDelayMilliseconds);
            var authority = new ToolTargetAuthority(player.Actor, target.Actor, target.Incarnation, Key.MapId);
            using var commit = PrepareMemoryCommit(lease, player, "target-tool", attributes: false,
                requiresAlive: true, itemControl: true, acceptAssets =>
            {
                if (biologyDeaths.ContainsKey(targetId) || deathSequence == long.MaxValue || version == long.MaxValue)
                    throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.StaleDependency,
                        "tool-target-death-publication-unavailable");
                _ = elapsed + TimeSpan.FromMilliseconds(policy.BiologyDeathDelayMilliseconds);
                acceptAssets();
                target.RewardOwnerCharacterId = null;
                CommitHealth(target, 0, target.Actor.MaxHp, null, triggerEquipment: false);
                biologyDeaths[targetId] = biologyDeaths[targetId] with { RewardOwnerCharacterId = null, IsToolRemoval = true };
            }, validate: () => TryQualifyTargetTool(lease, targetId, definition,
                    out var currentPlayer, out var currentTarget, out _, ownsResourceReservation: true)
                && ReferenceEquals(currentPlayer, player) && ReferenceEquals(currentTarget, target)
                && currentTarget.Incarnation == authority.Incarnation);
            try
            {
                result = RunPlayerResourceCommit(lease, player, () =>
                {
                    using var memory = SceneMemoryProfileCommit.EnterOperation();
                    return accept(authority, commit.CommitAssetProposal);
                });
            }
            catch (SceneMemoryCommitRejectedException error) when (!commit.AcceptanceStarted)
            { diagnostic = error.Message; return false; }
            if (commit.State != SceneMemoryCommitState.Committed || result is null)
            {
                if (commit.AcceptanceStarted) player.MemoryCommitFaulted = true;
                throw new InvalidDataException("Tool memory proposal did not accept its complete owned result.");
            }
            return true;
        }
    }
}
