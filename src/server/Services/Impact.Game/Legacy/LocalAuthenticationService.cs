using Impact.Login;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Service.Contracts;

namespace Impact.Server.Hosting;

// Compatibility-only adapter for the existing embedded authentication mode.
// The migrated Gateway path calls the independent Login service and never
// invokes this adapter as an IPC-failure fallback or second ticket authority.
public sealed class LocalAuthenticationService(LocalAccountStore accounts, TimeProvider? timeProvider = null)
{
    public LocalAccountStore Accounts { get; } = accounts;
    private readonly LoginTicketAuthority tickets = new(timeProvider);

    public LauncherLoginResult AuthenticateAndIssue(string account, string password)
    {
        var result = Accounts.Authenticate(account, password);
        return result.Status == AccountLoginStatus.Success && result.AccountId is { } accountId
            ? tickets.IssueLauncher(account, accountId) : new(result.Status);
    }
    public bool TryConsume(string account, string token, out long accountId)
        => tickets.TryConsumeLauncher(account, token, out accountId);
}
