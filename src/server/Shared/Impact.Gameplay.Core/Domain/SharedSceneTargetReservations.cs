namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Compose ordered saturating additions with bounded state per source:
    // clamp(clamp(value + offset, lower, upper) + delta, 0, max).
    // Summing signed deltas alone loses an intermediate floor at zero.
    private sealed class ThreatReplay
    {
        private decimal offset;
        private long lower;
        private long upper = long.MaxValue;
        public void Append(long delta)
        {
            offset += delta;
            lower = ApplyCombatThreatDelta(lower, delta);
            upper = ApplyCombatThreatDelta(upper, delta);
            if (lower == upper) offset = 0;
        }
        public long Apply(long previous) => (long)Math.Clamp(previous + offset, lower, upper);
    }

    // A tool claims one biology incarnation, not its entire scene. Later hits
    // wait only on this target's outcome; failure applies their aggregate once.
    private sealed class TargetHealthReservation(Entry entry)
    {
        internal Entry Entry { get; } = entry;
        internal uint Hp { get; set; } = entry.Actor.CurrentHp;
        internal uint MaxHp { get; set; } = entry.Actor.MaxHp;
        internal uint? Killer { get; set; }
        internal ScenePlayerLease? KillerLease { get; set; }
        internal long? FirstRewardOwner { get; set; }
        internal bool Changed { get; set; }
        internal bool ReplayReady { get; set; }
        internal Dictionary<SceneOrdinaryAiTargetIdentity, ThreatReplay> Threats { get; } = new();
    }
    private readonly Dictionary<CombatEffectEntity, TargetHealthReservation> targetHealthReservations = new();

    private SceneHealthChange? DeferReservedTargetHealth(Entry entry, uint hp, uint maxHp, uint? killer)
    {
        var key = new CombatEffectEntity(entry.Actor.ActorId, entry.Incarnation);
        if (!targetHealthReservations.TryGetValue(key, out var reservation)) return null;
        var before = entry.Actor.CurrentHp;
        if (reservation.Hp == 0) return new(entry.Actor.ActorId, before, before, entry.Actor.MaxHp, 0, 0, version, entry.Actor.Death);
        var queuedBefore = reservation.Hp;
        reservation.Hp = (uint)Math.Clamp((long)reservation.Hp + (long)hp - before, 0L, maxHp);
        reservation.MaxHp = maxHp; reservation.Changed = true;
        if (hp < before)
        {
            reservation.Killer = killer;
            if (killer is { } actor && actors.TryGetValue(actor, out var source) && source.Token is { } token)
            {
                reservation.KillerLease = new(actor, token);
                reservation.FirstRewardOwner ??= source.CharacterId;
                var identity = new SceneOrdinaryAiTargetIdentity(actor, token);
                var damage = CombatThreatAmount(identity, queuedBefore > reservation.Hp ? queuedBefore - reservation.Hp : 0);
                // Preserve hit order: a negative flat contribution floors the
                // current total at zero before the next hit adds its delta.
                if (!reservation.Threats.TryGetValue(identity, out var replay))
                    reservation.Threats.Add(identity, replay = new());
                replay.Append(damage);
            }
            else reservation.KillerLease = null;
        }
        return new(entry.Actor.ActorId, before, before, entry.Actor.MaxHp, 0, 0, version, entry.Actor.Death);
    }

    private void ReleaseTargetHealthReservation(CombatEffectEntity key, TargetHealthReservation reservation, bool committed)
    {
        if (committed || !reservation.Changed || !TryControlOwner(key, out var live)
            || !ReferenceEquals(live, reservation.Entry))
        { targetHealthReservations.Remove(key); return; }
        reservation.ReplayReady = true;
        live!.RewardOwnerCharacterId ??= reservation.FirstRewardOwner;
        rewardKillerOverrides[key.Incarnation] = reservation.KillerLease;
        try
        {
            if (!TryReserveRewardDeaths([(key.ActorId, reservation.Hp, reservation.Killer)], out var rewardReservation)) return;
            using var rewardScope = rewardReservation;
            targetHealthReservations.Remove(key);
            CommitHealth(live, reservation.Hp, reservation.MaxHp, reservation.Killer);
            if (live.Actor.IsAlive && live.Ai is not null)
                foreach (var (source, replay) in reservation.Threats)
                    live.Threats[source] = replay.Apply(live.Threats.GetValueOrDefault(source));
        }
        finally { rewardKillerOverrides.Remove(key.Incarnation); }
    }

    private void RetryTargetHealthReplays(ScenePlayerLease? retiringOwner = null)
    {
        foreach (var (key, reservation) in targetHealthReservations.Where(p => p.Value.ReplayReady).ToArray())
        {
            if (retiringOwner is { } owner && !MapRetirementOwnsReplay(owner, reservation)) continue;
            ReleaseTargetHealthReservation(key, reservation, committed: false);
        }
    }
}
