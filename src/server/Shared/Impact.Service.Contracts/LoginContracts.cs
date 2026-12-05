using Impact.Server.Domain;

namespace Impact.Service.Contracts;

// Credentials only live in bounded authentication payloads. Diagnostic/string
// conversion must never reveal either password or a launcher/World token.
public sealed record LoginCredentialsRequest(string Account, string Password)
{
    public override string ToString() => "LoginCredentialsRequest(redacted)";
}

public sealed record LauncherLoginResult(AccountLoginStatus Status, string? Token = null, DateTimeOffset? ExpiresUtc = null)
{
    public override string ToString() => $"LauncherLoginResult({Status}, token redacted)";
}

public sealed record LoginConsumeLauncherRequest(GatewayConnectionIdentity Connection, string Account, string LauncherToken)
{
    public override string ToString() => "LoginConsumeLauncherRequest(token redacted)";
}
public sealed record LoginNativeAuthenticationResult(bool Accepted, long? AccountId, string Diagnostic);
public sealed record LoginIssueWorldRequest(GatewayConnectionIdentity Connection, ushort WorldId);
public sealed record LoginWorldTicketResult(bool Accepted, byte[]? Token, DateTimeOffset? ExpiresUtc, string Diagnostic)
{
    public override string ToString() => $"LoginWorldTicketResult({Accepted}, token redacted)";
}
public sealed record LoginConsumeWorldRequest(GatewayConnectionIdentity Connection, byte[] WorldToken)
{
    public override string ToString() => "LoginConsumeWorldRequest(token redacted)";
}
public sealed record LoginWorldIdentityResult(bool Accepted, long? AccountId,
    GatewayConnectionIdentity? OriginatingLogin, string Diagnostic);
public sealed record LoginConnectionClosedRequest(GatewayConnectionIdentity Connection);
