namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // User-selected local policy, 2026-12-11: ten seconds after leaving
    // combat, one pulse per second, standing 2% / sitting 5% of maximum HP.
    // Online Map health remains authoritative; no persisted HP write or buff.
    private void AdvancePlayerNaturalRecovery()
    {
        foreach (var player in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Player && e.Token.HasValue).ToArray())
        {
            if (!player.Actor.IsAlive)
            {
                player.NaturalRecoveryAt = null;
                player.NaturalRecoveryWasInCombat = false;
                continue;
            }
            if (ActorClockReserved(player)) continue;
            var lease = new ScenePlayerLease(player.Actor.ActorId, player.Token!.Value);
            if (PlayerInCombat(lease))
            {
                player.NaturalRecoveryWasInCombat = true;
                player.NaturalRecoveryAt = null;
                continue;
            }
            if (player.NaturalRecoveryAt is null || player.NaturalRecoveryWasInCombat)
            {
                player.NaturalRecoveryWasInCombat = false;
                player.NaturalRecoveryAt = elapsed + TimeSpan.FromSeconds(10);
            }
            if (elapsed < player.NaturalRecoveryAt.Value) continue;
            // A delayed/frozen scene resumes with one pulse, never a burst
            // for elapsed offline or reserved time.
            player.NaturalRecoveryAt = elapsed + TimeSpan.FromSeconds(1);
            if (player.Actor.CurrentHp >= player.Actor.MaxHp) continue;
            var percent = player.Actor.IsSitting ? 5u : 2u;
            var amount = Math.Max(1UL, (ulong)player.Actor.MaxHp * percent / 100);
            var hp = (uint)Math.Min(player.Actor.MaxHp, (ulong)player.Actor.CurrentHp + amount);
            CommitHealth(player, hp, player.Actor.MaxHp, null, triggerEquipment: false);
        }
    }
}
