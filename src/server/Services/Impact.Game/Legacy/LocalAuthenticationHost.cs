using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Impact.Server.Hosting;

// A loopback launcher endpoint. Game wire formats remain the verified .58 layouts;
// this HTTP API is our local registration/login policy, not an official platform API.
public sealed class LocalAuthenticationHost(LocalAuthenticationService authentication, int port, LocalGmCommands? gm = null,
    ServerRuntimeConfiguration? configuration = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private sealed record Credentials(string? Account, string? Password);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Loopback, port);
            server.Limits.MaxRequestBodySize = 4096;
            server.Limits.MaxConcurrentConnections = 16;
            server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
        });
        await using var app = builder.Build();
        using var concurrency = new SemaphoreSlim(8);
        app.Use(async (context, next) =>
        {
            // The WinForms client sends no Origin. Refuse browser cross-origin writes
            // and unexpected Host values even when a page resolves to loopback.
            if (context.Request.Headers.ContainsKey("Origin")
                || context.Request.Host.Host is not ("127.0.0.1" or "localhost"))
            {
                context.Response.StatusCode = 403;
                context.Response.Headers.Connection = "close";
                return;
            }
            await next(context);
        });
        app.MapGet("/health", () => Results.Json(new { status = "ready" }));
        if (gm is not null) LocalGmEndpoints.Map(app, gm);
        if (configuration is not null) RuntimeConfigurationEndpoints.Map(app, configuration);
        app.MapPost("/api/accounts/register", context => HandleAsync(context, true, concurrency));
        app.MapPost("/api/accounts/login", context => HandleAsync(context, false, concurrency));
        try { await ((IHost)app).RunAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task HandleAsync(HttpContext context, bool register, SemaphoreSlim concurrency)
    {
        if (!context.Request.HasJsonContentType())
        {
            context.Response.Headers.Connection = "close";
            await WriteAsync(context, 415, new { status = "invalid_content_type" });
            return;
        }
        if (context.Request.ContentLength > 4096)
        {
            // Kestrel must not drain/reuse an unread oversized body after this response.
            context.Response.Headers.Connection = "close";
            await WriteAsync(context, 413, new { status = "request_too_large" });
            return;
        }
        if (!await concurrency.WaitAsync(0, context.RequestAborted))
        {
            await WriteAsync(context, 429, new { status = "busy" });
            return;
        }
        try
        {
            Credentials? credentials;
            try
            {
                credentials = await JsonSerializer.DeserializeAsync<Credentials>(context.Request.Body, JsonOptions,
                    context.RequestAborted);
            }
            catch (BadHttpRequestException error) when (error.StatusCode == 413)
            {
                context.Response.Headers.Connection = "close";
                await WriteAsync(context, 413, new { status = "request_too_large" });
                return;
            }
            catch (JsonException)
            {
                await WriteAsync(context, 400, new { status = "invalid_request" });
                return;
            }
            if (credentials is null || credentials.Account is null || credentials.Password is null)
            {
                await WriteAsync(context, 400, new { status = "invalid_request" });
                return;
            }
            if (register)
            {
                var result = authentication.Accounts.Register(credentials.Account, credentials.Password);
                var (http, status) = result.Status switch
                {
                    AccountRegistrationStatus.Success => (200, "registered"),
                    AccountRegistrationStatus.DuplicateAccount => (409, "duplicate_account"),
                    AccountRegistrationStatus.InvalidAccount => (400, "invalid_account"),
                    _ => (400, "invalid_password")
                };
                await WriteAsync(context, http, new { status, existingAccount = result.ExistingAccount });
            }
            else
            {
                var result = authentication.AuthenticateAndIssue(credentials.Account, credentials.Password);
                if (result.Status == AccountLoginStatus.Success)
                    await WriteAsync(context, 200, new { status = "authenticated", token = result.Token, expiresUtc = result.ExpiresUtc });
                else
                {
                    var (http, status) = result.Status switch
                    {
                        AccountLoginStatus.PasswordNotSet => (401, "password_not_set"),
                        AccountLoginStatus.InvalidAccount => (400, "invalid_account"),
                        AccountLoginStatus.InvalidPassword => (400, "invalid_password"),
                        _ => (401, "invalid_credentials")
                    };
                    await WriteAsync(context, http, new { status });
                }
            }
        }
        catch (InvalidOperationException)
        {
            await WriteAsync(context, 503, new { status = "busy" });
        }
        catch (Exception storageError) when (Impact.Server.Persistence.StorageFailure.IsDatabase(storageError))
        {
            await WriteAsync(context, 503, new { status = "unavailable" });
        }
        finally { concurrency.Release(); }
    }

    private static Task WriteAsync<T>(HttpContext context, int statusCode, T payload)
    {
        context.Response.StatusCode = statusCode;
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(payload, context.RequestAborted);
    }
}
