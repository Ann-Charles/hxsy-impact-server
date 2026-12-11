using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<CharacterOwnerIdentity, AccountBankSnapshot> businessBanks = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<CharacterOwnerIdentity, byte> bankLayoutRequiresLogin = new();

    private byte[][] AccountBankOpeningFrames(CharacterOwnerIdentity owner, AccountBankSnapshot account)
    {
        if (bankLayoutRequiresLogin.ContainsKey(owner)) return [ChannelTextPackets.Literal("账户银行容量已变化，请重新登录后打开银行。")];
        if (!businessBanks.TryGetValue(owner, out var previous))
            return BankPackets.AccountState(account, server.MapInventory.GetDefinition);
        if (!previous.Inventory.Containers.OrderBy(c => c.Id).SequenceEqual(account.Inventory.Containers.OrderBy(c => c.Id)))
        {
            bankLayoutRequiresLogin[owner] = 1;
            return [ChannelTextPackets.Literal("账户银行容量已变化，请重新登录后打开银行。")];
        }
        return InventoryStatePublisher.Prepare(previous.Inventory, account.Inventory, server.MapInventory.GetDefinition, notifyItems: false).ToArray();
    }
    private async Task<byte[][]?> AccountBankBusinessAsync(MapGameBusinessRequest source, ushort message)
    {
        // Leave malformed ordinary requests to the existing common refusal
        // path rather than parsing them before that path has been admitted.
        if (message == InventoryRequests.MoveMessage && source.Plaintext.Length != 14
            || message == InventoryRequests.SplitMessage && source.Plaintext.Length != 16) return null;
        InventoryMoveRequest request; var quantity = 0;
        BankOrganizeRequest? organize = null;
        if (message == InventoryRequests.BankOrganizeMessage)
        {
            organize = InventoryRequests.ParseBankOrganize(Body(source));
            if (organize.Kind != 12) return null;
            request = new(new(12, organize.Group, 0), new(12, organize.Group, 0));
        }
        else if (message == InventoryRequests.MoveMessage) request = InventoryRequests.ParseMove(Body(source));
        else if (message == InventoryRequests.SplitMessage)
        {
            var split = InventoryRequests.ParseSplit(Body(source));
            request = new(split.Source, split.Target); quantity = split.Quantity;
        }
        else return null;
        if (request.Source.Kind is not (12 or 13) && request.Target.Kind is not (12 or 13)) return null;
        var owner = source.Binding.Owner;
        Console.WriteLine($"Account bank request: character={owner.Key.CharacterId}; root={source.OperationId:N}; message={message}; "
            + $"from={request.Source.Kind}/{request.Source.Group}/{request.Source.Slot}; to={request.Target.Kind}/{request.Target.Group}/{request.Target.Slot}; quantity={quantity}");
        byte[][] Refused(string text, byte[]? notice = null) => [RequestFailurePackets.Failure(message),
            .. message == InventoryRequests.MoveMessage ? new[] { InventoryPackets.MoveReply(request, false) } : [],
            .. organize is not null ? new[] { InventoryPackets.OrganizeReply([], rejected: true, kind: 12) } : [],
            notice ?? ChannelTextPackets.Literal(text)];
        var bank = businessSessions.GetValueOrDefault(owner)?.BankContext;
        if (bank is null || source.Facts.CurrentHp == 0 || !source.Facts.Npcs.Any(n => n.Authority == bank))
            return Refused("请靠近仓库保管员并重新打开银行。");
        if (bankLayoutRequiresLogin.ContainsKey(owner)) return Refused("账户银行容量已变化，请重新登录刷新。");
        var submitted = false;
        try
        {
            var account = server.MapAccountBank.Read(owner.Key.AccountId, owner.Key.CharacterId);
            if (!businessBanks.TryGetValue(owner, out var shown) || shown.Version != account.Version)
            {
                var refreshFrames = AccountBankOpeningFrames(owner, account);
                if (!bankLayoutRequiresLogin.ContainsKey(owner)) businessBanks[owner] = account;
                return [.. Refused("账户银行已更新，请按刷新后的格子重新操作。"),
                    .. refreshFrames];
            }
            var completed = await StrictInventoryAsync(source.Binding, "account-bank-transfer",
                new("account-bank-transfer", source.OperationId.ToString("N")), new { source.OperationId, request, quantity },
                () =>
                {
                    var plan = server.MapAssets.PlanReservedInventory(owner.Key.AccountId, owner.Key.CharacterId,
                        context => organize is null
                            ? AccountBankInventory.Plan(server.MapInventory, context, owner.Key.CharacterId, account, request, quantity)
                            : AccountBankInventory.Organize(server.MapInventory, context, account, organize));
                    submitted = true;
                    return server.MapAccountBank.Commit(owner.Key.AccountId, owner.Key.CharacterId, plan);
                }, result => (result.Before, result.After), publishInventory: false).ConfigureAwait(false);
            var result = completed.Receipt;
            businessBanks[owner] = result.Account;
            var refresh = result.Account.Inventory.Containers.First(c => c.Kind == InventoryContainerKind.AccountBank);
            var item = result.Account.Inventory.Items.FirstOrDefault(i => i.ContainerId == refresh.Id && i.Slot == 0);
            if (organize is not null)
            {
                return [.. InventoryStatePublisher.Prepare(account.Inventory, result.Account.Inventory,
                        server.MapInventory.GetDefinition, notifyItems: false),
                    InventoryPackets.OrganizeReply([], kind: 12)];
            }
            return [.. message == InventoryRequests.MoveMessage ? new[] { InventoryPackets.MoveReply(result.Reply, true) } : [],
                .. InventoryStatePublisher.Prepare(result.Before, result.After, server.MapInventory.GetDefinition),
                .. InventoryStatePublisher.Prepare(account.Inventory, result.Account.Inventory, server.MapInventory.GetDefinition, notifyItems: false),
                BankPackets.Slot(new(12, refresh.GroupId, 0), item, server.MapInventory.GetDefinition)];
        }
        catch (Exception error) when (error is AccountBankRejectedException
            || !submitted && error is InventoryOperationException or InvalidDataException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Account bank refused: character={owner.Key.CharacterId}; root={source.OperationId:N}; {error.Message}");
            return Refused("银行存取未完成，请确认物品类别及空余格子后重试。",
                error is InventoryOperationException inventoryError ? InventoryPackets.RejectionNotice(inventoryError) : null);
        }
    }
}
