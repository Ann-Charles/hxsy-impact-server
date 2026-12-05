using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly TreasureIndexExchangeStore? treasureIndexExchanges;

    private async Task HandleTreasureIndexExchangeAsync(PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        var committed = false;
        uint entry = 0;
        try
        {
            var request = TreasureIndexRequests.Read(reader);
            entry = request.EntryId;
            if (!migrationSent || scene is null || treasureIndexExchanges is null)
                throw new InvalidDataException("treasure-index-scene/service-unavailable");
            var receipt = treasureIndexExchanges.Exchange(character.AccountId, character.Id, request,
                GlobalPropertyPackets.InitialCapability(GlobalPropertyPackets.AdventureContentThresholdCapability),
                GlobalPropertyPackets.InitialCapability(GlobalPropertyPackets.AdventureSpecialCurrencyCapability) != 0);
            committed = true;
            snapshot = receipt.After;
            var balances = new Dictionary<ushort, ulong>(profile.ExtendedProperties)
                { [receipt.CurrencyKey] = receipt.BalanceAfter };
            profile = profile with { ExtendedProperties = balances };
            Log($"treasure-index committed: entry={entry}, count={request.Count}, item={receipt.ItemId}, "
                + $"quantity={receipt.Quantity}, currency={receipt.CurrencyKey}, spent={receipt.Spent}, balance={receipt.BalanceAfter}");
            await InventoryStatePublisher.PublishAsync(connection, receipt.Before, snapshot, inventory.GetDefinition, ct);
            await CurrencyStatePublisher.PublishBalanceAsync(connection, receipt.CurrencyKey, receipt.BalanceAfter, ct);
            // No fabricated exchange-success packet: native inventory/currency notifications
            // carry the committed result. Dedicated window acknowledgement awaits capture.
            await RefreshQuestGoalsAsync(connection, ct);
        }
        catch (Exception error) when (!committed && error is InvalidDataException or OverflowException
            or FormatException or Impact.Server.Domain.InventoryOperationException or CharacterAssetUnavailableException)
        {
            Log($"treasure-index rejected: entry={entry}, reason={error.Message}; transaction unchanged");
            await connection.SendAsync(RequestFailurePackets.Failure(TreasureIndexRequests.ExchangeMessage), ct);
            var text = error.Message == "Insufficient currency balance." ? "神域点数或金色神域点数不足。"
                : error is Impact.Server.Domain.InventoryOperationException ? "背包空间不足，未扣除兑换费用。"
                : error.Message == "Not enough eligible inventory items." ? "兑换材料不足。"
                : "此百科条目暂时无法兑换，未扣除费用。";
            await connection.SendAsync(ChannelTextPackets.Literal(text), ct);
        }
        catch (Exception error) when (committed)
        {
            Log($"treasure-index post-commit sync failed: entry={entry}, reason={error.Message}; do not repeat committed transaction");
            throw;
        }
    }
}
