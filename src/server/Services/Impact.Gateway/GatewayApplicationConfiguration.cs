using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Gateway;

public sealed record GatewayPeerConfiguration(string Host, int Port, Guid DeploymentId, string AuthenticationKeyFile,
    Guid? InstanceId = null);
public sealed record GatewayApplicationConfiguration
{
    public required string ListenAddress { get; init; }
    public string? PublicAddress { get; init; }
    public string ResolvedPublicAddress => !string.IsNullOrWhiteSpace(PublicAddress) ? PublicAddress
        : IPAddress.TryParse(ListenAddress, out var parsed) && !parsed.Equals(IPAddress.Any) ? ListenAddress : "127.0.0.1";
    public int AuthenticationPort { get; init; } = 6545;
    public int LoginPort { get; init; } = 6546;
    public int WorldPort { get; init; } = 6547;
    public int ZonePort { get; init; } = 6548;
    public required GatewayPeerConfiguration Login { get; init; }
    public required GatewayPeerConfiguration CompatibilityBackend { get; init; }
    public required GatewayPeerConfiguration Map { get; init; }
    public int MaximumConnections { get; init; } = 512;
    public int MaximumHttpAuthenticationRequests { get; init; } = 8;
    public int RpcRequestTimeoutMilliseconds { get; init; } = 30000;
    public int MaximumRpcFrameBytes { get; init; } = 4 * 1024 * 1024;
    public int MaximumOutputGroupsPerConnection { get; init; } = 64;
    public long MaximumOutputBytesPerConnection { get; init; } = 1024 * 1024;
    public static GatewayApplicationConfiguration Load(ServiceHostContext context)
    {
        var path = context.Options.ApplicationConfigurationFile ?? throw new InvalidDataException("Gateway requires its explicit application configuration.");
        RequireLocal(context.Options.Workspace, path);
        if (!File.Exists(path) || new FileInfo(path).Length > 65536) throw new InvalidDataException("Gateway application configuration is missing or oversized.");
        var json = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };
        var value = JsonSerializer.Deserialize<GatewayApplicationConfiguration>(File.ReadAllText(path), json)
            ?? throw new InvalidDataException("Gateway application configuration is empty.");
        if (!IPAddress.TryParse(value.ListenAddress, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
            || (value.PublicAddress is not null && (!IPAddress.TryParse(value.PublicAddress, out var pub)
                || pub.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || pub.Equals(IPAddress.Any)))
            || new[] { value.AuthenticationPort, value.LoginPort, value.WorldPort, value.ZonePort }.Any(port => port is < 1 or > 65535)
            || new[] { value.AuthenticationPort, value.LoginPort, value.WorldPort, value.ZonePort }.Distinct().Count() != 4
            || value.MaximumConnections is < 1 or > 4096 || value.MaximumHttpAuthenticationRequests is < 1 or > 128
            || value.RpcRequestTimeoutMilliseconds is < 100 or > 120000 || value.MaximumRpcFrameBytes is < 65536 or > 8 * 1024 * 1024
            || value.MaximumOutputGroupsPerConnection is < 1 or > 256 || value.MaximumOutputBytesPerConnection is < 65537 or > 8 * 1024 * 1024)
            throw new InvalidDataException("Gateway endpoint/budget configuration is invalid.");
        var directory = Path.GetDirectoryName(path)!;
        GatewayPeerConfiguration Resolve(GatewayPeerConfiguration peer)
        {
            if (!IPAddress.TryParse(peer.Host, out var peerAddress) || !IPAddress.IsLoopback(peerAddress) || peer.Port is < 1 or > 65535
                || peer.DeploymentId == Guid.Empty || peer.InstanceId == Guid.Empty)
                throw new InvalidDataException("Gateway dependency requires a real authorized service endpoint.");
            var key = Path.GetFullPath(peer.AuthenticationKeyFile, directory); RequireLocal(context.Options.Workspace, key);
            return peer with { AuthenticationKeyFile = key };
        }
        var resolved = value with { Login = Resolve(value.Login), CompatibilityBackend = Resolve(value.CompatibilityBackend), Map = Resolve(value.Map) };
        if (new[] { resolved.Login.AuthenticationKeyFile, resolved.CompatibilityBackend.AuthenticationKeyFile, resolved.Map.AuthenticationKeyFile }
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new InvalidDataException("Gateway requires distinct pairwise Login, Game and Map key files.");
        return resolved;
    }
    internal ServiceRpcClient CreateClient(ServiceHostContext context, GatewayPeerConfiguration peer, ServiceKind kind, IServiceRpcHandler? handler = null)
    {
        var key = LoadKey(peer.AuthenticationKeyFile);
        byte[]? operatorKey = null;
        try
        {
            operatorKey = LoadKey(context.Options.ManagementAuthenticationKeyFile);
            if (CryptographicOperations.FixedTimeEquals(key, operatorKey))
                throw new InvalidDataException("Gateway service and operator authentication require distinct actual material.");
            foreach (var other in new[] { Login, CompatibilityBackend, Map }.Where(candidate => candidate != peer))
            {
                var otherKey = LoadKey(other.AuthenticationKeyFile);
                try
                {
                    if (CryptographicOperations.FixedTimeEquals(key, otherKey))
                        throw new InvalidDataException("Gateway pairwise service links require distinct actual key material.");
                }
                finally { CryptographicOperations.ZeroMemory(otherKey); }
            }
            return new(new ServiceRpcClientOptions { Identity = context.Identity, BuildHash = context.BuildHash, Host = peer.Host, Port = peer.Port,
            ExpectedKind = kind, ExpectedDeploymentId = peer.DeploymentId, ExpectedInstanceId = peer.InstanceId, Key = key,
            RequestTimeoutMilliseconds = RpcRequestTimeoutMilliseconds, MaximumFrameBytes = MaximumRpcFrameBytes }, handler);
        }
        finally { CryptographicOperations.ZeroMemory(key); if (operatorKey is not null) CryptographicOperations.ZeroMemory(operatorKey); }
    }
    private static byte[] LoadKey(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4096) throw new InvalidDataException("Gateway dependency key is missing or oversized.");
        byte[] bytes; try { bytes = Convert.FromBase64String(File.ReadAllText(path).Trim()); }
        catch (FormatException) { throw new InvalidDataException("Gateway dependency key must be local base64 material."); }
        if (bytes.Length is < 32 or > 128) { CryptographicOperations.ZeroMemory(bytes); throw new InvalidDataException("Gateway dependency key length is invalid."); }
        return bytes;
    }
    private static void RequireLocal(string workspace, string path)
    {
        var root = Path.GetFullPath(Path.Combine(workspace, "work", "runtime")) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Gateway local configuration/key must stay inside ignored runtime.");
        for (string? current = full; current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Gateway runtime configuration/key cannot be a reparse alias.");
    }
}
