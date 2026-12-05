using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Impact.Server.Persistence;
using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public static class LocalGmEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static void Map(WebApplication app, LocalGmCommands commands)
    {
        app.MapPost("/api/gm/presentation/preview", async (HttpContext context) =>
        {
            if (context.Request.Headers["X-Impact-Local-Gm"] != "1")
                return Results.Json(new { message = "Local GM header required." }, statusCode: 403);
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(415);
            try
            {
                var request = await JsonSerializer.DeserializeAsync<LocalGmPresentation>(context.Request.Body,
                    JsonOptions, context.RequestAborted) ?? throw new LocalGmException("表现请求不能为空。", 400);
                return Results.Json(await commands.PresentAsync(request, context.RequestAborted));
            }
            catch (LocalGmException error) { return Results.Json(new { message = error.Message }, statusCode: error.StatusCode); }
            catch (JsonException) { return Results.Json(new { message = "表现请求格式无效。" }, statusCode: 400); }
            catch (BadHttpRequestException error) { return Results.Json(new { message = "表现请求格式无效。" }, statusCode: error.StatusCode); }
            catch (InvalidDataException error) { return Results.Json(new { message = error.Message }, statusCode: 409); }
        });
        app.MapGet("/api/gm/items/grants", () => Results.Json(new { items = commands.GrantHistory() }));
        app.MapPost("/api/gm/items/grant", async (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Headers["X-Impact-Local-Gm"] != "1")
                return Results.Json(new { message = "Local GM header required." }, statusCode: 403);
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(415);
            try
            {
                var request = await JsonSerializer.DeserializeAsync<GmItemGrantRequest>(context.Request.Body, JsonOptions,
                    context.RequestAborted) ?? throw new ArgumentException("发放单不能为空。");
                return Results.Json(await commands.GrantAsync(request, context.RequestAborted));
            }
            catch (LocalGmException error) { return Results.Json(new { message = error.Message }, statusCode: error.StatusCode); }
            catch (ArgumentException error) { return Results.Json(new { message = error.Message }, statusCode: 400); }
            catch (JsonException) { return Results.Json(new { message = "发放单格式无效。" }, statusCode: 400); }
            catch (BadHttpRequestException error) { return Results.Json(new { message = "发放单格式无效。" }, statusCode: error.StatusCode); }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { return Results.Json(new { message = error.Message }, statusCode: 409); }
            catch (InventoryOperationException error)
            {
                return Results.Json(new
                {
                    message = error.Error == InventoryError.StackFull
                ? "背包空间不足，整单已回滚，没有发放物品。" : "发放失败：" + error.Message
                }, statusCode: 409);
            }
            catch (Exception storageError) when (Impact.Server.Persistence.StorageFailure.IsDatabase(storageError)) { return Results.Json(new { message = "本地数据库不可用；请使用原发放单重试确认结果。" }, statusCode: 503); }
        });
        app.MapGet("/api/gm/online", async (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Json(new { characters = await commands.OnlineAsync(context.RequestAborted) });
        });
        app.MapPost("/api/gm/command", async (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Headers["X-Impact-Local-Gm"] != "1")
                return Results.Json(new { status = "local_gm_header_required" }, statusCode: 403);
            if (!context.Request.HasJsonContentType())
                return Results.Json(new { status = "json_required" }, statusCode: 415);
            try
            {
                var request = await JsonSerializer.DeserializeAsync<LocalGmCommand>(context.Request.Body, JsonOptions,
                    context.RequestAborted) ?? throw new LocalGmException("A command is required.", 400);
                return Results.Json(await commands.ExecuteAsync(request, context.RequestAborted));
            }
            catch (LocalGmException error) { return Results.Json(new { status = "refused", message = error.Message }, statusCode: error.StatusCode); }
            catch (JsonException) { return Results.Json(new { status = "invalid_request" }, statusCode: 400); }
            catch (BadHttpRequestException error) { return Results.Json(new { status = "invalid_request" }, statusCode: error.StatusCode); }
            catch (InvalidDataException error) { return Results.Json(new { status = "state_conflict", message = error.Message }, statusCode: 409); }
            catch (Exception storageError) when (Impact.Server.Persistence.StorageFailure.IsDatabase(storageError)) { return Results.Json(new { status = "storage_unavailable" }, statusCode: 503); }
        });
    }
}
