using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameApplication
{
    private ServiceManagementResult OfflineMapMove(ServiceManagementRequest request)
    {
        var applying = request.Operation == ServiceManagementOperation.OfflineMapMoveApply;
        var apply = applying ? ArchiveDomainJson.Decode<GmOfflineMapMoveApply>(request.Arguments) : null;
        if (applying && apply is null) throw new ArgumentException("离线地图迁移请求不能为空。");
        var selection = apply?.Selection ?? ArchiveDomainJson.Decode<GmOfflineMapMoveSelection>(request.Arguments);
        GmOfflineMapMoveStore.Validate(selection);
        if (applying && apply!.RequestId != request.RequestId)
            throw new ArgumentException("离线地图迁移操作单号不一致。");
        if (kernel!.MapAssets.TryRead(selection.AccountId, selection.CharacterId, out _))
            return Result(409, new { message = "角色仍在线，请退出游戏、完成保存后重新预览。" });
        var archive = kernel.ManagementDatabase.Archive!;
        try
        {
            archive.RequireResolvedRoleOperations(selection.AccountId, selection.CharacterId,
                applying ? ArchiveBusinessOperation.GmOfflineMapMoveApply : null);
            return applying
                ? Result(200, archive.Invoke<GmOfflineMapMoveResult>(ArchiveBusinessOperation.GmOfflineMapMoveApply,
                    apply!, selection.AccountId, selection.CharacterId))
                : Result(200, archive.Invoke<GmOfflineMapMovePreview>(ArchiveBusinessOperation.GmOfflineMapMovePreview,
                    selection, selection.AccountId, selection.CharacterId));
        }
        catch (CharacterAssetUnavailableException)
        {
            return Result(409, new { message = "角色有尚未确认的原业务操作，请保留原操作编号并完成恢复。" });
        }
    }
}
