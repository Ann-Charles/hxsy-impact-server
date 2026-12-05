using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Post-commit character-ledger snapshots only. Account mall/guild responses retain
// their own protocols; this exit neither reads persistence nor retries transactions.
internal static class CurrencyStatePublisher
{
    public static Task PublishBalanceAsync(IGameConnection connection, ushort key, ulong balance, CancellationToken ct)
        => PublishAsync(connection, [new KeyValuePair<ushort, ulong>(key, balance)], ct);

    public static Task PublishChangesAsync(IGameConnection connection,
        IReadOnlyDictionary<ushort, ulong> before, IReadOnlyDictionary<ushort, ulong> after,
        CancellationToken ct, IReadOnlyList<ushort>? refreshKeys = null)
        => connection.SendBatchAsync(PrepareChanges(before, after, refreshKeys), ct);

    // Game freezes these values before cross-service completion. Publication
    // still uses the same post-commit exit and exact money gain notification.
    internal static byte[][] PrepareChanges(IReadOnlyDictionary<ushort, ulong> before,
        IReadOnlyDictionary<ushort, ulong> after, IReadOnlyList<ushort>? refreshKeys = null)
    {
        // Explicit refreshes preserve business ordering (e.g. quest gold first even
        // when unchanged). Removed keys clear the old native snapshot with zero.
        var refreshed = (refreshKeys ?? []).Distinct().ToArray();
        var balances = refreshed.Select(key => new KeyValuePair<ushort, ulong>(key, after.GetValueOrDefault(key)))
            .Concat(after.Keys.Concat(before.Keys).Distinct().Except(refreshed)
                .Where(key => before.GetValueOrDefault(key) != after.GetValueOrDefault(key))
                .Select(key => new KeyValuePair<ushort, ulong>(key, after.GetValueOrDefault(key))));
        var packets = Prepare(balances);
        var beforeMoney = before.GetValueOrDefault((ushort)1);
        var afterMoney = after.GetValueOrDefault((ushort)1);
        if (afterMoney > beforeMoney) packets = [.. packets, PlayerNotificationPackets.Money(afterMoney - beforeMoney)];
        return packets;
    }

    public static Task PublishAsync(IGameConnection connection,
        IEnumerable<KeyValuePair<ushort, ulong>> balances, CancellationToken ct)
        => connection.SendBatchAsync(Prepare(balances), ct);

    internal static byte[][] PrepareBalance(ushort key, ulong balance) => Prepare([new(key, balance)]);

    internal static byte[][] Prepare(IEnumerable<KeyValuePair<ushort, ulong>> balances)
    {
        // Materialize/validate the complete snapshot before advancing RC4. Duplicate
        // keys indicate a malformed producer, not two sequential balance operations.
        var seen = new HashSet<ushort>();
        return balances.Select(balance => seen.Add(balance.Key)
            ? CurrencyPackets.Balance(balance.Key, balance.Value)
            : throw new InvalidDataException($"Duplicate currency snapshot key={balance.Key}.")).ToArray();
    }
}
