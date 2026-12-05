using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Impact.Service.Manager;
using Microsoft.Win32.SafeHandles;

internal static class WindowsJobDetachTests
{
    private static readonly string[] ExactArguments = ["", "space argument", "quote\"inside", "trailing\\", "two\\\\\"quotes", "中文参数"];

    internal static async Task Run()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("Windows job detach proof: SKIP on non-Windows."); return; }
        await Verify("inherited");
        await Verify("independent");
        await Verify("denied");
        Console.WriteLine("Independent Windows launch: parent exit/job close survival, inherited negative control, exact arguments/cwd and denied-breakaway rejection PASS.");
    }

    private static async Task Verify(string mode)
    {
        var directory = Path.GetFullPath(Path.Combine("work", "tmp", "manager job proof " + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(directory);
        var info = Self("--job-broker", directory, mode);
        info.RedirectStandardInput = true; info.RedirectStandardOutput = true;
        using var broker = Process.Start(info) ?? throw new InvalidOperationException("Test broker was not started.");
        using var job = CreateJobObject(IntPtr.Zero, null);
        Require(!job.IsInvalid, "Test-owned job was not created.");
        var limits = new ExtendedLimit { Basic = new BasicLimit { Flags = 0x2000u | (mode == "denied" ? 0u : 0x800u) } };
        Require(SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimit>()), "Test-owned job limits were not set.");
        Require(await broker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) == "broker-ready", "Test broker was not ready.");
        Require(AssignProcessToJobObject(job, broker.SafeHandle), "Test broker could not enter its own kill-on-close job.");
        try
        {
            await broker.StandardInput.WriteLineAsync("launch");
            var outcome = await broker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
            if (mode == "denied")
            {
                Require(outcome == "breakaway-refused", "A job that forbids breakaway was silently accepted.");
                Require(!File.Exists(Path.Combine(directory, "child.json")), "A refused launch still ran the child.");
                await broker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                Require(broker.ExitCode == 0, "Denied-breakaway broker did not exit normally.");
                Console.WriteLine("Job forbids breakaway: explicit failure, no child/fallback PASS.");
                return;
            }
            Require(int.TryParse(outcome, out var pid), "Test broker did not identify its exact child.");
            using var child = Process.GetProcessById(pid);
            _ = child.SafeHandle;
            var ready = JsonSerializer.Deserialize<ChildProof>(File.ReadAllText(Path.Combine(directory, "child.json")))!;
            Require(ready.ProcessId == child.Id && ready.WorkingDirectory == directory && ready.Arguments.SequenceEqual(ExactArguments),
                "Independent launch changed actual arguments, Unicode, empty values or working directory.");
            Require(IsProcessInJob(child.SafeHandle, job.DangerousGetHandle(), out var inOwnedJob)
                && inOwnedJob == (mode == "inherited"), "The child retained the exact parent kill-on-close job unexpectedly.");
            await broker.StandardInput.WriteLineAsync("exit");
            await broker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Require(broker.ExitCode == 0, "The owned parent broker did not exit normally.");
            job.Dispose(); // Closes this test's own job, never a service/tool job.
            if (mode == "inherited")
            {
                await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                Require(!File.Exists(Path.Combine(directory, "release.flag")) && !File.Exists(Path.Combine(directory, "normal-exit.flag")),
                    "Inherited negative control unexpectedly completed its normal release path.");
                Console.WriteLine($"Inherited owned child {pid} exited on its own job close without normal release (OS code={child.ExitCode}): negative control PASS.");
            }
            else
            {
                await Task.Delay(250);
                Require(!child.HasExited, "Independent child did not survive the original parent exit and job close.");
                File.WriteAllText(Path.Combine(directory, "release.flag"), "normal-exit");
                using var exitDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await ServiceManagerCommand.RequireNormalProcessExitAsync(child, exitDeadline.Token);
                Require(File.Exists(Path.Combine(directory, "normal-exit.flag")), "Independent child omitted its actual normal completion.");
                Console.WriteLine($"Independent owned child {pid} escaped the exact parent job and survived parent exit/job close, retained exact args/cwd, then exited 0 (any outer job={ready.InJob}): PASS.");
            }
        }
        finally { File.WriteAllText(Path.Combine(directory, "release.flag"), "normal-exit"); }
    }

    internal static async Task<int> Broker(string[] args)
    {
        var (directory, mode) = (args[0], args[1]);
        Console.WriteLine("broker-ready");
        _ = await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
        var info = Self(["--independent-child", directory, .. ExactArguments]);
        info.WorkingDirectory = directory;
        Process child;
        try
        {
            child = mode == "inherited" ? Process.Start(info) ?? throw new IOException("Own child missing.")
                : ServiceManagerCommand.StartIndependentServiceProcess(info);
        }
        catch (InvalidOperationException failure) when (mode == "denied" && failure.Message.Contains("job breakaway was not granted", StringComparison.Ordinal))
        { Console.WriteLine("breakaway-refused"); return 0; }
        using (child)
        {
            var deadline = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(directory, "child.json")))
            {
                Require(!child.HasExited && deadline.Elapsed < TimeSpan.FromSeconds(10), "Own child did not publish its exact proof.");
                await Task.Delay(10);
            }
            Console.WriteLine(child.Id);
            _ = await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
        }
        return 0;
    }

    internal static async Task<int> Child(string[] args)
    {
        using var current = Process.GetCurrentProcess();
        Require(IsProcessInJob(current.SafeHandle, IntPtr.Zero, out var inJob), "Actual child job could not be queried.");
        var proof = new ChildProof(Environment.ProcessId, Directory.GetCurrentDirectory(), args[1..], inJob);
        var path = Path.Combine(args[0], "child.json");
        File.WriteAllText(path + ".pending", JsonSerializer.Serialize(proof));
        File.Move(path + ".pending", path);
        var deadline = Stopwatch.StartNew();
        while (!File.Exists(Path.Combine(args[0], "release.flag")))
        {
            if (deadline.Elapsed > TimeSpan.FromSeconds(20)) return 43; // Own children cannot become persistent daemons.
            await Task.Delay(25);
        }
        File.WriteAllText(Path.Combine(args[0], "normal-exit.flag"), "completed-normal-release");
        return 0;
    }

    private static ProcessStartInfo Self(params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Directory.GetCurrentDirectory() };
        info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed record ChildProof(int ProcessId, string WorkingDirectory, string[] Arguments, bool InJob);
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimit
    {
        internal long ProcessTime, JobTime;
        internal uint Flags;
        internal UIntPtr MinimumWorking, MaximumWorking;
        internal uint ActiveProcesses;
        internal UIntPtr Affinity;
        internal uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimit
    {
        internal BasicLimit Basic;
        internal ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        internal UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }
    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref ExtendedLimit information, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessInJob(SafeProcessHandle process, IntPtr job, [MarshalAs(UnmanagedType.Bool)] out bool inJob);
}
