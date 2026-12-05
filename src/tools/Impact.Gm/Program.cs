using System.Net;
using Impact.Gm.Services;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

if (args.FirstOrDefault() == "--mall-import")
{
    MallImportCommand.Run(args);
    return;
}
if (args.FirstOrDefault() == "--mall-seed-all")
{
    MallImportCommand.RunSeedAll(args);
    return;
}

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});
builder.WebHost.ConfigureKestrel(server =>
{
    var port = builder.Configuration["port"] is { } value ? int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : 6580;
    if (port is < 1024 or > 65535) throw new ArgumentException("GM port must be 1024..65535.");
    server.Listen(IPAddress.Loopback, port);
    server.Limits.MaxRequestBodySize = 8192;
});
builder.Services.AddSingleton<IGmGateway, PlaceholderGmGateway>();
var workspace = Environment.CurrentDirectory;
if (!File.Exists(Path.Combine(workspace, "AGENTS.md")))
    throw new DirectoryNotFoundException("Run GM from the workspace root.");
builder.Services.AddSingleton(new RmiWorkbenchService(workspace));
builder.Services.AddSingleton(new ServerManagementService(workspace));
var resources = ClientResourceIdentity.OpenData(workspace);
builder.Services.AddSingleton(new ClientItemBrowseCatalog(resources));
await using var databases = await BusinessRuntimeSettings.LoadForGameAsync(workspace, clientRole: "gm");
var businessPath = databases.Business;
builder.Services.AddSingleton(new FiveServiceManagement(workspace, businessPath));
builder.Services.AddSingleton(new GmManagementStore(businessPath));
builder.Services.AddSingleton(new ItemMallManagementStore(databases.Mall));
builder.Services.AddSingleton(new LocalAccountStore(businessPath));
builder.Services.AddSingleton(new ClientPresentationBrowseCatalog(resources));
builder.Services.AddSingleton(new ClientItemCatalog(new ClientDataCatalog(resources), resources));
var app = builder.Build();
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/api/gm/mall/import" &&
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
        bodyLimit.MaxRequestBodySize = 6_000_000;
    if (context.Request.Path is var configurationPath &&
        (configurationPath == "/api/gm/mall/tree" || configurationPath == "/api/gm/mall/activities") &&
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } configurationLimit)
        configurationLimit.MaxRequestBodySize = 128_000;
    // A full captured product retains two UTF-8 strings plus explicit quota metadata.
    if (context.Request.Path == "/api/gm/mall/save" &&
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } productLimit)
        productLimit.MaxRequestBodySize = 32_000;
    if (context.Request.Host.Host is not ("127.0.0.1" or "localhost"))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; frame-ancestors 'none'; form-action 'self'";
    context.Response.Headers.CacheControl = "no-store";
    if (HttpMethods.IsPost(context.Request.Method) &&
        (context.Request.Headers["X-GM-Action"] != "local" ||
         (context.Request.Headers.Origin.Count > 0 && context.Request.Headers.Origin != $"http://{context.Request.Host}")))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/gm/status", async (CancellationToken token) => Results.Ok(new
{
    mode = "local-resources",
    connected = await app.Services.GetRequiredService<FiveServiceManagement>().ConnectedAsync(token),
    modules = new[] { "accounts", "characters", "items", "mall", "presentation", "rmi", "dungeons", "server" },
    localBusiness = true,
    storageProvider = databases.Provider,
    businessTarget = databases.Business.ToString(),
    mallTarget = databases.Mall.ToString()
}));
app.MapManagement();
app.MapItemBrowse();
app.MapItemGrants();
app.MapRuntimeConfiguration();
app.MapMallManagement();
app.MapPresentation();
app.MapRmiWorkbench();
app.MapServerManagement(app.Services.GetRequiredService<ServerManagementService>());
app.MapGet("/api/gm/dungeons", async (string? keyword, IGmGateway gateway, CancellationToken cancellationToken) =>
    PendingResponse(await gateway.FindDungeonsAsync(keyword ?? "", cancellationToken)));
// Pending routes never consume bodies or perform mutations.
foreach (var route in new[] { "/api/gm/accounts/change", "/api/gm/dungeons/change" })
    app.MapPost(route, () => PendingResponse(new GmResult(GmResultStatus.NotImplemented, PlaceholderGmGateway.PendingMessage)));
await app.RunAsync();

static IResult PendingResponse(GmResult result) => Results.Json(
    new { status = "not_implemented", message = result.Message }, statusCode: StatusCodes.Status501NotImplemented);
