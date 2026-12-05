using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Server.Domain;
using Impact.Service.Contracts;
using Impact.Service.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Impact.Gateway;

public sealed partial class GatewayApplication
{
    private static readonly JsonSerializerOptions HttpJson = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private sealed record Credentials(string? Account, string? Password)
    { public override string ToString() => "Gateway credentials redacted"; }
    private WebApplication CreateAuthenticationHost()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] }); builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Parse(options.ListenAddress), options.AuthenticationPort);
            server.Limits.MaxRequestBodySize = 4096; server.Limits.MaxConcurrentConnections = 16;
            server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
        });
        var app = builder.Build(); var concurrency = new SemaphoreSlim(options.MaximumHttpAuthenticationRequests);
        app.Use(async (context, next) =>
        {
            var host = context.Request.Host.Host;
            var allowedHost = host is ("127.0.0.1" or "localhost")
                || string.Equals(host, options.ResolvedPublicAddress, StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, options.ListenAddress, StringComparison.OrdinalIgnoreCase);
            if (context.Request.Headers.ContainsKey("Origin") || !allowedHost)
            { context.Response.StatusCode = 403; context.Response.Headers.Connection = "close"; return; }
            await next(context).ConfigureAwait(false);
        });
        app.MapGet("/health", () => Results.Json(new { status = AdmitsNewWork ? "ready" : "degraded", role = "Gateway" }));
        app.MapPost("/api/accounts/register", context => HandleCredentialsAsync(context, true, concurrency));
        app.MapPost("/api/accounts/login", context => HandleCredentialsAsync(context, false, concurrency));
        return app;
    }
    private async Task HandleCredentialsAsync(HttpContext context, bool register, SemaphoreSlim concurrency)
    {
        if (!AdmitsNewWork) { await WriteHttpAsync(context, 503, new { status = "unavailable" }).ConfigureAwait(false); return; }
        if (!context.Request.HasJsonContentType())
        { context.Response.Headers.Connection = "close"; await WriteHttpAsync(context, 415, new { status = "invalid_content_type" }).ConfigureAwait(false); return; }
        if (context.Request.ContentLength > 4096)
        { context.Response.Headers.Connection = "close"; await WriteHttpAsync(context, 413, new { status = "request_too_large" }).ConfigureAwait(false); return; }
        if (!await concurrency.WaitAsync(0, context.RequestAborted).ConfigureAwait(false))
        { await WriteHttpAsync(context, 429, new { status = "busy" }).ConfigureAwait(false); return; }
        Interlocked.Increment(ref httpPending);
        try
        {
            Credentials? credentials;
            try { credentials = await JsonSerializer.DeserializeAsync<Credentials>(context.Request.Body, HttpJson, context.RequestAborted).ConfigureAwait(false); }
            catch (BadHttpRequestException error) when (error.StatusCode == 413)
            { context.Response.Headers.Connection = "close"; await WriteHttpAsync(context, 413, new { status = "request_too_large" }).ConfigureAwait(false); return; }
            catch (JsonException) { await WriteHttpAsync(context, 400, new { status = "invalid_request" }).ConfigureAwait(false); return; }
            if (credentials?.Account is null || credentials.Password is null)
            { await WriteHttpAsync(context, 400, new { status = "invalid_request" }).ConfigureAwait(false); return; }
            var args = new LoginCredentialsRequest(credentials.Account, credentials.Password);
            if (register)
            {
                var currentLogin = await GetCurrentLoginAsync().ConfigureAwait(false);
                var result = await currentLogin.InvokeAsync<LoginCredentialsRequest, AccountRegistrationResult>(ServiceRpcOperation.LoginRegister,
                    Guid.NewGuid(), args, context.RequestAborted).ConfigureAwait(false);
                var (statusCode, status) = result.Status switch
                {
                    AccountRegistrationStatus.Success => (200, "registered"), AccountRegistrationStatus.DuplicateAccount => (409, "duplicate_account"),
                    AccountRegistrationStatus.InvalidAccount => (400, "invalid_account"), _ => (400, "invalid_password")
                };
                await WriteHttpAsync(context, statusCode, new { status, existingAccount = result.ExistingAccount }).ConfigureAwait(false);
            }
            else
            {
                var currentLogin = await GetCurrentLoginAsync().ConfigureAwait(false);
                var result = await currentLogin.InvokeAsync<LoginCredentialsRequest, LauncherLoginResult>(ServiceRpcOperation.LoginAuthenticate,
                    Guid.NewGuid(), args, context.RequestAborted).ConfigureAwait(false);
                if (result.Status == AccountLoginStatus.Success)
                    await WriteHttpAsync(context, 200, new { status = "authenticated", token = result.Token, expiresUtc = result.ExpiresUtc }).ConfigureAwait(false);
                else
                {
                    var (statusCode, status) = result.Status switch
                    {
                        AccountLoginStatus.PasswordNotSet => (401, "password_not_set"), AccountLoginStatus.InvalidAccount => (400, "invalid_account"),
                        AccountLoginStatus.InvalidPassword => (400, "invalid_password"), _ => (401, "invalid_credentials")
                    };
                    await WriteHttpAsync(context, statusCode, new { status }).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error) when (error is ServiceRpcException or IOException or OperationCanceledException)
        {
            if (!context.RequestAborted.IsCancellationRequested) await WriteHttpAsync(context, 503, new { status = "unavailable" }).ConfigureAwait(false);
        }
        finally { Interlocked.Decrement(ref httpPending); concurrency.Release(); }
    }
    private static Task WriteHttpAsync<T>(HttpContext context, int statusCode, T payload)
    {
        context.Response.StatusCode = statusCode; context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(payload, context.RequestAborted);
    }
}
