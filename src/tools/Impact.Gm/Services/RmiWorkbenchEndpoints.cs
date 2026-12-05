using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Impact.Gm.Services;

internal static class RmiWorkbenchEndpoints
{
    public static void MapRmiWorkbench(this WebApplication app)
    {
        app.MapGet("/api/gm/rmi", (RmiWorkbenchService service, ILogger<RmiWorkbenchService> logger) =>
            Handle(() => Results.Ok(service.GetOverview()), logger));
        app.MapGet("/api/gm/rmi/source", (string? path, RmiWorkbenchService service, ILogger<RmiWorkbenchService> logger) =>
            Handle(() => Results.Ok(service.ReadSource(path)), logger));
        app.MapGet("/api/gm/rmi/{channel}/{ordinal:int}", (string channel, int ordinal, RmiWorkbenchService service, ILogger<RmiWorkbenchService> logger) =>
            Handle(() => service.GetDetail(channel, ordinal) is { } detail ? Results.Ok(detail) :
                Results.NotFound(new { message = "该通道未登记此RMI序号。" }), logger));
    }

    private static IResult Handle(Func<IResult> query, ILogger logger)
    {
        try { return query(); }
        catch (ArgumentException error) { return Results.BadRequest(new { message = error.Message }); }
        catch (FileNotFoundException error) { return Results.NotFound(new { message = error.Message }); }
        catch (Exception error) when (error is RmiWorkbenchUnavailableException or IOException or UnauthorizedAccessException)
        {
            logger.LogError("RMI read-only lookup unavailable: {ErrorType}", error.GetType().Name);
            return Results.Json(new { message = error is RmiWorkbenchUnavailableException ? error.Message : "资料文件暂时不可读取。" }, statusCode: 503);
        }
    }
}
