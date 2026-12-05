using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

namespace Impact.Game;

internal sealed partial class GameApplication : IServiceManagementApplication
{
    public async ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
    {
        try
        {
            if (ready == 0 || closed != 0 || kernel is null || mapBridge is null)
                return Result(503, new { message = "Game 尚未就绪或正在排空。" });
            switch (request.Operation)
            {
                case ServiceManagementOperation.OfflineMapMovePreview:
                case ServiceManagementOperation.OfflineMapMoveApply:
                    return OfflineMapMove(request);
                case ServiceManagementOperation.QuestRetestPreview:
                    var selection = ArchiveDomainJson.Decode<GmQuestRetestSelection>(request.Arguments);
                    GmQuestRetestStore.Validate(selection);
                    return Result(200, kernel.ManagementDatabase.Archive!.Invoke<GmQuestRetestPreview>(
                        ArchiveBusinessOperation.GmQuestRetestPreview, selection, selection.AccountId, selection.CharacterId));
                case ServiceManagementOperation.QuestRetestApply:
                    var retest = ArchiveDomainJson.Decode<GmQuestRetestApply>(request.Arguments);
                    if (retest.RequestId != request.RequestId) throw new ArgumentException("重测操作单号不一致。");
                    if (kernel.MapAssets.TryRead(retest.Selection.AccountId, retest.Selection.CharacterId, out _))
                        return Result(409, new { message = "角色仍在线，请退出游戏、完成保存后重新预览。" });
                    return Result(200, kernel.ManagementDatabase.Archive!.Invoke<GmQuestRetestResult>(
                        ArchiveBusinessOperation.GmQuestRetestApply, retest, retest.Selection.AccountId, retest.Selection.CharacterId));
                case ServiceManagementOperation.Online:
                case ServiceManagementOperation.Presentation:
                    return await mapBridge.ManageMapAsync(request).ConfigureAwait(false);
                case ServiceManagementOperation.GrantHistory:
                    return Result(200, new { items = kernel.ManagementGrants.History() });
                case ServiceManagementOperation.GrantItems:
                    var grant = ArchiveDomainJson.Decode<GmItemGrantRequest>(request.Arguments);
                    if (grant.RequestId != request.RequestId.ToString("D")) throw new ArgumentException("发放单与管理请求编号不一致。");
                    return Result(200, await mapBridge.GrantManagementAsync(grant).ConfigureAwait(false));
                case ServiceManagementOperation.ConfigurationRead:
                    return ConfigurationResult();
                case ServiceManagementOperation.ConfigurationReload:
                    kernel.ManagementConfiguration.Reload();
                    return ConfigurationResult();
                case ServiceManagementOperation.MallSnapshotRead:
                case ServiceManagementOperation.MallSnapshotReload:
                    if(request.Operation==ServiceManagementOperation.MallSnapshotReload) kernel.ManagementMall.ReloadManagedSnapshot();
                    var mall = kernel.ManagementMall.ManagedSnapshot;
                    return Result(200,new { mall.Revision, configurationHash=ItemMallManagementStore.ContentHash(mall) });
                default: throw new ArgumentException("不支持的管理操作。");
            }
        }
        catch (LocalGmException error) { return Result(error.StatusCode, new { message = error.Message }); }
        catch (Exception error) when (error is ArgumentException or JsonException)
        { return Result(400, new { message = "管理请求格式或参数无效。" }); }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException)
        { return Result(409, new { message = "管理请求与当前归属、资源或配置版本冲突，请刷新后确认。" }); }
    }
    private static ServiceManagementResult Result(int status, object value) => new(status, ArchiveDomainJson.Encode(value));
    private ServiceManagementResult ConfigurationResult()
    {
        var current = kernel!.ManagementConfiguration.Current;
        return Result(200, new { current.Revision, configurationHash = ServerRuntimeConfiguration.ContentHash(current) });
    }
}
