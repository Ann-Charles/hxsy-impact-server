using Impact.Persistence.Contracts;
using System.Text.Json;
using Impact.Server.Hosting;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Runtime;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    internal async Task<ServiceManagementResult> ManageMapAsync(ServiceManagementRequest request)
    {
        var result = await map.InvokeAsync<ServiceManagementRequest, ServiceManagementResult>(ServiceRpcOperation.MapManagement,
            request.RequestId, request, CancellationToken.None).ConfigureAwait(false);
        if (request.Operation != ServiceManagementOperation.Online || result.StatusCode != 200) return result;
        var online = result.Body.GetProperty("characters").Deserialize<LocalGmState[]>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        var characters = online.Select(state =>
        {
            var character = businessCharacters.Values.SingleOrDefault(value => value.Id == state.CharacterId);
            if (character is null || !server.MapAssets.TryRead(character.AccountId, character.Id, out var assets) || assets is null) return state;
            return state with { Model = GameGmPresentationBusiness.ModelPath(character), Experience = assets.Profile.Experience, Level = assets.Profile.Level };
        }).ToArray();
        return new(200, ArchiveJson.ToElement(new { characters }));
    }

    internal async Task<GmItemGrantResult> GrantManagementAsync(GmItemGrantRequest request)
    {
        GmItemGrantStore.Validate(request);
        var grants = server.ManagementGrants;
        if (grants.FindReplay(request) is { } replay) return replay;
        var binding = routes.Values.Where(route => route.Admission.IsCompletedSuccessfully && route.Retirement is null)
            .Select(route => route.Admission.Result.Binding).SingleOrDefault(value => value.Owner.Key.CharacterId == request.CharacterId)
            ?? throw new LocalGmException("目标角色未在线，请先进入场景。", 404);
        var completed = await StrictInventoryAsync(binding, "gm-item-grant", new("gm-item-grant", request.RequestId), request,
            () => grants.Grant(binding.Owner.Key.AccountId, request),
            receipt => receipt.Result.Replayed ? (null, null) : (receipt.Before, receipt.After)).ConfigureAwait(false);
        return completed.Receipt.Result.Replayed ? completed.Receipt.Result
            : completed.Receipt.Result with { SyncStatus = completed.Queued ? "queued" : "relogin_required" };
    }
}
