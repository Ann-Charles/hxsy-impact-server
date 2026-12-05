using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Impact.Gm.Services;

internal static class PresentationEndpoints
{
    public static void MapPresentation(this WebApplication app)
    {
        app.MapGet("/api/gm/presentation/resources", (string? kind, string? keyword, string? model,
            int? page, int? pageSize, ClientPresentationBrowseCatalog catalog) =>
        {
            try { return Results.Ok(catalog.Search(kind ?? "effect", keyword ?? "", model ?? "char/g.kfm", page ?? 1, pageSize ?? 25)); }
            catch (ArgumentException error) { return Results.BadRequest(new { message = error.Message }); }
            catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is IOException or InvalidDataException)
            { return Results.Json(new { message = "资源库不可用或当前样本校验失败。" }, statusCode: 503); }
        });
        app.MapGet("/api/gm/presentation/online", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, ServiceManagementOperation.Online));
        app.MapPost("/api/gm/presentation/preview", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, ServiceManagementOperation.Presentation));
    }
}
