using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Service.Contracts;

namespace Impact.Service.Hosting;

// This schema deliberately has no PG connection string or business target.
// Only Archive may refer to its separate ignored native application config.
public sealed record ServiceHostConfiguration
{
    public required string Workspace { get; init; }
    public required ServiceKind Kind { get; init; }
    public required Guid DeploymentId { get; init; }
    public required string ManagementAddress { get; init; }
    public required int ManagementPort { get; init; }
    public required Guid ManagementPrincipalId { get; init; }
    public required string ManagementAuthenticationKeyFile { get; init; }
    public string? NativeArchiveConfigurationFile { get; init; }
    public string? ApplicationConfigurationFile { get; init; }
    public int StartupTimeoutMilliseconds { get; init; } = 10000;
    public int DrainTimeoutMilliseconds { get; init; } = 120000;
    public int QuiesceTimeoutMilliseconds { get; init; } = 10000;
    public int MaximumControlConnections { get; init; } = 8;
    public int MaximumControlFrameBytes { get; init; } = 65536;

    [JsonIgnore] public string ProcessLockFile => Path.Combine(Workspace, "work", "runtime", "services", ".leases",
        Kind.ToString().ToLowerInvariant(), DeploymentId.ToString("N") + ".lock");
    [JsonIgnore] public string StateFile => Path.ChangeExtension(ProcessLockFile, ".state.json")!;
    [JsonIgnore] public string ConfigurationFile { get; private init; } = "";

    public static ServiceHostConfiguration Load(string path, ServiceKind expectedKind)
    {
        var absolute = Path.GetFullPath(path);
        if (!absolute.EndsWith(".local.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only explicitly selected ignored .local.json service configuration is allowed.");
        RequireFile(absolute, 65536);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        };
        var value = JsonSerializer.Deserialize<ServiceHostConfiguration>(File.ReadAllText(absolute), options)
            ?? throw new InvalidDataException("The service configuration is empty.");
        if (!Enum.IsDefined(expectedKind) || value.Kind != expectedKind || value.DeploymentId == Guid.Empty
            || value.ManagementPrincipalId == Guid.Empty)
            throw new InvalidDataException("Service role and nonempty deployment/operator identities are required.");
        var directory = Path.GetDirectoryName(absolute)!;
        var workspace = Path.GetFullPath(value.Workspace, directory);
        var runtime = Path.Combine(workspace, "work", "runtime");
        var roleRoot = Path.Combine(runtime, "services", expectedKind.ToString().ToLowerInvariant());
        RequireContained(roleRoot, absolute);
        var key = Path.GetFullPath(value.ManagementAuthenticationKeyFile, directory);
        RequireContained(runtime, key); RequireFile(key, 4096);
        string? application = null;
        if (value.ApplicationConfigurationFile is not null)
        {
            application = Path.GetFullPath(value.ApplicationConfigurationFile, directory);
            RequireContained(roleRoot, application); RequireFile(application, 65536);
            if (!application.EndsWith(".local.json", StringComparison.OrdinalIgnoreCase)
                || application.Equals(absolute, StringComparison.OrdinalIgnoreCase)
                || application.Equals(key, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Application configuration must be a separate ignored role-local JSON file.");
        }
        string? native = null;
        if (expectedKind == ServiceKind.Archive)
        {
            if (string.IsNullOrWhiteSpace(value.NativeArchiveConfigurationFile))
                throw new InvalidDataException("Archive requires its explicit native application configuration.");
            native = Path.GetFullPath(value.NativeArchiveConfigurationFile, directory);
            RequireContained(runtime, native); RequireFile(native, 65536);
            if (!native.EndsWith(".local.json", StringComparison.OrdinalIgnoreCase) || native.Equals(absolute, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Archive native configuration must be a separate ignored local file.");
        }
        else if (value.NativeArchiveConfigurationFile is not null)
            throw new InvalidDataException("A non-Archive host cannot load PG/native Archive configuration.");
        if (!IPAddress.TryParse(value.ManagementAddress, out var address) || !IPAddress.IsLoopback(address)
            || value.ManagementPort is <= 0 or > 65535)
            throw new InvalidDataException("This stage supports explicit authenticated loopback management only.");
        Range(value.StartupTimeoutMilliseconds, 100, 60000); Range(value.DrainTimeoutMilliseconds, 100, 120000);
        Range(value.QuiesceTimeoutMilliseconds, 100, 60000); Range(value.MaximumControlConnections, 1, 64);
        Range(value.MaximumControlFrameBytes, 65536, 1048576);
        var result = value with { Workspace = workspace, ManagementAuthenticationKeyFile = key,
            NativeArchiveConfigurationFile = native, ApplicationConfigurationFile = application, ConfigurationFile = absolute };
        RequireContained(runtime, result.ProcessLockFile); RequireContained(runtime, result.StateFile);
        if (key.Equals(result.ProcessLockFile, StringComparison.OrdinalIgnoreCase)
            || key.Equals(result.StateFile, StringComparison.OrdinalIgnoreCase)
            || key.Equals(absolute, StringComparison.OrdinalIgnoreCase)
            || native?.Equals(key, StringComparison.OrdinalIgnoreCase) == true
            || native?.Equals(application, StringComparison.OrdinalIgnoreCase) == true
            || application?.Equals(result.ProcessLockFile, StringComparison.OrdinalIgnoreCase) == true
            || application?.Equals(result.StateFile, StringComparison.OrdinalIgnoreCase) == true)
            throw new InvalidDataException("Secret, configuration and runtime identity files must be separate.");
        return result;
    }

    public byte[] LoadManagementKey()
    {
        RequireFile(ManagementAuthenticationKeyFile, 4096);
        byte[] key;
        try { key = Convert.FromBase64String(File.ReadAllText(ManagementAuthenticationKeyFile).Trim()); }
        catch (FormatException) { throw new InvalidDataException("Management authentication material must be local base64 data."); }
        if (key.Length is < 32 or > 128)
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
            throw new InvalidDataException("Management authentication material must contain 32 to 128 bytes.");
        }
        return key;
    }

    private static void Range(int value, int minimum, int maximum)
    { if (value < minimum || value > maximum) throw new InvalidDataException("A bounded lifecycle/control configuration value is invalid."); }
    private static void RequireFile(string path, long maximum)
    { var file = new FileInfo(path); if (!file.Exists || file.Length > maximum) throw new InvalidDataException("A required ignored configuration/material file is missing or too large."); }
    internal static void RequireContained(string root, string path)
    {
        root = Path.GetFullPath(root); path = Path.GetFullPath(path);
        if (!path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Runtime configuration must remain inside its intended ignored directory.");
        // Reject reparse aliases rather than treating a lexical path as proof
        // that a secret/config/lock is inside this local runtime workspace.
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current))
                && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Runtime identity/configuration cannot use a reparse alias.");
    }
}
