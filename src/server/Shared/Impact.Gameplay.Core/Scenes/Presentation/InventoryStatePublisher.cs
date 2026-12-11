using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// One post-commit inventory state exit. Business response/ACK packets stay with the caller.
internal static class InventoryStatePublisher
{
    public static IReadOnlyList<byte[]> Prepare(InventorySnapshot before, InventorySnapshot after,
        Func<uint, ItemDefinition?> definitions, bool notifyItems = true) => InventoryPackets.Updates(before, after, definitions)
            .Concat(notifyItems ? PlayerNotificationPackets.Items(before, after, definitions, includePickupUi: true) : []).ToArray();

    public static Task PublishAsync(IGameConnection connection, InventorySnapshot before,
        InventorySnapshot after, Func<uint, ItemDefinition?> definitions, CancellationToken ct)
        => PublishAsync(connection, Prepare(before, after, definitions), ct);

    // Allows timing encoding separately while retaining the same transport exit.
    public static Task PublishAsync(IGameConnection connection, IReadOnlyList<byte[]> prepared, CancellationToken ct)
        => connection.SendBatchAsync(prepared, ct);
}
