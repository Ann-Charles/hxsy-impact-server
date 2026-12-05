namespace Impact.Server.Domain;

public sealed record ScenePlayerShurikenSnapshot(ScenePlayerLease Lease, ushort Energy);

public sealed partial class SharedSceneInstance
{
    private sealed class ShurikenOwner(TimeSpan period, TimeSpan next)
    {
        public TimeSpan Period { get; } = period;
        public TimeSpan? Next { get; set; } = next;
        public ushort Energy { get; set; }
    }
    private readonly Dictionary<ScenePlayerLease, ShurikenOwner> playerShuriken = new();

    public bool RegisterPlayerShuriken(ScenePlayerLease lease, int periodTenths)
    {
        if (periodTenths is < 1 or > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(periodTenths));
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(lease, out _)) return false;
            var period = TimeSpan.FromMilliseconds(periodTenths * 100L);
            return playerShuriken.TryAdd(lease, new(period, elapsed + period));
        }
    }

    private void AdvancePlayerShuriken()
    {
        foreach (var (lease, owner) in playerShuriken.ToArray())
        {
            if (!TryPlayer(lease, out var player)) { playerShuriken.Remove(lease); continue; }
            if (ActorClockReserved(player)) continue;
            if (owner.Next is not { } next || elapsed < next) continue;
            var count = (elapsed - next).Ticks / owner.Period.Ticks + 1;
            owner.Energy = (ushort)Math.Min(5L, owner.Energy + Math.Min(count, 5));
            owner.Next = owner.Energy == 5 ? null : next + owner.Period * count;
            version++;
        }
    }

    private bool CanConsumePlayerShuriken(ScenePlayerLease lease, int amount)
        => amount is >= 1 and <= 5 && playerShuriken.TryGetValue(lease, out var owner) && owner.Energy >= amount;

    private void ChangePlayerShuriken(ScenePlayerLease lease, int delta)
    {
        var owner = playerShuriken[lease];
        owner.Energy = (ushort)Math.Clamp(owner.Energy + delta, 0, 5);
        // V15 retains an existing recovery deadline; spending a point must
        // not keep pushing the next recharge back while skills are used.
        if (owner.Energy == 5) owner.Next = null;
        else owner.Next ??= elapsed + owner.Period;
        version++;
    }
}
