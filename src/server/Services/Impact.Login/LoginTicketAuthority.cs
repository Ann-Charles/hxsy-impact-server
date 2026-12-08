using System.Net;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Login;

// The same one-use ticket algorithm is used by the legacy adapter and migrated
// Login authority. No password, SQL, socket or Game/Map state lives here.
public sealed class LoginTicketAuthority(TimeProvider? timeProvider = null, int maximumTickets = 256)
{
    private readonly object gate = new();
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<string, LauncherTicket> launchers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LauncherTicket> reusableNativeTokens = new(StringComparer.Ordinal);
    private readonly Dictionary<GatewayConnectionIdentity, NativeSession> native = new();
    private readonly Dictionary<string, WorldTicket> worlds = new(StringComparer.Ordinal);
    private sealed record LauncherTicket(string Account, long AccountId, DateTimeOffset ExpiresUtc);
    private sealed record NativeSession(long AccountId, DateTimeOffset ExpiresUtc);
    private sealed record WorldTicket(long AccountId, GatewayConnectionIdentity OriginatingLogin, DateTimeOffset ExpiresUtc);

    public LauncherLoginResult IssueLauncher(string account, long accountId, DateTimeOffset? proofExpiresUtc = null)
    {
        if (!AccountCredentialPolicy.ValidAccount(account) || accountId <= 0) throw new InvalidDataException("Launcher authority requires a verified account.");
        lock (gate)
        {
            var now = clock.GetUtcNow(); Prune(now);
            if (launchers.Count >= maximumTickets) throw new InvalidOperationException("Login ticket capacity is full.");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var expires = proofExpiresUtc is { } proof && proof < now.AddMinutes(10) ? proof : now.AddMinutes(10);
            if (expires <= now) throw new LoginAccountUnavailableException("The original authentication proof expired before ticket publication.");
            launchers.Add(token, new(account, accountId, expires));
            return new(AccountLoginStatus.Success, token, expires);
        }
    }

    public bool TryConsumeLauncher(string account, string token, out long accountId)
    {
        lock (gate) return ConsumeLauncher(account, token, clock.GetUtcNow(), out accountId);
    }
    private bool ConsumeLauncher(string account, string token, DateTimeOffset now, out long accountId)
    {
        accountId = 0;
        if (string.IsNullOrEmpty(token) || token.Length != 64 || !launchers.TryGetValue(token, out var ticket)) return false;
        if (ticket.ExpiresUtc <= now) { launchers.Remove(token); return false; }
        if (!string.Equals(account, ticket.Account, StringComparison.Ordinal)) return false;
        launchers.Remove(token); accountId = ticket.AccountId; return true;
    }

    public LoginNativeAuthenticationResult ConsumeForNative(LoginConsumeLauncherRequest request)
    {
        request.Connection.Validate();
        if (request.Connection.Endpoint != ClientEndpoint.Login) throw new InvalidDataException("Native authentication requires its actual Login connection.");
        lock (gate)
        {
            var now = clock.GetUtcNow(); Prune(now);
            if (native.ContainsKey(request.Connection)) return new(false, null, "This native connection was already authenticated.");
            if (native.Count >= maximumTickets) throw new InvalidOperationException("Native login capacity is full.");
            if (ConsumeLauncher(request.Account, request.LauncherToken, now, out var account))
            {
                foreach (var old in reusableNativeTokens.Where(pair => pair.Value.AccountId == account).Select(pair => pair.Key).ToArray())
                    reusableNativeTokens.Remove(old);
                reusableNativeTokens[request.LauncherToken] = new(request.Account, account, now.AddHours(12));
            }
            else if (reusableNativeTokens.TryGetValue(request.LauncherToken, out var reused)
                && reused.ExpiresUtc > now && string.Equals(request.Account, reused.Account, StringComparison.Ordinal))
            {
                reusableNativeTokens[request.LauncherToken] = reused with { ExpiresUtc = now.AddHours(12) };
                account = reused.AccountId;
            }
            else
            {
                return new(false, null, "The launcher ticket is expired, unknown or does not belong to this account.");
            }
            native.Add(request.Connection, new(account, now.AddMinutes(3)));
            return new(true, account, "The original native connection is authenticated.");
        }
    }

