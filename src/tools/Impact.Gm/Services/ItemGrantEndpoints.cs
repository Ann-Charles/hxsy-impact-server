using Impact.Service.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Impact.Gm.Services;

public static class ItemGrantEndpoints
{
    public static void MapItemGrants(this WebApplication app)
    {
        app.MapGet("/api/gm/items/grants", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, ServiceManagementOperation.GrantHistory));
        app.MapPost("/api/gm/items/grant", (HttpContext context, FiveServiceManagement management)
            => management.ForwardAsync(context, ServiceManagementOperation.GrantItems));
    }
    public static void MapRuntimeConfiguration(this WebApplication app)
    {
        app.MapGet("/api/gm/configuration", (HttpContext context, FiveServiceManagement management) => management.ConfigurationAsync(context));
        app.MapPost("/api/gm/configuration", (HttpContext context, FiveServiceManagement management) => management.ConfigurationAsync(context, save: true));
        app.MapPost("/api/gm/configuration/reload", (HttpContext context, FiveServiceManagement management) => management.ConfigurationAsync(context, reload: true));
    }
}
