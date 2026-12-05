using System.Diagnostics.CodeAnalysis;
using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private long playerReviveSequence;

    // The callback admits recovery/location changes through the role's memory
    // assets only. Buff preparation precedes it, and the exact dead incarnation
    // remains under this scene gate through HP/location publication. No SQL is
    // permitted in this callback; offline login has its own initialization path.
    public bool TryRevivePlayer<T>(ScenePlayerLease lease, ScenePoint position,
        Func<SharedSceneActor, ScenePersistedHealth<T>> accept,
        [NotNullWhen(true)] out SceneHealthCommit<T>? commit)
    {
        ArgumentNullException.ThrowIfNull(accept);
        if (!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        lock (gate)
        {
            RequireNoHealthTransaction();
            commit = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            if (player.Actor.IsAlive) return false;
            if (playerFury.TryGetValue(lease, out var fury)
                && (fury.Resources.Value != 0 || fury.Resources.ActiveTierEffectId is not null || fury.PendingUpdate is not null))
            {
                // Death owns the class-resource reset even if the user clicks before its timer dispatch.
                if (fury.Faulted) return false;
                fury.PendingUpdate = ResetFuryResources(fury);
                CommitPlayerFuryUpdate(lease, player, fury, fury.PendingUpdate);
                fury.PendingUpdate = null;
            }
            var captured = player.Actor;
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            var ids = combatEffectOwners.TryGetValue(owner, out var runtime)
                ? runtime.Snapshot(owner).Select(e => e.Definition.EffectId).Distinct().ToArray() : [];
            if (!PersistPlayerHealthWithBuffRemoval(player, lease, actor =>
            {
                if (actor.IsAlive || actor.Death != captured.Death)
                    throw new InvalidDataException("Revive death incarnation changed before memory admission.");
                var receipt = accept(actor);
                if (receipt.CurrentHp != 1 || receipt.MaxHp != captured.MaxHp)
                    throw new InvalidDataException("Accepted safe-point revival must return one HP and the captured MaxHp.");
                return receipt;
            }, ids, out var accepted, authorizeRemoval: false)) return false;
            var saved = accepted!;
            playerOrdinaryAttacks.Remove(lease);
            CancelPlayerTargetSkill(lease);
            var target = new SceneOrdinaryAiTargetIdentity(lease.ActorId, lease.Token);
            foreach (var biology in actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology))
            {
                biology.Threats.Remove(target);
                if (biology.PendingAttack?.Plan.Target == lease) biology.PendingAttack = null;
                if (biology.AutomaticAttack?.Plan.Target == lease) biology.AutomaticAttack = null;
            }
            player.Actor = player.Actor with { Position = position, PlayerReviveSequence = ++playerReviveSequence };
            var maximum = player.Actor.Attributes?.Core?.MaxHp ?? player.Actor.MaxHp;
            var health = CommitHealth(player, 1, maximum, null);
            var applied = saved.CommittedProfile is { } profile ? profile with { CurrentHp = 1, MaxHp = maximum } : null;
            UpdateActors();
            commit = new(saved.Result, health) { AppliedProfile = applied };
            return true;
        }
    }
}