    public LoginNativeAuthenticationResult RegisterNativeSession(GatewayConnectionIdentity connection, long accountId)
    {
        connection.Validate();
        if (connection.Endpoint != ClientEndpoint.Login) throw new InvalidDataException("Native authentication requires its actual Login connection.");
        if (accountId <= 0) return new(false, null, "Native authentication requires a verified account.");
        lock (gate)
        {
            var now = clock.GetUtcNow(); Prune(now);
            if (native.ContainsKey(connection)) return new(false, null, "This native connection was already authenticated.");
            if (native.Count >= maximumTickets) throw new InvalidOperationException("Native login capacity is full.");
            native.Add(connection, new(accountId, now.AddMinutes(3)));
            return new(true, accountId, "The original native connection is authenticated.");
        }
    }

    public LoginWorldTicketResult IssueWorld(LoginIssueWorldRequest request, IPAddress address, ushort port)
    {
        request.Connection.Validate();
        if (request.Connection.Endpoint != ClientEndpoint.Login || request.WorldId != 1 || address.Equals(IPAddress.Any)
            || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || port == 0)
            return new(false, null, null, "The selected local world or endpoint is invalid.");
        lock (gate)
        {
            var now = clock.GetUtcNow(); Prune(now);
            if (!native.TryGetValue(request.Connection, out var session)) return new(false, null, null, "The original native authentication is absent or expired.");
            if (worlds.Count >= maximumTickets) throw new InvalidOperationException("World ticket capacity is full.");
            var token = LocalEndpointTicketCodec.Create(address, port);
            var expires = now.AddMinutes(2);
            worlds.Add(Convert.ToHexString(token), new(session.AccountId, request.Connection, expires));
            native[request.Connection] = session with { ExpiresUtc = now.AddMinutes(3) };
            return new(true, token, expires, "A one-use World ticket was issued by Login.");
        }
    }

    public LoginWorldIdentityResult ConsumeWorld(LoginConsumeWorldRequest request)
    {
        request.Connection.Validate();
        if (request.Connection.Endpoint != ClientEndpoint.World || request.WorldToken is not { Length: 22 })
            return new(false, null, null, "World authentication requires its actual connection and 22-byte ticket.");
        lock (gate)
        {
            var now = clock.GetUtcNow(); Prune(now);
            var key = Convert.ToHexString(request.WorldToken);
            if (!worlds.Remove(key, out var ticket)) return new(false, null, null, "The World ticket is expired, unknown or already consumed.");
            if (ticket.OriginatingLogin.Gateway != request.Connection.Gateway)
            {
                worlds.Add(key, ticket);
                return new(false, null, null, "World and native Login belong to different Gateway instances.");
            }
            return new(true, ticket.AccountId, ticket.OriginatingLogin, "The original one-use World ticket was consumed.");
        }
    }

    public void ConnectionClosed(GatewayConnectionIdentity connection)
    { connection.Validate(); lock (gate) native.Remove(connection); }
    public void Clear()
    { lock (gate) { launchers.Clear(); reusableNativeTokens.Clear(); native.Clear(); worlds.Clear(); } }
    private void Prune(DateTimeOffset now)
    {
        foreach (var pair in launchers.Where(pair => pair.Value.ExpiresUtc <= now).ToArray()) launchers.Remove(pair.Key);
        foreach (var pair in reusableNativeTokens.Where(pair => pair.Value.ExpiresUtc <= now).ToArray()) reusableNativeTokens.Remove(pair.Key);
        foreach (var pair in native.Where(pair => pair.Value.ExpiresUtc <= now).ToArray()) native.Remove(pair.Key);
        foreach (var pair in worlds.Where(pair => pair.Value.ExpiresUtc <= now).ToArray()) worlds.Remove(pair.Key);
    }
}
