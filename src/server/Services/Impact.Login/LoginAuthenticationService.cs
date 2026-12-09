using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Login;

public sealed record LoginAccountVerification(AccountLoginResult Result, DateTimeOffset ExpiresUtc);

public interface ILoginAccountStorage
{
    Task<AccountRegistrationResult> RegisterAsync(Guid requestId, LoginCredentialsRequest credentials, CancellationToken cancellationToken);
    Task<LoginAccountVerification> AuthenticateAsync(Guid requestId, LoginCredentialsRequest credentials, CancellationToken cancellationToken);
}

public sealed class LoginAuthenticationService(ILoginAccountStorage accounts, LoginTicketAuthority tickets)
{
    public Task<AccountRegistrationResult> RegisterAsync(Guid requestId, LoginCredentialsRequest credentials, CancellationToken cancellationToken)
    {
        if (!AccountCredentialPolicy.ValidAccount(credentials.Account)) return Task.FromResult(new AccountRegistrationResult(AccountRegistrationStatus.InvalidAccount));
        if (!AccountCredentialPolicy.ValidPassword(credentials.Password)) return Task.FromResult(new AccountRegistrationResult(AccountRegistrationStatus.InvalidPassword));
        return accounts.RegisterAsync(requestId, credentials, cancellationToken);
    }

    public async Task<LauncherLoginResult> AuthenticateAndIssueAsync(Guid requestId, LoginCredentialsRequest credentials,
        CancellationToken cancellationToken)
    {
        if (!AccountCredentialPolicy.ValidAccount(credentials.Account)) return new(AccountLoginStatus.InvalidAccount);
        if (!AccountCredentialPolicy.ValidPassword(credentials.Password)) return new(AccountLoginStatus.InvalidPassword);
        var verification = await accounts.AuthenticateAsync(requestId, credentials, cancellationToken).ConfigureAwait(false);
        var result = verification.Result;
        return result.Status == AccountLoginStatus.Success && result.AccountId is { } account
            ? tickets.IssueLauncher(credentials.Account, account, verification.ExpiresUtc) : new(result.Status);
    }

    public async Task<LoginNativeAuthenticationResult> AuthenticateNativePasswordAsync(Guid requestId,
        LoginConsumeLauncherRequest request, CancellationToken cancellationToken)
    {
        if (!AccountCredentialPolicy.ValidAccount(request.Account) || !AccountCredentialPolicy.ValidPassword(request.LauncherToken))
            return new(false, null, "Native credentials are invalid.");
        var verification = await accounts.AuthenticateAsync(requestId,
            new(request.Account, request.LauncherToken), cancellationToken).ConfigureAwait(false);
        return verification.Result.Status == AccountLoginStatus.Success && verification.Result.AccountId is { } account
            ? tickets.RegisterNativeSession(request.Connection, account)
            : new(false, null, "Native credentials were refused.");
    }
}
