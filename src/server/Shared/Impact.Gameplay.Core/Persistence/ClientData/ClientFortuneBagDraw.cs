namespace Impact.Server.Persistence.ClientData;

public sealed record ClientFortuneBagDrawPool(uint Group, long Range,
    IReadOnlyList<ClientFortuneBagEntry> Entries);

// Algorithm candidate only: it does not consume a bag, create inventory items,
// implement special groups, counters, item properties or publish packets.
// V15 supplies the independent group/cumulative draw algorithm. Current Impact
// S46230 supplies IDs/quantities/weights and group98's 100,000,000 denominator.
public sealed class ClientFortuneBagDrawPlan
{
    public const long Group98Range = 100_000_000;
    public uint BagItemId { get; }
    public IReadOnlyList<ClientFortuneBagDrawPool> Pools { get; }

    private ClientFortuneBagDrawPlan(uint bagItemId, IReadOnlyList<ClientFortuneBagDrawPool> pools)
    {
        BagItemId = bagItemId;
        Pools = pools;
    }

    public static ClientFortuneBagDrawPlan Create(ClientFortuneBagDefinition bag)
    {
        if (bag.OuterFieldRaw != 0)
            throw new InvalidDataException("Nonzero fortune outer-field behavior remains unmapped.");
        if (bag.Entries.Any(e => e.DrawGroup is 0 or > 98 || e.Field8Raw != 0 || e.ItemPropertyRaw != 0))
            throw new InvalidDataException("Special fortune groups or reward properties require their own complete consumer.");
        var pools = new List<ClientFortuneBagDrawPool>();
        foreach (var group in bag.Entries.GroupBy(e => e.DrawGroup).OrderBy(g => g.Key))
        {
            // The current preview comparator establishes this order; using it
            // retains every row, including repeated reward IDs/quantities.
            var entries = group.OrderBy(e => unchecked((short)e.SortKeyRaw)).ThenBy(e => e.ItemId)
                .ThenBy(e => unchecked((short)e.Quantity)).ToArray();
            var total = entries.Aggregate(0L, (sum, e) => checked(sum + e.Weight));
            if (total <= 0 || group.Key == 98 && total > Group98Range)
                throw new InvalidDataException("Fortune weight total is empty or exceeds the current group98 range.");
            pools.Add(new(group.Key, group.Key == 98 ? Group98Range : total, Array.AsReadOnly(entries)));
        }
        if (pools.Count == 0) throw new InvalidDataException("Fortune draw plan has no groups.");
        return new(bag.ItemId, pools.AsReadOnly());
    }

    public IReadOnlyList<ClientFortuneBagEntry> Draw(Func<long, long> nextBelow)
    {
        ArgumentNullException.ThrowIfNull(nextBelow);
        var selected = new List<ClientFortuneBagEntry>();
        foreach (var pool in Pools)
        {
            var dice = nextBelow(pool.Range);
            if (dice < 0 || dice >= pool.Range) throw new InvalidOperationException("Fortune random source returned an out-of-range draw.");
            long cumulative = 0;
            foreach (var entry in pool.Entries)
            {
                cumulative = checked(cumulative + entry.Weight);
                if (dice >= cumulative) continue;
                selected.Add(entry);
                break;
            }
            // Only group98 can have uncovered probability. Its tail produces
            // no item; it must never be rewritten as a guaranteed reward.
        }
        return selected.AsReadOnly();
    }
}
