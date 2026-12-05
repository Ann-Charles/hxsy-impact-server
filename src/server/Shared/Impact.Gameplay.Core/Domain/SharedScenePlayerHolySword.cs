namespace Impact.Server.Domain;

public sealed record ScenePlayerHolySwordSnapshot(ScenePlayerLease Lease, int Value);

public sealed partial class SharedSceneInstance
{
    private sealed class HolySwordOwner(int increment, TimeSpan next)
    {
        public int Increment { get; } = increment;
        public TimeSpan Next { get; set; } = next;
        public int Value { get; set; }
    }
    private readonly Dictionary<ScenePlayerLease, HolySwordOwner> playerHolySword = new();

    public bool RegisterPlayerHolySword(ScenePlayerLease lease, int increment)
    {
        if (increment is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(increment));
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(lease, out _)) return false;
            return playerHolySword.TryAdd(lease, new(increment, elapsed + TimeSpan.FromMilliseconds(500)));
        }
    }

    public bool PlayerHolySwordFull(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            return TryPlayer(lease, out var player) && player.Actor.IsAlive
                && playerHolySword.TryGetValue(lease, out var owner) && owner.Value == 1000;
        }
    }

    private void AdvancePlayerHolySword()
    {
        foreach (var (lease, owner) in playerHolySword.ToArray())
        {
            if (!TryPlayer(lease, out var player)) { playerHolySword.Remove(lease); continue; }
            if (ActorClockReserved(player)) continue;
            var previous = owner.Value;
            if (!player.Actor.IsAlive) { owner.Value = 0; owner.Next = elapsed + TimeSpan.FromMilliseconds(500); }
            else if (elapsed >= owner.Next)
            {
                var count = (elapsed - owner.Next).Ticks / TimeSpan.FromMilliseconds(500).Ticks + 1;
                var addition = player.Actor.Attributes?.Channels.GetValueOrDefault("profession.holy-charge-tick-addition")?.Value ?? 0;
                if (!double.IsFinite(addition) || addition != Math.Truncate(addition) || addition is < 0 or > int.MaxValue)
                    throw new InvalidDataException("holy-charge-tick-attribute-unqualified");
                var increment = Math.Clamp((long)owner.Increment + (long)addition, 0, 1000);
                owner.Value = (int)Math.Min(1000L, owner.Value + Math.Min(count, 1000) * increment);
                owner.Next += TimeSpan.FromMilliseconds(500) * count;
            }
            if (previous != owner.Value) version++;
        }
    }

    private void ConsumePlayerHolySword(ScenePlayerLease lease)
    {
        var owner = playerHolySword[lease]; owner.Value = 0;
        owner.Next = elapsed + TimeSpan.FromMilliseconds(500); version++;
    }
}
