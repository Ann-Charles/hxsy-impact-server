using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Game;

internal sealed record GameApplicationConfiguration
{
    public required string BindAddress { get; init; }
    public required int Port { get; init; }
    public required string AuthenticationKeyFile { get; init; }
    public required ServicePeerAuthorization[] AllowedGateways { get; init; }
    public required string LoginHost { get; init; }
    public required int LoginPort { get; init; }
    public required Guid LoginDeploymentId { get; init; }
    public required string LoginAuthenticationKeyFile { get; init; }
    public required string MapHost { get; init; }
    public required int MapPort { get; init; }
    public required Guid MapDeploymentId { get; init; }
    public required Guid ArchiveDeploymentId { get; init; }
    public Guid? MapInstanceId { get; init; }
    public required string MapAuthenticationKeyFile { get; init; }
    public required int MapInboundPort { get; init; }
    public required ServicePeerAuthorization[] AllowedMaps { get; init; }
    public string PublicAddress { get; init; } = "127.0.0.1";
    public int WorldPort { get; init; } = 6547;
    public int ZonePort { get; init; } = 6548;
    public int MaximumConnections { get; init; } = 512;

    internal static GameApplicationConfiguration Load(ServiceHostContext context)
    {
        var path = context.Options.ApplicationConfigurationFile ?? throw new InvalidDataException("Game requires its explicit application configuration.");
        var value = JsonSerializer.Deserialize<GameApplicationConfiguration>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        }) ?? throw new InvalidDataException("Empty Game application configuration.");
        if (!IPAddress.TryParse(value.BindAddress, out var address) || !IPAddress.IsLoopback(address)
            || !IPAddress.TryParse(value.LoginHost, out var login) || !IPAddress.IsLoopback(login)
            || !IPAddress.TryParse(value.MapHost, out var map) || !IPAddress.IsLoopback(map)
            || !IPAddress.TryParse(value.PublicAddress, out var pub) || pub.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || pub.Equals(IPAddress.Any)
            || value.Port is <= 0 or > 65535 || value.LoginPort is <= 0 or > 65535 || value.MapPort is <= 0 or > 65535
            || value.MapInboundPort is <= 0 or > 65535
            || value.WorldPort is <= 0 or > 65535 || value.ZonePort is <= 0 or > 65535
            || value.Port == context.Options.ManagementPort || value.MapInboundPort == context.Options.ManagementPort
            || value.MapInboundPort == value.Port || value.LoginDeploymentId == Guid.Empty || value.MapDeploymentId == Guid.Empty
            || value.ArchiveDeploymentId == Guid.Empty || value.MapInstanceId == Guid.Empty
            || value.MaximumConnections is < 1 or > 1024 || value.AllowedGateways is not { Length: > 0 and <= 64 }
            || value.AllowedGateways.Any(peer => peer.Kind != ServiceKind.Gateway || peer.DeploymentId == Guid.Empty || string.IsNullOrWhiteSpace(peer.BuildHash))
            || value.AllowedMaps is not { Length: > 0 and <= 64 }
            || value.AllowedMaps.Any(peer => peer.Kind != ServiceKind.Map || peer.DeploymentId != value.MapDeploymentId
                || peer.InstanceId == Guid.Empty || value.MapInstanceId.HasValue && peer.InstanceId != value.MapInstanceId || string.IsNullOrWhiteSpace(peer.BuildHash)))
            throw new InvalidDataException("Game requires bounded loopback endpoints and explicit Gateway/Login/Map identities.");
        var resolved = value with
        {
            AuthenticationKeyFile = RuntimeKeyPath(context, path, value.AuthenticationKeyFile),
            LoginAuthenticationKeyFile = RuntimeKeyPath(context, path, value.LoginAuthenticationKeyFile),
            MapAuthenticationKeyFile = RuntimeKeyPath(context, path, value.MapAuthenticationKeyFile)
        };
        if (new[] { resolved.AuthenticationKeyFile, resolved.LoginAuthenticationKeyFile, resolved.MapAuthenticationKeyFile }
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new InvalidDataException("Game peer key files must have distinct pairwise ownership.");
        return resolved;
    }
    private static string RuntimeKeyPath(ServiceHostContext context, string config, string relative)
    {
        var path = Path.GetFullPath(relative, Path.GetDirectoryName(config)!);
        var root = Path.Combine(context.Options.Workspace, "work", "runtime");
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || new[] { config, context.Options.ConfigurationFile, context.Options.ManagementAuthenticationKeyFile,
                context.Options.ProcessLockFile, context.Options.StateFile }.Contains(path, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Game service authentication material must be separate and ignored.");
        for (string? item = path; item is not null; item = Path.GetDirectoryName(item))
            if ((File.Exists(item) || Directory.Exists(item)) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Game service paths cannot use reparse aliases.");
        return path;
    }
    internal static byte[] Key(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4096) throw new InvalidDataException("Bounded Game service authentication material is required.");
        var key = Convert.FromBase64String(File.ReadAllText(path).Trim());
        if (key.Length is >= 32 and <= 128) return key;
        CryptographicOperations.ZeroMemory(key); throw new InvalidDataException("Invalid Game service authentication material.");
    }
}
