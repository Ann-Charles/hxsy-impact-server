using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task HandleInventoryOrganizationAsync(PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        InventoryOrganizeRequest request;
        Persistence.InventoryOrganizationReceipt receipt;
        try
        {
            request = InventoryRequests.ParseOrganize(reader);
            receipt = inventory.Organize(character.AccountId, character.Id, current => request.Merges
                .Select(m => new InventoryOrganizationMerge(Map(current, m.Source), Map(current, m.Target))).ToArray());
        }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException or Persistence.CharacterAssetUnavailableException)
        {
            await connection.SendAsync(InventoryPackets.OrganizeReply([], rejected: true), cancellationToken);
            Log($"inventory organization rejected: {error.Message}; no mutation");
            return;
        }
        snapshot = receipt.Plan.After;
        // Native completion locally applies its move map. First publish committed
        // merge quantities, then move the client's matching instances and release
        // its pending flag, finally reconcile the authoritative compacted slots.
        await InventoryStatePublisher.PublishAsync(connection, receipt.Before, receipt.Plan.Merged,
            inventory.GetDefinition, cancellationToken);
        var moves = receipt.Plan.Moves.Select(m =>
        {
            var source = snapshot.Containers.Single(c => c.Id == m.Source.ContainerId);
            var target = snapshot.Containers.Single(c => c.Id == m.Target.ContainerId);
            return new InventoryMoveRequest(new(0, source.GroupId, m.Source.Slot), new(0, target.GroupId, m.Target.Slot));
        }).ToArray();
        await connection.SendAsync(InventoryPackets.OrganizeReply(moves), cancellationToken);
        await InventoryStatePublisher.PublishAsync(connection, receipt.Plan.Merged, snapshot,
            inventory.GetDefinition, cancellationToken);
        Log(FormattableString.Invariant($"inventory organization committed: candidates={request.Merges.Count}, moves={moves.Length}, occupied={snapshot.Items.Count}, total_ms={ElapsedMs(started):F3}"));
    }
}
