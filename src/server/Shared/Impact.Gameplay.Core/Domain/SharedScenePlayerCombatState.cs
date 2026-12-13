namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Shared local engagement policy; only the wire flag/consumer is native
    // confirmed. The grace duration is explicit policy, never a saved buff.
    private bool PlayerInCombat(ScenePlayerLease lease)
    {
        if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive) return false;
        var identity = new SceneOrdinaryAiTargetIdentity(lease.ActorId, lease.Token);
        return elapsed < player.CombatUntil || playerOrdinaryAttacks.TryGetValue(lease, out var ordinary)
                && !GatheringTarget(ordinary.Plan.TargetActorId)
            || playerTargetSkills.TryGetValue(lease, out var skill)
                && skill.Plan.Profile.FriendlyTarget is null && skill.Plan.TargetActorId != lease.ActorId
                && !GatheringTarget(skill.Plan.TargetActorId)
            || actors.Values.Any(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                && (entry.PendingAttack?.Plan.Target == lease || entry.AutomaticAttack?.Plan.Target == lease
                    || entry.MonsterSkill?.Target == lease
                    || entry.Ai is
                    {
                        State.Phase: SceneOrdinaryAiPhase.Roam or SceneOrdinaryAiPhase.Hunt
                        or SceneOrdinaryAiPhase.CombatAwaitExecution
                    } ai && (ai.State.TargetIdentity == identity || entry.Threats.ContainsKey(identity))));
    }

    private bool GatheringTarget(uint target) => actors.TryGetValue(target, out var entry)
        && entry.Placement?.Gatherable == true;

    private void MarkCombatActivity(Entry entry)
    {
        if (entry.Actor.Kind != SceneActorKind.Player)
        {
            var owner = entry.EidolonOwner ?? entry.Summon?.Owner ?? entry.FixedEmitter?.Owner;
            if (owner is not { } lease || !TryPlayer(lease, out var player)) return;
            entry = player;
        }
        if (!entry.Actor.IsAlive) return;
        entry.NaturalRecoveryWasInCombat = true;
        entry.NaturalRecoveryAt = null;
        var until = elapsed + TimeSpan.FromMilliseconds(policy.CombatExitDelayMilliseconds);
        if (until > entry.CombatUntil) entry.CombatUntil = until;
    }
}
