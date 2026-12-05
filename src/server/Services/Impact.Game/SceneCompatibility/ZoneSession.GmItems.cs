using System.Net.Sockets;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    public Task<GmItemGrantResult> GrantGmItemsAsync(GmItemGrantStore grants, GmItemGrantRequest request,
        IGameConnection connection, CancellationToken token)
        => RunRoleOperationAsync("gm-item-grant", () => GrantGmItemsScheduledAsync(grants, request, connection, token),
            token, storageLane: true, source: new("gm-item-grant", request.RequestId),
            requestValue: request, persistence: Impact.Server.Runtime.CommandPersistencePolicy.DurableBeforeSuccess);

    private async Task<GmItemGrantResult> GrantGmItemsScheduledAsync(GmItemGrantStore grants, GmItemGrantRequest request,
        IGameConnection connection, CancellationToken token)
    {
        GmItemGrantStore.Validate(request);
        await EnterAssetOperationAsync(token);
        try
        {
            await CreditMonsterDeathsAsync(connection, token, admitNew: false);
            if (disposed || closing || request.CharacterId != character.Id || !migrationSent
                || !sharedScene.TrySnapshot(sceneLease, out _))
                throw new LocalGmException("目标角色尚未进入场景或连接已关闭，未发放。");
            var receipt = grants.Grant(character.AccountId, request);
            if (receipt.Result.Replayed) return receipt.Result;
            snapshot = receipt.After;
            Log($"GM item committed: request={request.RequestId}, source={request.Source}, key={request.ClientKey}, quantity={request.Quantity}");
            try
            {
                await InventoryStatePublisher.PublishAsync(connection, receipt.Before, receipt.After, inventory.GetDefinition, token);
                return receipt.Result with { SyncStatus = "queued" };
            }
            catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                Log($"GM item synchronization pending: request={request.RequestId}, error={error.GetType().Name}; committed delivery must not be repeated.");
                return receipt.Result with { SyncStatus = "relogin_required" };
            }
        }
        finally { operationGate.Release(); }
    }
}
