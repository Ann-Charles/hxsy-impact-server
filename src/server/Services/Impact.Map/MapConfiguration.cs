using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Map;

public sealed record MapConfiguration
{
    public required string BindAddress { get; init; }
    public required int Port { get; init; }
    public required string AuthenticationKeyFile { get; init; }
    public required ServicePeerAuthorization[] AllowedGames { get; init; }
    public required int GatewayInboundPort { get; init; }
    public required string GatewayAuthenticationKeyFile { get; init; }
    public required ServicePeerAuthorization[] AllowedGateways { get; init; }
    public required string GameHost { get; init; }
    public required int GamePort { get; init; }
    public required Guid GameDeploymentId { get; init; }
    public Guid? GameInstanceId { get; init; }
    public required string ClientDataDirectory { get; init; }
    public required string ClientSha256 { get; init; }
    public required string ResourceIndexSha256 { get; init; }
    public required string SceneActivitiesFile { get; init; }
    public ushort DefaultMapClientId { get; init; } = 2;
    public LocalScenePolicy RuntimePolicy { get; init; } = new();
    public int MaximumActors { get; init; } = 512;
    public ConnectionOutputOptions PublicationOutput { get; init; } = CreatePublicationOutputOptions();
    internal static ConnectionOutputOptions CreatePublicationOutputOptions() => new(
        MaximumQueueAgeMilliseconds: 10000, WriteTimeoutMilliseconds: 15000, DrainTimeoutMilliseconds: 15000);

    internal static MapConfiguration Load(ServiceHostContext context)
    {
        var path = context.Options.ApplicationConfigurationFile ?? throw new InvalidDataException("Map requires its explicit application configuration.");
        if (!File.Exists(path) || new FileInfo(path).Length > 65536) throw new InvalidDataException("Map application configuration is missing or oversized.");
        var value = JsonSerializer.Deserialize<MapConfiguration>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        }) ?? throw new InvalidDataException("Empty Map application configuration.");
        if (!IPAddress.TryParse(value.BindAddress, out var bind) || !IPAddress.IsLoopback(bind)
            || !IPAddress.TryParse(value.GameHost, out var game) || !IPAddress.IsLoopback(game)
            || value.Port is <= 0 or > 65535 || value.GamePort is <= 0 or > 65535 || value.GatewayInboundPort is <= 0 or > 65535
            || value.Port == value.GatewayInboundPort || new[] { value.Port, value.GatewayInboundPort }.Contains(context.Options.ManagementPort)
            || value.GameDeploymentId == Guid.Empty || value.GameInstanceId == Guid.Empty
            || value.DefaultMapClientId == 0 || value.MaximumActors is < 1 or > 4096 || value.RuntimePolicy is null
            || value.RuntimePolicy.AutomaticCombatTickMilliseconds is < 20 or > 10000
            || value.AllowedGames is not { Length: > 0 and <= 64 } || value.AllowedGateways is not { Length: > 0 and <= 64 }
            || value.AllowedGames.Any(peer => peer.Kind != ServiceKind.Game || peer.DeploymentId != value.GameDeploymentId
                || peer.InstanceId == Guid.Empty || value.GameInstanceId.HasValue && peer.InstanceId != value.GameInstanceId || !Sha256(peer.BuildHash))
            || value.AllowedGateways.Any(peer => peer.Kind != ServiceKind.Gateway || peer.DeploymentId == Guid.Empty || peer.InstanceId == Guid.Empty || !Sha256(peer.BuildHash))
            || !Sha256(value.ClientSha256) || !Sha256(value.ResourceIndexSha256))
            throw new InvalidDataException("Map requires explicit real Game/Gateway identities, canonical hashes and bounded loopback budgets.");
        _ = new LocalSceneState(1, value.RuntimePolicy); // Shared policy validation, no world or live actor.
        if (value.PublicationOutput is null) throw new InvalidDataException("Map publication output requires its bounded service-hop policy.");
        value.PublicationOutput.Validate();
        string Resolve(string candidate)
        {
            var full = Path.GetFullPath(candidate, Path.GetDirectoryName(path)!);
            var root = Path.Combine(context.Options.Workspace, "work", "runtime") + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                || new[] { path, context.Options.ConfigurationFile, context.Options.ManagementAuthenticationKeyFile,
                    context.Options.ProcessLockFile, context.Options.StateFile }.Contains(full, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Map data/key configuration must remain distinct inside ignored runtime.");
            for (string? current = full; current is not null; current = Path.GetDirectoryName(current))
                if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Map data/key paths cannot use reparse aliases.");
            return full;
        }
        var resolved = value with
        {
            AuthenticationKeyFile = Resolve(value.AuthenticationKeyFile), GatewayAuthenticationKeyFile = Resolve(value.GatewayAuthenticationKeyFile),
            ClientDataDirectory = Resolve(value.ClientDataDirectory), SceneActivitiesFile = Resolve(value.SceneActivitiesFile)
        };
        if (new[] { resolved.AuthenticationKeyFile, resolved.GatewayAuthenticationKeyFile, resolved.ClientDataDirectory, resolved.SceneActivitiesFile }
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4 || !File.Exists(Path.Combine(resolved.ClientDataDirectory, "manifest.json"))
            || !File.Exists(resolved.SceneActivitiesFile))
            throw new InvalidDataException("Map requires distinct peer keys and existing explicit canonical/activity files.");
        return resolved;
    }
    private static bool Sha256(string? hash) => hash is { Length: 64 } && hash.All(value => value is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static byte[] Key(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4096) throw new InvalidDataException("Map service key is missing or oversized.");
        var value = Convert.FromBase64String(File.ReadAllText(path).Trim());
        if (value.Length is >= 32 and <= 128) return value;
        CryptographicOperations.ZeroMemory(value); throw new InvalidDataException("Map service key has an invalid length.");
    }
}
