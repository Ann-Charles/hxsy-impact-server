using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Impact.Gm.Services;

public static class ServerManagementEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static void MapServerManagement(this WebApplication app, ServerManagementService service)
    {
        app.MapGet("/api/gm/server", async (HttpContext context) =>
        {
            try
            {
                return Results.Json(new
                {
                    state = await service.StateAsync(context.RequestAborted,
                context.Request.Query["refresh"] == "true"),
                    operation = service.Current()
                });
            }
            catch (Exception error) when (error is IOException or JsonException or OperationCanceledException or System.ComponentModel.Win32Exception)
            { return Results.Json(new { message = error is OperationCanceledException ? "服务端状态读取超时，请稍后刷新。" : error.Message }, statusCode: 503); }
        });
        app.MapGet("/api/gm/server/operations/current", () =>
        {
            try { return Results.Json(service.Current()); }
            catch (Exception error) when (error is IOException or JsonException)
            { return Results.Json(new { message = "操作状态读取失败，请刷新运行状态和查看日志。" }, statusCode: 503); }
        });
        app.MapPost("/api/gm/server/operations", async (HttpContext context) =>
        {
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(415);
            try
            {
                var request = await JsonSerializer.DeserializeAsync<ServerOperationRequest>(context.Request.Body, Json, context.RequestAborted)
                    ?? throw new ArgumentException("请选择服务端操作。");
                return Results.Json(service.Start(request), statusCode: 202);
            }
            catch (ArgumentException error) { return Results.Json(new { message = error.Message }, statusCode: 400); }
            catch (JsonException) { return Results.Json(new { message = "服务端操作格式无效。" }, statusCode: 400); }
            catch (InvalidOperationException error) { return Results.Json(new { message = error.Message }, statusCode: 409); }
            catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
            { return Results.Json(new { message = "操作提交未确认，请刷新当前操作；不要重复提交新编号。" }, statusCode: 503); }
        });
    }
}
