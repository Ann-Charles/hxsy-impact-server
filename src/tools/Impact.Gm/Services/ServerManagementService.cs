using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Impact.Gm.Services;

public sealed record ServerOperationRequest(Guid RequestId, string Action, string Target = "all");
public sealed record ServerOperation(Guid Id, string Action, string Status, DateTimeOffset StartedUtc,
    DateTimeOffset? CompletedUtc, int ExitCode, string Message, string Target = "all");
public sealed record ServerOperationView(ServerOperation Operation, string Phase, string Log, string LogPath);

// Only fixed workspace scripts and fixed action names are accepted. No shell text comes from HTTP.
public sealed class ServerManagementService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Worker(Guid Id, int Pid, DateTimeOffset CreatedUtc);
    private readonly string workspace;
    private readonly string jobs;
    private readonly string pointer;
    private readonly string admissionMutex;
    private readonly SemaphoreSlim statusGate = new(1);
    private JsonElement? cachedState;
    private DateTimeOffset stateExpires;

    public ServerManagementService(string workspace)
    {
        this.workspace = Path.GetFullPath(workspace);
        jobs = Path.Combine(this.workspace, "work", "logs", "server-management");
        pointer = Path.Combine(this.workspace, "work", "runtime", "server-operation.local.json");
        admissionMutex = "Local\\ImpactGmServerAdmission-" + Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(this.workspace.ToLowerInvariant())))[..16];
    }

    public async Task<JsonElement> StateAsync(CancellationToken token, bool refresh = false)
    {
        await statusGate.WaitAsync(token);
        try
        {
            if (!refresh && cachedState is { } cached && DateTimeOffset.UtcNow < stateExpires) return cached;
            var info = Shell("local_services.ps1");
            info.ArgumentList.Add("-Mode"); info.ArgumentList.Add("status"); info.ArgumentList.Add("-AsJson");
            info.RedirectStandardOutput = true; info.RedirectStandardError = true;
            using var process = Process.Start(info) ?? throw new IOException("无法读取服务端运行状态。");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(); // Only this read-only status child.
                throw;
            }
            var text = await output;
            if (process.ExitCode != 0) throw new IOException("服务端运行归属无法确认：" + (await error).Trim());
            cachedState = JsonSerializer.Deserialize<JsonElement>(text.Trim().TrimStart('\uFEFF'), Json);
            stateExpires = DateTimeOffset.UtcNow.AddSeconds(3);
            return cachedState.Value;
        }
        finally { statusGate.Release(); }
    }

    public ServerOperationView? Current()
    {
        if (!File.Exists(pointer)) return null;
        var worker = Read<Worker>(pointer);
        return View(worker.Id, worker);
    }

    public ServerOperationView Start(ServerOperationRequest request)
    {
        if (request.RequestId == Guid.Empty || request.Action is not ("build" or "deploy" or "restart" or "start" or "stop")
            || request.Target is not ("all" or "gateway" or "login" or "game" or "map" or "archive")
            || request.Action == "deploy" && request.Target != "all")
            throw new ArgumentException("请选择有效操作及五服务目标；完整部署仅支持全部服务。");
        using var admission = new Mutex(false, admissionMutex);
        bool acquired;
        try { acquired = admission.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) throw new InvalidOperationException("另一个服务端操作正在提交，请刷新状态。");
        try
        {
            Directory.CreateDirectory(jobs);
            var metadata = JobPath(request.RequestId, ".json");
            if (File.Exists(metadata))
            {
                var previous = View(request.RequestId, null);
                if (previous.Operation.Action != request.Action || previous.Operation.Target != request.Target)
                    throw new ArgumentException("操作编号已用于其它操作或服务目标。");
                return previous; // A lost HTTP reply never launches a second build/restart.
            }
            if (Current()?.Operation.Status is "queued" or "running")
                throw new InvalidOperationException("服务端操作执行中，请等待完成。");
            var queued = new ServerOperation(request.RequestId, request.Action, "queued", DateTimeOffset.UtcNow,
                null, 0, "等待执行", request.Target);
            Write(metadata, queued);
            Write(pointer, new Worker(request.RequestId, 0, queued.StartedUtc));
            var launched = false;
            try
            {
                var info = Shell("server_management_job.ps1");
                info.ArgumentList.Add("-Action"); info.ArgumentList.Add(request.Action);
                info.ArgumentList.Add("-OperationId"); info.ArgumentList.Add(request.RequestId.ToString());
                info.ArgumentList.Add("-Target"); info.ArgumentList.Add(request.Target);
                using var process = Process.Start(info) ?? throw new IOException("服务端操作进程启动失败。");
                launched = true;
                Write(pointer, new Worker(request.RequestId, process.Id, process.StartTime.ToUniversalTime()));
                stateExpires = default;
                return View(request.RequestId, Read<Worker>(pointer));
            }
            catch
            {
                // A post-launch read/write failure must not replace a running worker's result.
                if (!launched)
                    Write(metadata, queued with
                    {
                        Status = "failed",
                        CompletedUtc = DateTimeOffset.UtcNow,
                        ExitCode = 1,
                        Message = "操作进程未能启动，请查看GM日志并刷新运行状态。"
                    });
                throw;
            }
        }
        finally { admission.ReleaseMutex(); }
    }

    private ServerOperationView View(Guid id, Worker? worker)
    {
        var operation = Read<ServerOperation>(JobPath(id, ".json"));
        if (operation.Status is "queued" or "running")
        {
            if (worker is null && File.Exists(pointer))
            {
                var active = Read<Worker>(pointer);
                if (active.Id == id) worker = active;
            }
            var alive = worker is { Pid: > 0 } && WorkerAlive(worker);
            if (!alive && DateTimeOffset.UtcNow - operation.StartedUtc > TimeSpan.FromSeconds(15))
                operation = operation with
                {
                    Status = "failed",
                    ExitCode = 1,
                    Message = "操作进程已中断，请检查运行状态和日志；未自动重试。"
                };
        }
        var path = JobPath(id, ".log");
        var log = ReadTail(path);
        var phase = log.Split('\n').LastOrDefault(line => line.Trim().StartsWith("STEP=", StringComparison.Ordinal))?.Trim()[5..] ?? "queued";
        return new(operation, phase, log, Path.GetRelativePath(workspace, path).Replace('\\', '/'));
    }

    private static bool WorkerAlive(Worker worker)
    {
        try
        {
            using var process = Process.GetProcessById(worker.Pid);
            return !process.HasExited && process.StartTime.ToUniversalTime() == worker.CreatedUtc.UtcDateTime;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    private ProcessStartInfo Shell(string script)
    {
        var info = new ProcessStartInfo("powershell.exe") { WorkingDirectory = workspace, UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("-NoProfile"); info.ArgumentList.Add("-NonInteractive");
        // Only this child may execute the fixed workspace script; machine/user policy stays unchanged.
        info.ArgumentList.Add("-ExecutionPolicy"); info.ArgumentList.Add("Bypass"); info.ArgumentList.Add("-File");
        info.ArgumentList.Add(Path.Combine(workspace, "scripts", "dev", script));
        return info;
    }

    private string JobPath(Guid id, string extension) => Path.Combine(jobs, id.ToString("N") + extension);
    private static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
        ?? throw new IOException("操作状态缺失，请刷新。");
    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Json), new UTF8Encoding(false));
        File.Move(temporary, path, true);
    }

    private static string ReadTail(string path)
    {
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var trimmed = stream.Length > 24000;
        if (trimmed) stream.Seek(-24000, SeekOrigin.End);
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        if (trimmed) reader.ReadLine();
        return reader.ReadToEnd();
    }
}
