using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private static void RetirePlayerHealth(Entry player)
    {
        player.CombatAuthority?.HealthChanged?.Invoke(player.Actor);
        player.CombatAuthority?.RetireHealth?.Invoke();
    }

    // Compatibility entry for lifecycle callers. Online HP is only observed in
    // memory; the retired owner's final save belongs to the hosting lifecycle.
    public bool CheckpointPlayerHealth(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            player.CombatAuthority?.HealthChanged?.Invoke(player.Actor);
            return true;
        }
    }

    // HP-only producers share live ownership, death handling and observation.
    // Calculation must be pure: this entry performs no storage or profile read.
    public bool TryChangePlayerHealth(ScenePlayerLease lease, Func<SharedSceneActor, uint> calculate,
        [NotNullWhen(true)] out SceneHealthChange? change)
    {
        ArgumentNullException.ThrowIfNull(calculate);
        lock (gate)
        {
            RequireNoHealthTransaction(); change = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            uint hp;
            healthTransactionInProgress = true;
            try { hp = calculate(player.Actor); }
            finally { healthTransactionInProgress = false; }
            if (hp > player.Actor.MaxHp) throw new ArgumentOutOfRangeException(nameof(calculate));
            change = CommitHealth(player, hp, player.Actor.MaxHp, null);
            UpdateActors();
            return true;
        }
    }
}
