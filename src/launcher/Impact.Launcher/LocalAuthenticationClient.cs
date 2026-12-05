using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Impact.Launcher;

internal sealed class LocalAuthenticationClient : IDisposable
{
    private readonly HttpClient client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("http://127.0.0.1:6545/"),
        Timeout = TimeSpan.FromSeconds(3),
        MaxResponseContentBufferSize = 16 * 1024,
    };

    public async Task<bool> RegisterAsync(string account, string password, CancellationToken cancellationToken)
    {
        var result = await SubmitAsync("api/accounts/register", account, password, cancellationToken);
        if (result.Status != "registered") throw Failure(result.Status);
        return result.ExistingAccount;
    }

    public async Task<string> LoginAsync(string account, string password, CancellationToken cancellationToken)
    {
        var result = await SubmitAsync("api/accounts/login", account, password, cancellationToken);
        if (result.Status != "authenticated") throw Failure(result.Status);
        if (result.Token is null || !Regex.IsMatch(result.Token, "\\A[0-9a-fA-F]{64}\\z") || result.ExpiresUtc <= DateTimeOffset.UtcNow)
            throw new LocalAuthenticationException("账号服务返回的登录票据无效，请重试。");
        return result.Token;
    }

    private async Task<ApiResult> SubmitAsync(string path, string account, string password, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsJsonAsync(path, new { account, password }, cancellationToken);
            var result = await response.Content.ReadFromJsonAsync<ApiResult>(cancellationToken);
            if (result is null) throw new LocalAuthenticationException("登录服务返回的数据无效，请稍后重试。");
            if (!response.IsSuccessStatusCode) throw Failure(result.Status);
            return result;
        }
        catch (HttpRequestException)
        {
            throw new LocalAuthenticationException("无法连接登录服务（127.0.0.1:6545），请确认服务已运行后重试。");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LocalAuthenticationException("登录服务响应超时，请稍后重试。");
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new LocalAuthenticationException("登录服务返回的数据无效，请稍后重试。");
        }
    }

    private static LocalAuthenticationException Failure(string? status) => new(status switch
    {
        "invalid_account" => "账号请使用 1–32 位英文字母或数字。",
        "invalid_password" => "密码请使用 8–128 个非控制字符。",
        "duplicate_account" => "这个本地账号已经注册，请直接登录。",
        "invalid_credentials" => "账号或密码错误，请检查后重试。",
        "password_not_set" => "这个原本地账号尚未设置密码，请使用同名账号注册，原角色会保留。",
        _ => "账号服务未能完成请求，请重试。",
    });

    public void Dispose() => client.Dispose();

    private sealed record ApiResult(string? Status, bool ExistingAccount = false, string? Token = null, DateTimeOffset ExpiresUtc = default);
}

internal sealed class LocalAuthenticationException(string message) : Exception(message);
