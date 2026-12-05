using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Service.Hosting;

namespace Impact.Login;

public sealed record LoginApplicationConfiguration
{
    public required string BindAddress { get; init; }
    public required int BusinessPort { get; init; }
    public required string AuthenticationKeyFile { get; init; }
    public required int GameBusinessPort { get; init; }
    public required string GameAuthenticationKeyFile { get; init; }
    public required Guid[] AllowedGatewayDeployments { get; init; }
    public required Guid[] AllowedGameDeployments { get; init; }
    public required string ArchiveHost { get; init; }
    public required int ArchivePort { get; init; }
    public required Guid ArchiveDeploymentId { get; init; }
    public required string ArchiveAuthenticationKeyFile { get; init; }
    public required string WorldAddress { get; init; }
    public required ushort WorldPort { get; init; }
    public required string JournalDirectory { get; init; }
    public int MaximumTickets { get; init; } = 256;
    public int MaximumRecoveryRoots { get; init; } = 256;
    public int MaximumConnections { get; init; } = 32;
    public int MaximumPendingRequests { get; init; } = 128;
    public long MaximumRetainedBytes { get; init; } = 8L * 1024 * 1024;
    public int MaximumFrameBytes { get; init; } = 65536;
    public int ConnectTimeoutMilliseconds { get; init; } = 5000;
    public int RequestTimeoutMilliseconds { get; init; } = 30000;
    public int WriteTimeoutMilliseconds { get; init; } = 10000;

    public static LoginApplicationConfiguration Load(ServiceHostContext context)
    {
        var file = context.Options.ApplicationConfigurationFile
            ?? throw new InvalidDataException("Login requires its explicitly selected ignored application configuration.");
        var json = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        var value = JsonSerializer.Deserialize<LoginApplicationConfiguration>(File.ReadAllText(file), json)
            ?? throw new InvalidDataException("Login application configuration is empty.");
        var parent = Path.GetDirectoryName(file)!;
        var result = value with
        {
            AuthenticationKeyFile = Path.GetFullPath(value.AuthenticationKeyFile, parent),
            GameAuthenticationKeyFile = Path.GetFullPath(value.GameAuthenticationKeyFile, parent),
            ArchiveAuthenticationKeyFile = Path.GetFullPath(value.ArchiveAuthenticationKeyFile, parent),
            JournalDirectory = Path.GetFullPath(value.JournalDirectory, parent)
        };
        var runtime = Path.Combine(context.Options.Workspace, "work", "runtime");
        RequireContained(runtime, result.AuthenticationKeyFile); RequireContained(runtime, result.ArchiveAuthenticationKeyFile);
        RequireContained(runtime, result.GameAuthenticationKeyFile);
        RequireContained(Path.Combine(runtime, "services", "login"), result.JournalDirectory);
        if (!IPAddress.TryParse(result.BindAddress, out var bind) || !IPAddress.IsLoopback(bind)
            || !IPAddress.TryParse(result.ArchiveHost, out var archive) || !IPAddress.IsLoopback(archive)
            || !IPAddress.TryParse(result.WorldAddress, out var world) || world.Equals(IPAddress.Any)
            || world.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
            || result.BusinessPort is < 1 or > 65535 || result.GameBusinessPort is < 1 or > 65535 || result.ArchivePort is < 1 or > 65535 || result.WorldPort == 0
            || result.BusinessPort == context.Options.ManagementPort || result.GameBusinessPort == context.Options.ManagementPort
            || result.GameBusinessPort == result.BusinessPort || result.ArchiveDeploymentId == Guid.Empty)
            throw new InvalidDataException("Login requires explicit distinct bounded loopback service/world endpoints and Archive deployment.");
        RequireDeployments(result.AllowedGatewayDeployments); RequireDeployments(result.AllowedGameDeployments);
        Range(result.MaximumTickets, 1, 4096); Range(result.MaximumRecoveryRoots, 1, 4096);
        Range(result.MaximumConnections, 1, 128); Range(result.MaximumPendingRequests, 1, 4096);
        Range(result.MaximumFrameBytes, 65536, 1048576);
        Range(result.ConnectTimeoutMilliseconds, 100, 60000); Range(result.RequestTimeoutMilliseconds, 100, 300000);
        Range(result.WriteTimeoutMilliseconds, 100, 60000);
        if (result.MaximumRetainedBytes is < 65536 or > 128L * 1024 * 1024
            || result.AuthenticationKeyFile.Equals(context.Options.ManagementAuthenticationKeyFile, StringComparison.OrdinalIgnoreCase)
            || result.GameAuthenticationKeyFile.Equals(context.Options.ManagementAuthenticationKeyFile, StringComparison.OrdinalIgnoreCase)
            || result.ArchiveAuthenticationKeyFile.Equals(context.Options.ManagementAuthenticationKeyFile, StringComparison.OrdinalIgnoreCase)
            || new[] { result.AuthenticationKeyFile, result.GameAuthenticationKeyFile, result.ArchiveAuthenticationKeyFile }
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new InvalidDataException("Login business queues/keys must be bounded and separate from operator material.");
        return result;
    }
    private static void RequireDeployments(Guid[] values)
    {
        if (values is null || values.Length is < 1 or > 32 || values.Any(value => value == Guid.Empty) || values.Distinct().Count() != values.Length)
            throw new InvalidDataException("Login requires explicit unique authorized real Gateway and Game deployments.");
    }
    private static void Range(int value, int minimum, int maximum)
    { if (value < minimum || value > maximum) throw new InvalidDataException("A Login application budget is out of range."); }
    private static void RequireContained(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); path = Path.GetFullPath(path);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Login runtime files must remain within their intended ignored directory.");
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Login runtime files cannot use reparse aliases.");
    }
    public static byte[] LoadKey(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4096) throw new InvalidDataException("Bounded ignored Login authentication material is required.");
        var key = Convert.FromBase64String(File.ReadAllText(path).Trim());
        if (key.Length is >= 32 and <= 128) return key;
        CryptographicOperations.ZeroMemory(key); throw new InvalidDataException("Login authentication material has an invalid size.");
    }
}
