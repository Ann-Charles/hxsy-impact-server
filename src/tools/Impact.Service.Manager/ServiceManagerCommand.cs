using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Service.Manager;

public static partial class ServiceManagerCommand
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private static readonly ServiceKind[] StartupOrder =
        [ServiceKind.Archive, ServiceKind.Login, ServiceKind.Game, ServiceKind.Map, ServiceKind.Gateway];
    private static readonly IReadOnlyDictionary<ServiceKind, string> Projects = new Dictionary<ServiceKind, string>
    {
        [ServiceKind.Gateway] = "Impact.GatewayHost", [ServiceKind.Login] = "Impact.LoginHost",
        [ServiceKind.Game] = "Impact.GameHost", [ServiceKind.Map] = "Impact.MapHost",
        [ServiceKind.Archive] = "Impact.PersistenceHost"
    };

    public static async Task<int> RunAsync(string[] args)
    {
        string? diagnosticWorkspace = null, diagnosticAction = null, diagnosticTarget = null;
        try
        {
            if (args.Length == 0) throw new ArgumentException("A management action is required.");
            var (action, target, selectedWorkspace) = ParseArguments(args);
            var workspace = Path.GetFullPath(selectedWorkspace ?? Environment.CurrentDirectory);
            if (!File.Exists(Path.Combine(workspace, "AGENTS.md")))
                throw new InvalidDataException("Select the intended project workspace.");
            diagnosticWorkspace = workspace; diagnosticAction = action;
            if (action == "config-init") { InitializeConfigurations(workspace); return 0; }
            if (target is null) throw new ArgumentException("An explicit service target is required.");
            var role = Projects.Keys.SingleOrDefault(kind => kind.ToString().Equals(target, StringComparison.OrdinalIgnoreCase));
            var kinds = target.Equals("all", StringComparison.OrdinalIgnoreCase) ? StartupOrder
                : Projects.ContainsKey(role) ? [role] : throw new ArgumentException("Select one exact service role name or all.");
            diagnosticTarget = kinds.Length == StartupOrder.Length ? "all" : role.ToString();
            if (action == "build") return await BuildAsync(workspace, kinds);
            if (action == "dev-stop")
            {
                await StopDevelopmentAsync(workspace, kinds); return 0;
            }
            if (action == "recover-crashed")
            {
                RetireCrashedServices(workspace, kinds); return 0;
            }
            if (action == "inspect")
            {
                var services = await Task.WhenAll(kinds.Select(kind => InspectAsync(workspace, kind)));
                Print(new { architecture = "five-service", services }); return 0;
            }
            if (action == "up")
            {
                if (!target.Equals("all", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("up requires all; use start for one role.");
                await StartFleetAsync(workspace);
                return 0;
            }
            if (action == "down" && kinds.Length != StartupOrder.Length)
                throw new ArgumentException("down requires all; use stop for one role.");
            if (action == "restart" && kinds.Length != 1)
                throw new ArgumentException("restart selects one role; use down and up for a coordinated fleet restart.");
            if (action == "down" || action == "stop" && kinds.Length == StartupOrder.Length)
            { await StopAllAsync(workspace); return 0; }
            foreach (var kind in kinds)
            {
                var options = Load(workspace, kind);
                switch (action)
                {
                    case "validate":
                        var material = Key(options); CryptographicOperations.ZeroMemory(material);
                        Print(new { kind, configuration = options.ConfigurationFile, valid = true }); break;
                    case "validate-stopped":
                        RequireStopped(options); Print(new { kind, stopped = true }); break;
                    case "status": await StatusAsync(options); break;
                    case "deploy": Deploy(options); break;
                    case "start": await StartAsync(options); break;
                    case "stop": await StopOneAsync(options); break;
                    case "restart": await StopOneAsync(options); await StartAsync(options); break;
                    default: throw new ArgumentException("Unknown management action.");
                }
            }
            return 0;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Configs and transport errors can contain untrusted values/material.
            var diagnostic = TryRecordFailure(diagnosticWorkspace, diagnosticAction, diagnosticTarget, error);
            Console.Error.WriteLine(diagnosticAction == "dev-stop"
                ? $"Development stop failed ({error.GetType().Name}); exact process and recovery records are retained, with no database fallback."
                : $"Service management failed ({error.GetType().Name}); no forced stop or database fallback is performed.");
            if (diagnostic is not null) Console.Error.WriteLine("Local safe diagnostic: " + diagnostic);
            return 1;
        }
    }

    private static (string Action, string? Target, string? Workspace) ParseArguments(string[] args)
    {
        var action = args[0].ToLowerInvariant();
        if (action is not ("config-init" or "build" or "validate" or "validate-stopped" or "dev-stop" or "recover-crashed" or "status" or "inspect" or "deploy" or "start" or "stop" or "restart" or "up" or "down"))
            throw new ArgumentException("Unknown management action.");
        string? target = null, workspace = null;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--workspace")
            {
                if (workspace is not null || ++index >= args.Length || args[index].StartsWith('-'))
                    throw new ArgumentException("Select exactly one workspace value.");
                workspace = args[index];
            }
            else if (args[index].StartsWith('-') || target is not null)
                throw new ArgumentException("Unknown or duplicate management argument.");
            else target = args[index];
        }
        if ((action == "config-init") != (target is null))
            throw new ArgumentException("config-init has no target; other actions require an explicit role or all.");
        return (action, target, workspace);
    }
    private static ServiceHostConfiguration Load(string workspace, ServiceKind kind)
        => ServiceHostConfiguration.Load(Path.Combine(workspace, "work", "runtime", "services",
            kind.ToString().ToLowerInvariant(), "host.local.json"), kind);
    private static void Print<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, Json));
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string PointerFile(ServiceHostConfiguration options) => options.StateFile + ".deployment.json";
    private static string JournalFile(ServiceHostConfiguration options) => options.StateFile + ".drain.json";
    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Json));
        File.Move(temporary, path, overwrite: true);
    }
    private static T? Read<T>(string path) => File.Exists(path)
        ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : default;
    private static void Contained(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); path = Path.GetFullPath(path);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A managed file escaped its intended workspace directory.");
        for (var item = path; item is not null; item = Path.GetDirectoryName(item))
            if ((File.Exists(item) || Directory.Exists(item)) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Management paths cannot use reparse aliases.");
    }
    private static FileStream OperationLease(ServiceHostConfiguration options)
    {
        var path = options.StateFile + ".management.lock";
        Contained(Path.Combine(options.Workspace, "work", "runtime"), path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static void InitializeConfigurations(string workspace)
    {
        foreach (var kind in StartupOrder)
        {
            var role = kind.ToString().ToLowerInvariant();
            var roleDirectory = Path.Combine(workspace, "work", "runtime", "services", role);
            var destination = Path.Combine(roleDirectory, "host.local.json");
            Contained(Path.Combine(workspace, "work", "runtime"), destination);
            if (File.Exists(destination)) { Print(new { kind, configuration = destination, existing = true }); continue; }
            var value = JsonNode.Parse(File.ReadAllText(Path.Combine(workspace, "config", "services", role + ".example.json")))!.AsObject();
            value["workspace"] = workspace; value["deploymentId"] = Guid.NewGuid().ToString("D");
            value["managementPrincipalId"] = Guid.NewGuid().ToString("D");
            var keyPath = Path.GetFullPath(value["managementAuthenticationKeyFile"]!.GetValue<string>(), roleDirectory);
            Contained(Path.Combine(workspace, "work", "runtime"), keyPath);
            Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
            if (!File.Exists(keyPath))
            {
                var key = RandomNumberGenerator.GetBytes(32);
                try
                {
                    using var keyFile = new FileStream(keyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    using var writer = new StreamWriter(keyFile); writer.WriteLine(Convert.ToBase64String(key));
                }
                finally { CryptographicOperations.ZeroMemory(key); }
            }
            Directory.CreateDirectory(roleDirectory);
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var text = new StreamWriter(output); text.Write(value.ToJsonString(Json));
            Print(new { kind, configuration = destination, created = true,
                requiresExistingNativeArchiveConfiguration = kind == ServiceKind.Archive });
        }
    }

    private static async Task<int> BuildAsync(string workspace, ServiceKind[] kinds)
    {
        if (kinds.Length != 1) throw new ArgumentException("Use services:build for the complete production graph; this entry selects one role.");
        var target = Path.Combine(workspace, "src", "server", "Hosts", Projects[kinds[0]], Projects[kinds[0]] + ".csproj");
        var info = new ProcessStartInfo("dotnet") { WorkingDirectory = workspace, UseShellExecute = false };
        info.ArgumentList.Add("build"); info.ArgumentList.Add(target);
        using var process = Process.Start(info) ?? throw new IOException("The SDK build could not start.");
        await process.WaitForExitAsync(); return process.ExitCode;
    }
    private static void RequireCompleteBuild(string directory, string project)
    {
        foreach (var suffix in new[] { ".dll", ".deps.json", ".runtimeconfig.json" })
            if (!File.Exists(Path.Combine(directory, project + suffix))) throw new InvalidDataException("The complete host build is required.");
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, project + ".deps.json")));
        foreach (var target in document.RootElement.GetProperty("targets").EnumerateObject())
            foreach (var library in target.Value.EnumerateObject())
                foreach (var section in new[] { "runtime", "native", "runtimeTargets", "resources" })
                    if (library.Value.TryGetProperty(section, out var assets))
                        foreach (var asset in assets.EnumerateObject())
                        {
                            var file = asset.Name.StartsWith("runtimes/", StringComparison.Ordinal) ? asset.Name
                                : asset.Value.TryGetProperty("locale", out var locale)
                                    ? Path.Combine(locale.GetString()!, Path.GetFileName(asset.Name)) : Path.GetFileName(asset.Name);
                            if (!File.Exists(Path.Combine(directory, file))) throw new InvalidDataException("A declared host dependency is missing.");
                        }
    }
    private static void CopyBuild(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Build snapshots cannot contain links.");
            var target = Path.Combine(destination, Path.GetFileName(path));
            if (Directory.Exists(path)) CopyBuild(path, target);
            else { File.Copy(path, target, overwrite: false); if (Hash(path) != Hash(target)) throw new IOException("Build snapshot copy did not match."); }
        }
    }
    private static void Deploy(ServiceHostConfiguration options)
    {
        using var lease = OperationLease(options);
        RequireStopped(options);
        using var runtimeGuard = StoppedRuntimeGuard(options);
        var project = Projects[options.Kind];
        var source = Path.Combine(options.Workspace, "work", "build", project, "bin", "Debug", "net8.0");
        Contained(Path.Combine(options.Workspace, "work", "build"), source);
        RequireCompleteBuild(source, project);
        var hash = Hash(Path.Combine(source, project + ".dll"));
        var snapshot = Path.Combine(options.Workspace, "work", "runtime", "services", options.Kind.ToString().ToLowerInvariant(),
            "snapshots", DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmssfffffff") + "-" + hash[..12]);
        Contained(Path.Combine(options.Workspace, "work", "runtime"), snapshot); CopyBuild(source, snapshot);
        RequireCompleteBuild(snapshot, project);
        Write(PointerFile(options), new Deployment(project, snapshot, hash, options.DeploymentId));
        Print(new { options.Kind, deployed = true, snapshot, buildHash = hash, started = false });
    }
    private static ObservedProcess? Observe(ServiceHostConfiguration options) => Read<ObservedProcess>(options.StateFile);
    private static Process? OwnedProcess(ServiceHostConfiguration options, ObservedProcess state)
    {
        state.Identity.Validate();
        if (state.Identity.Kind != options.Kind || state.Identity.DeploymentId != options.DeploymentId || state.ProcessId <= 0)
            throw new InvalidDataException("The saved process belongs to a different service deployment.");
        return OpenOriginalProcess(state.ProcessId, state.ProcessStartUtcTicks);
    }
    private static void RequireStopped(ServiceHostConfiguration options)
    {
        var state = Observe(options);
        if (state is null) { using var guard = StoppedRuntimeGuard(options); return; }
        using var process = OwnedProcess(options, state);
        if (process is not null) throw new InvalidOperationException("Drain this service before replacing or starting its deployment.");
        if (!state.SafelyStopped && !HasCrashRetirement(options, state))
            throw new InvalidOperationException("Previous shutdown is unresolved; explicit recovery is required before replacement.");
        using var releasedLease = StoppedRuntimeGuard(options);
    }
    private static FileStream StoppedRuntimeGuard(ServiceHostConfiguration options)
    {
        Contained(Path.Combine(options.Workspace, "work", "runtime"), options.ProcessLockFile);
        Directory.CreateDirectory(Path.GetDirectoryName(options.ProcessLockFile)!);
        // A missing/old state file cannot conceal a host that still holds its
        // lifetime lease. Do not use PID metadata as replacement authority.
        return new(options.ProcessLockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    private sealed record CrashRetirement(ServiceInstanceIdentity Target, string OriginalStateHash,
        DateTimeOffset RetiredUtc, JsonElement OriginalState, string Kind = "crash-retired");
    private static string CrashRetirementFile(ServiceHostConfiguration options, ServiceInstanceIdentity identity)
        => options.StateFile + ".crash-" + identity.InstanceId.ToString("N") + ".json";
    private static bool HasCrashRetirement(ServiceHostConfiguration options, ObservedProcess state)
    {
        var record = Read<CrashRetirement>(CrashRetirementFile(options, state.Identity));
        return record is { Kind: "crash-retired" } && record.Target == state.Identity
            && record.OriginalStateHash == Hash(options.StateFile);
    }
    private static void RetireCrashedServices(string workspace, IReadOnlyList<ServiceKind> kinds)
    {
        var selected = kinds.Select(kind => Load(workspace, kind)).ToArray();
        var leases = new List<FileStream>();
        try
        {
            // Hold every selected operation and runtime lease before recording
            // anything. Scoped retirement lets Archive retain durable receipt
            // resolution until its failed peers have their original crash marks.
            // No process is terminated or lost volatile result declared saved.
            foreach (var options in selected.OrderBy(value => value.Kind)) leases.Add(OperationLease(options));
            foreach (var options in selected)
            {
                var state = Observe(options);
                using var process = state is null ? null : OwnedProcess(options, state);
                if (process is not null) throw new InvalidOperationException("A selected service process is still alive; crash retirement is forbidden.");
                leases.Add(StoppedRuntimeGuard(options));
            }
            foreach (var options in selected)
            {
                var state = Observe(options);
                if (state is null || state.SafelyStopped || HasCrashRetirement(options, state)) continue;
                var path = CrashRetirementFile(options, state.Identity);
                Contained(Path.Combine(workspace, "work", "runtime"), path);
                if (File.Exists(path)) throw new InvalidDataException("The original crash record changed; retain it for diagnosis.");
                var record = new CrashRetirement(state.Identity, Hash(options.StateFile), DateTimeOffset.UtcNow,
                    JsonDocument.Parse(File.ReadAllBytes(options.StateFile)).RootElement.Clone());
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                JsonSerializer.Serialize(output, record, Json); output.Flush(true);
                Print(new { options.Kind, crashRetired = true, original = state.Identity, safelyStopped = false,
                    durableRecovery = "Existing Archive receipts and owner fences remain authoritative." });
            }
        }
        finally { foreach (var lease in leases.AsEnumerable().Reverse()) lease.Dispose(); }
    }
    private static ServiceControlClient Client(ServiceHostConfiguration options, byte[] key, Guid? instance = null)
        => new(new ServiceControlClientOptions
        {
            ManagementPrincipalId = options.ManagementPrincipalId, AuthenticationKey = key,
            Host = options.ManagementAddress, Port = options.ManagementPort,
            ExpectedKind = options.Kind, ExpectedDeploymentId = options.DeploymentId,
            ExpectedInstanceId = instance, ClientInstanceId = Guid.NewGuid(),
            MaximumFrameBytes = options.MaximumControlFrameBytes,
            ConnectTimeoutMilliseconds = Math.Min(options.StartupTimeoutMilliseconds, 5000),
            RequestTimeoutMilliseconds = Math.Min(options.QuiesceTimeoutMilliseconds, 15000)
        });
    private static byte[] Key(ServiceHostConfiguration options)
        => options.LoadManagementKey();
    private static async Task<ServiceHealthSnapshot> HealthAsync(ServiceHostConfiguration options, Guid? instance = null,
        CancellationToken cancellationToken = default)
    {
        var key = Key(options);
        try
        {
            await using var client = Client(options, key, instance);
            return await client.HealthAsync(cancellationToken);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    private static async Task StatusAsync(ServiceHostConfiguration options)
    {
        var state = Observe(options);
        var health = await HealthAsync(options, state?.Identity.InstanceId);
        Print(new { options.Kind, authenticated = true, health, process = state });
    }
    private static async Task<object> InspectAsync(string workspace, ServiceKind kind)
    {
        var role = kind.ToString().ToLowerInvariant();
        try
        {
            var options = Load(workspace, kind);
            var state = Observe(options);
            using var process = state is null ? null : OwnedProcess(options, state);
            ServiceHealthSnapshot? health = null;
            var diagnostic = process is null ? "未运行" : "管理健康尚未确认";
            if (process is not null)
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    health = await HealthAsync(options, state!.Identity.InstanceId, timeout.Token);
                    diagnostic = health.Reason;
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or System.Net.Sockets.SocketException)
                { diagnostic = "进程存在，但管理鉴权或健康读取未完成"; }
            var directory = Path.Combine(workspace, "work", "build", Projects[kind], "bin", "Debug", "net8.0");
            var available = true;
            try { RequireCompleteBuild(directory, Projects[kind]); }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException) { available = false; }
            var deployment = Read<Deployment>(PointerFile(options));
            return new
            {
                role, running = process is not null, ready = health is { State: ServiceHealthState.Ready, AdmitsNewWork: true },
                authenticated = health is not null, pid = process?.Id, instanceId = process is null ? (Guid?)null : state!.Identity.InstanceId,
                lifecycle = process is null ? state?.Lifecycle ?? "Stopped" : state!.Lifecycle,
                health, healthState = health?.State.ToString(), diagnostic, sha256 = process is null ? null : state!.BuildHash,
                deploymentId = options.DeploymentId, managementPort = options.ManagementPort,
                buildAvailable = available, buildDirectory = directory,
                buildSha256 = available ? Hash(Path.Combine(directory, Projects[kind] + ".dll")) : null,
                dll = deployment is null ? null : Path.Combine(deployment.Directory, deployment.Project + ".dll"),
                stdout = state?.StandardOutputLogPath, stderr = state?.StandardErrorLogPath
            };
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or ArgumentException)
        { return new { role, running = false, ready = false, authenticated = false, buildAvailable = false, diagnostic = "服务配置或进程归属无法确认" }; }
    }
    private static async Task StartAsync(ServiceHostConfiguration options)
    {
        using var lease = OperationLease(options);
        var previous = Observe(options);
        if (previous is not null)
        {
            using var active = OwnedProcess(options, previous);
            if (active is not null)
            {
                Print(new { options.Kind, reused = true, authenticated = true,
                    health = await HealthAsync(options, previous.Identity.InstanceId) }); return;
            }
        }
        RequireStopped(options);
        var deployment = Read<Deployment>(PointerFile(options)) ?? throw new InvalidDataException("Prepare a complete runtime snapshot using deploy first.");
        if (deployment.DeploymentId != options.DeploymentId || deployment.Project != Projects[options.Kind])
            throw new InvalidDataException("Prepared build has a different role or deployment identity.");
        Contained(Path.Combine(options.Workspace, "work", "runtime"), deployment.Directory);
        RequireCompleteBuild(deployment.Directory, deployment.Project);
        var dll = Path.Combine(deployment.Directory, deployment.Project + ".dll");
        if (Hash(dll) != deployment.BuildHash) throw new InvalidDataException("Prepared host build hash changed.");
        var info = new ProcessStartInfo("dotnet")
        { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = options.Workspace };
        info.ArgumentList.Add(dll); info.ArgumentList.Add(options.Kind == ServiceKind.Archive ? "--service-config" : "--config");
        info.ArgumentList.Add(options.ConfigurationFile);
        using var process = StartIndependentServiceProcess(info);
        using var startup = new CancellationTokenSource(options.StartupTimeoutMilliseconds);
        var deadline = Environment.TickCount64 + options.StartupTimeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            if (process.HasExited) throw new InvalidOperationException("The service exited during startup; inspect its instance logs.");
            var state = Observe(options);
            if (state is not null && state.ProcessId == process.Id
                && MatchesStartTime(process, state.ProcessStartUtcTicks) && state.BuildHash == deployment.BuildHash)
            {
                try
                {
                    var health = await HealthAsync(options, state.Identity.InstanceId, startup.Token);
                    Print(new { options.Kind, lifecycleStarted = true, gameplayReady = health.State == ServiceHealthState.Ready,
                        authenticated = true, health }); return;
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or System.Net.Sockets.SocketException) { }
            }
            await Task.Delay(200, startup.Token);
        }
        throw new TimeoutException("Startup is unknown; the process remains owned and is not force-stopped.");
    }

    private static async Task StartFleetAsync(string workspace)
    {
        foreach (var kind in new[] { ServiceKind.Archive, ServiceKind.Login })
        {
            var options = Load(workspace, kind);
            await StartAsync(options);
            await WaitForGameplayAdmissionAsync(options);
        }
        var game = Load(workspace, ServiceKind.Game); var map = Load(workspace, ServiceKind.Map);
        // Both real listeners can authenticate before either application is
        // ready; their mutually captured runtime identities are never guessed.
        await Task.WhenAll(StartAsync(game), StartAsync(map));
        await Task.WhenAll(WaitForGameplayAdmissionAsync(game), WaitForGameplayAdmissionAsync(map));
        var gateway = Load(workspace, ServiceKind.Gateway);
        await StartAsync(gateway); await WaitForGameplayAdmissionAsync(gateway);
    }
    private static async Task WaitForGameplayAdmissionAsync(ServiceHostConfiguration options)
    {
        using var timeout = new CancellationTokenSource(options.StartupTimeoutMilliseconds);
        var deadline = Environment.TickCount64 + options.StartupTimeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            var state = Observe(options);
            if (state is not null)
            {
                using var process = OwnedProcess(options, state);
                if (process is null) throw new InvalidOperationException("Original service exited before real gameplay admission.");
                try
                {
                    var health = await HealthAsync(options, state.Identity.InstanceId, timeout.Token);
                    var capability = options.Kind switch
                    {
                        ServiceKind.Archive => ServiceCapability.Persistence, ServiceKind.Login => ServiceCapability.Authentication,
                        ServiceKind.Game => ServiceCapability.CharacterAssets, ServiceKind.Map => ServiceCapability.SceneRuntime,
                        _ => ServiceCapability.ConnectionRouting
                    };
                    if (health.AdmitsNewWork && health.ReadyCapabilities.Contains(capability)
                        && health.State is ServiceHealthState.Ready or ServiceHealthState.Degraded)
                    {
                        Print(new { options.Kind, actualGameplayAdmission = true, authenticated = true, health }); return;
                    }
                    if (health.State is ServiceHealthState.Draining or ServiceHealthState.RecoveryRequired)
                        throw new InvalidOperationException("Service cannot admit new gameplay while original recovery/drain remains owned.");
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or System.Net.Sockets.SocketException) { }
            }
            await Task.Delay(200, timeout.Token);
        }
        throw new TimeoutException("Gameplay startup remains unknown; exact service processes and recovery roots remain owned.");
    }

    private static void RequireArchiveDependenciesStopped(ServiceHostConfiguration options)
    {
        if (options.Kind != ServiceKind.Archive) return;
        foreach (var kind in StartupOrder.Where(kind => kind != ServiceKind.Archive))
        {
            var peer = Load(options.Workspace, kind); var state = Observe(peer);
            if (state is null) { using var guard = StoppedRuntimeGuard(peer); continue; }
            using var process = OwnedProcess(peer, state);
            if (process is not null || !state.SafelyStopped && !HasCrashRetirement(peer, state))
                throw new InvalidOperationException("Archive stops last, after game and scene finalization.");
            using var releasedLease = StoppedRuntimeGuard(peer);
        }
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port is >= 6545 and <= 6548))
            throw new InvalidOperationException("The legacy combined game must finish its own final-save shutdown before Archive.");
    }
    private static async Task<DrainJournal> BeginAsync(ServiceHostConfiguration options)
    {
        var state = Observe(options) ?? throw new InvalidDataException("The service has no owned runtime state.");
        using var process = OwnedProcess(options, state) ?? throw new InvalidOperationException("The original service has exited; recovery is required.");
        await HealthAsync(options, state.Identity.InstanceId);
        var journal = Read<DrainJournal>(JournalFile(options));
        if (journal is not null && journal.Target != state.Identity)
        {
            if (!journal.Complete) ArchiveCrashRetiredDrain(options, journal);
            journal = null;
        }
        journal ??= new(Guid.NewGuid(), state.Identity, false);
        Write(JournalFile(options), journal); // Before first send: unknown acceptance retains the same root.
        var key = Key(options);
        try
        {
            await using var client = Client(options, key, journal.Target.InstanceId);
            var result = await client.BeginDrainAsync(journal.OperationId, CancellationToken.None);
            if (result.Drain is not null)
            {
                RequireOriginalRoot(journal, result);
                journal = journal with { Root = result.Drain };
                Write(JournalFile(options), journal);
            }
            Print(result);
            if (result.Phase is ServiceDrainPhase.Unknown or ServiceDrainPhase.Rejected or ServiceDrainPhase.RecoveryRequired)
                throw new InvalidOperationException("Drain admission is unresolved; the exact root is retained.");
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        return journal;
    }
    private static void ArchiveCrashRetiredDrain(ServiceHostConfiguration options, DrainJournal journal)
    {
        // A previously accepted crash retirement may precede a new incarnation.
        // Preserve its unresolved drain as crash evidence, never as normal save
        // completion. An unretired or still-live original remains a hard fence.
        var retirement = Read<CrashRetirement>(CrashRetirementFile(options, journal.Target));
        if (retirement is not { Kind: "crash-retired" } || retirement.Target != journal.Target
            || retirement.OriginalStateHash.Length != 64
            || retirement.OriginalState.Deserialize<ObservedProcess>(Json) is not { } original
            || original.Identity != journal.Target)
            throw new InvalidOperationException("The old drain root is unresolved; do not replace its target instance.");
        // This is immutable evidence for an already retired incarnation. A PID
        // reused since retirement cannot be that original process. Do not touch
        // the new owner, and retain the strict OwnedProcess gate for live state.
        try
        {
            using var originalProcess = Process.GetProcessById(original.ProcessId);
            if (MatchesStartTime(originalProcess, original.ProcessStartUtcTicks))
                throw new InvalidOperationException("The retired drain original is still alive.");
        }
        catch (ArgumentException) { } // The recorded PID no longer exists.
        var path = JournalFile(options) + ".crash-" + journal.Target.InstanceId.ToString("N") + ".json";
        Contained(Path.Combine(options.Workspace, "work", "runtime"), path);
        if (File.Exists(path))
        {
            if (Read<DrainJournal>(path) != journal)
                throw new InvalidDataException("The retired drain evidence changed.");
        }
        else
        {
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(output, journal, Json); output.Flush(true);
        }
        Print(new { options.Kind, journal.OperationId, original = journal.Target,
            crashDrainArchived = true, safelyStopped = false });
    }
    private static async Task WaitDrainedAsync(ServiceHostConfiguration options, DrainJournal journal)
    {
        using var timeout = new CancellationTokenSource(options.DrainTimeoutMilliseconds);
        var deadline = Environment.TickCount64 + options.DrainTimeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            var key = Key(options);
            try
            {
                await using var client = Client(options, key, journal.Target.InstanceId);
                var status = await client.ResolveDrainAsync(journal.OperationId, timeout.Token);
                RequireOriginalRoot(journal, status);
                if (status.Phase is ServiceDrainPhase.Drained or ServiceDrainPhase.Quiesced) return;
                if (status.Phase is ServiceDrainPhase.RecoveryRequired or ServiceDrainPhase.Unknown or ServiceDrainPhase.Rejected)
                    throw new InvalidOperationException("The original drain is unresolved; no forced stop is allowed.");
            }
            finally { CryptographicOperations.ZeroMemory(key); }
            await Task.Delay(200, timeout.Token);
        }
        throw new TimeoutException("Drain has not completed; retain the original operation and live service.");
    }
    private static async Task QuiesceAsync(ServiceHostConfiguration options, DrainJournal journal)
    {
        var state = Observe(options) ?? throw new InvalidDataException("Original runtime state is required.");
        using var process = OwnedProcess(options, state);
        if (state.Identity != journal.Target) throw new InvalidDataException("The drain target changed.");
        if (process is not null)
        {
            using var timeout = new CancellationTokenSource(options.QuiesceTimeoutMilliseconds);
            var key = Key(options);
            try
            {
                await using var client = Client(options, key, journal.Target.InstanceId);
                var status = await client.QuiesceAsync(journal.OperationId, timeout.Token);
                RequireOriginalRoot(journal, status);
                if (status.Phase != ServiceDrainPhase.Quiesced) throw new InvalidOperationException("Quiesce was not confirmed.");
            }
            finally { CryptographicOperations.ZeroMemory(key); }
            await RequireNormalProcessExitAsync(process, timeout.Token);
        }
        var stopped = Observe(options);
        if (stopped?.Identity != journal.Target || stopped.SafelyStopped != true)
            throw new InvalidOperationException("Normal final shutdown was not recorded; recovery is required.");
        Write(JournalFile(options), journal with { Complete = true });
        Print(new { options.Kind, stopped = true, forced = false, journal.OperationId });
    }
    private static void RequireOriginalRoot(DrainJournal journal, ServiceDrainStatus status)
    {
        if (status.OperationId != journal.OperationId || status.Target != journal.Target
            || journal.Root is not null && status.Drain != journal.Root)
            throw new InvalidDataException("The original drain request root changed; recovery is required.");
    }
    private static async Task StopOneAsync(ServiceHostConfiguration options)
    {
        using var lease = OperationLease(options); RequireArchiveDependenciesStopped(options);
        var state = Observe(options);
        if (state is null)
        {
            using var guard = StoppedRuntimeGuard(options);
            Print(new { options.Kind, running = false, ownedRuntime = false }); return;
        }
        using var process = OwnedProcess(options, state);
        if (process is null)
        {
            ConfirmAlreadyStopped(options, state);
            Print(new { options.Kind, stopped = true, alreadyStopped = true }); return;
        }
        var journal = await BeginAsync(options); await WaitDrainedAsync(options, journal); await QuiesceAsync(options, journal);
    }
    private static async Task StopAllAsync(string workspace)
    {
        var options = StartupOrder.ToDictionary(kind => kind, kind => Load(workspace, kind));
        var leases = new List<FileStream>(); var journals = new Dictionary<ServiceKind, DrainJournal>();
        try
        {
            foreach (var kind in StartupOrder.Order()) leases.Add(OperationLease(options[kind]));
            async Task<DrainJournal?> Begin(ServiceKind kind)
            {
                var state = Observe(options[kind]);
                if (state is null) { using var guard = StoppedRuntimeGuard(options[kind]); return null; }
                using var process = OwnedProcess(options[kind], state);
                if (process is null)
                { ConfirmAlreadyStopped(options[kind], state); return null; }
                return await BeginAsync(options[kind]);
            }
            async Task RecordBegin(ServiceKind kind)
            {
                var journal = await Begin(kind);
                if (journal is not null) journals.Add(kind, journal);
            }
            await RecordBegin(ServiceKind.Gateway); await RecordBegin(ServiceKind.Login);
            var participants = new[] { ServiceKind.Game, ServiceKind.Map };
            var begun = await Task.WhenAll(participants.Select(Begin));
            for (var index = 0; index < participants.Length; index++)
                if (begun[index] is { } journal) journals.Add(participants[index], journal);
            await Task.WhenAll(new[] { ServiceKind.Game, ServiceKind.Map }.Where(journals.ContainsKey)
                .Select(kind => WaitDrainedAsync(options[kind], journals[kind])));
            foreach (var kind in new[] { ServiceKind.Map, ServiceKind.Game, ServiceKind.Login, ServiceKind.Gateway })
                if (journals.TryGetValue(kind, out var journal))
                { await WaitDrainedAsync(options[kind], journal); await QuiesceAsync(options[kind], journal); }
            RequireArchiveDependenciesStopped(options[ServiceKind.Archive]);
            await RecordBegin(ServiceKind.Archive);
            if (journals.TryGetValue(ServiceKind.Archive, out var archive))
            { await WaitDrainedAsync(options[ServiceKind.Archive], archive); await QuiesceAsync(options[ServiceKind.Archive], archive); }
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
    }
    private static void ConfirmAlreadyStopped(ServiceHostConfiguration options, ObservedProcess state)
    {
        if (!state.SafelyStopped && !HasCrashRetirement(options, state)) throw new InvalidOperationException("Previous shutdown is unresolved.");
        using var releasedLease = StoppedRuntimeGuard(options);
        var previous = Read<DrainJournal>(JournalFile(options));
        if (previous is not null && previous.Target == state.Identity)
            Write(JournalFile(options), previous with { Complete = true });
    }

    private sealed record Deployment(string Project, string Directory, string BuildHash, Guid DeploymentId);
    private sealed record ObservedProcess(ServiceInstanceIdentity Identity, string BuildHash, int ProcessId,
        long ProcessStartUtcTicks, string Lifecycle, bool SafelyStopped,
        string? StandardOutputLogPath = null, string? StandardErrorLogPath = null);
    private sealed record DrainJournal(Guid OperationId, ServiceInstanceIdentity Target, bool Complete,
        ServiceDrainIdentity? Root = null);
}
