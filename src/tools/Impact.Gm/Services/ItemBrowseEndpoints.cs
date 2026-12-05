using Impact.Server.Persistence.ClientData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Impact.Gm.Services;

internal static class ItemBrowseEndpoints
{
    public static void MapItemBrowse(this WebApplication app)
    {
        app.MapGet("/api/gm/items", (string? keyword, string? source, string? category, long? itemType,
            bool? unknownType, int? page, int? pageSize, long? qualityCode, bool? unknownQuality,
            ClientItemBrowseCatalog catalog, ILogger<ClientItemBrowseCatalog> logger) =>
            Handle(() => Results.Ok(catalog.Search(keyword ?? "", source ?? "all", category ?? "all", itemType,
                unknownType ?? false, page ?? 1, pageSize ?? 25, qualityCode, unknownQuality ?? false)), logger));
        app.MapGet("/api/gm/items/detail", (string source, string clientKey, ClientItemBrowseCatalog catalog,
            ILogger<ClientItemBrowseCatalog> logger) => Handle(() => catalog.GetDetail(source, clientKey) is { } detail
                ? Results.Ok(detail) : Results.NotFound(new { message = "未找到该来源中的物品。" }), logger));
    }

    private static IResult Handle(Func<IResult> query, ILogger logger)
    {
        try { return query(); }
        catch (ArgumentException) { return Results.BadRequest(new { message = "查询参数无效，请检查来源、分类或分页范围。" }); }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is IOException or InvalidDataException)
        {
            logger.LogError("Item reference lookup unavailable: {ErrorType}", error.GetType().Name);
            return Results.Json(new { message = "资源库不可用或样本校验失败，请检查当前版本的本地资源库。" }, statusCode: 503);
        }
    }
}
