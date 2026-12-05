using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Server.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Impact.Server.Hosting;

public static class RuntimeConfigurationEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static void Map(WebApplication app, ServerRuntimeConfiguration configuration)
    {
        app.MapGet("/api/gm/configuration", () => Results.Json(configuration.Current));
        app.MapPost("/api/gm/configuration", async (HttpContext context) =>
        {
            if (context.Request.Headers["X-Impact-Local-Gm"] != "1") return Results.StatusCode(403);
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(415);
            try
            {
                var edit = await JsonSerializer.DeserializeAsync<ServerConfigurationEdit>(context.Request.Body, Json, context.RequestAborted)
                    ?? throw new ArgumentException("Configuration edit is required.");
                return Results.Json(configuration.Update(edit));
            }
            catch (Exception error) when (error is ArgumentException or JsonException or InvalidDataException or OverflowException)
            { return Results.Json(new { message = error.Message }, statusCode: error is InvalidDataException ? 409 : 400); }
            catch (Exception storageError) when (Impact.Server.Persistence.StorageFailure.IsDatabase(storageError)) { return Results.Json(new { message = "Configuration storage unavailable; refresh to confirm the saved version." }, statusCode: 503); }
        });
        app.MapPost("/api/gm/configuration/reload", (HttpContext context) =>
        {
            if (context.Request.Headers["X-Impact-Local-Gm"] != "1") return Results.StatusCode(403);
            try { configuration.Reload(); return Results.Json(configuration.Current); }
            catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is JsonException or InvalidDataException or OverflowException)
            { return Results.Json(new { message = "Reload rejected; previous configuration retained: " + error.Message }, statusCode: 409); }
        });
    }
}
