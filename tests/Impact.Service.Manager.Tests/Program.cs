using System.Diagnostics;
using System.Reflection;
using Impact.Service.Manager;
using Impact.Service.Transport;

if (args.Length > 0 && args[0] == "--job-broker") return await WindowsJobDetachTests.Broker(args[1..]);
if (args.Length > 0 && args[0] == "--independent-child") return await WindowsJobDetachTests.Child(args[1..]);
if (args.Length == 2 && args[0] == "--child")
{
    Console.WriteLine("ready");
    await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
    return int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
}
if (args.Length != 0) throw new ArgumentException("This focused process check takes no arguments.");

await VerifyExit(0, waitAfterExit: false);
await VerifyExit(37, waitAfterExit: false);
await VerifyExit(0, waitAfterExit: true);
await VerifyExit(37, waitAfterExit: true);
await VerifyIdentityFence();
VerifySafeDiagnostic();
await WindowsJobDetachTests.Run();
Console.WriteLine("Manager original process handle, real zero/nonzero exit, already-exited observation, identity fence and safe diagnostic PASS.");
return 0;

static async Task<Process> Child(int code)
{
    var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    info.ArgumentList.Add("--child"); info.ArgumentList.Add(code.ToString(System.Globalization.CultureInfo.InvariantCulture));
    var process = Process.Start(info) ?? throw new InvalidOperationException("Test-owned child could not start.");
    Require(await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) == "ready", "Test-owned child was not ready.");
    return process;
}
static async Task VerifyExit(int code, bool waitAfterExit)
{
    using var child = await Child(code);
    using var original = ServiceManagerCommand.OpenOriginalProcess(child.Id, child.StartTime.ToUniversalTime().Ticks)
        ?? throw new InvalidOperationException("Live original child disappeared.");
    Require(!original.SafeHandle.IsInvalid && !original.SafeHandle.IsClosed, "Original handle was not retained.");
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    Task observed;
    if (waitAfterExit)
    {
        await child.StandardInput.WriteLineAsync("exit");
        await child.WaitForExitAsync(deadline.Token);
        Require(original.HasExited, "Already-exited fixture did not actually exit.");
        observed = ServiceManagerCommand.RequireNormalProcessExitAsync(original, deadline.Token);
    }
    else
    {
        observed = ServiceManagerCommand.RequireNormalProcessExitAsync(original, deadline.Token);
        await child.StandardInput.WriteLineAsync("exit");
    }
    if (code == 0) await observed;
    else
    {
        try { await observed; throw new Exception("A nonzero child was accepted as normal shutdown."); }
        catch (InvalidOperationException failure)
        {
            Require(original.ExitCode == code, "Nonzero original exit code changed.");
            var path = ServiceManagerCommand.TryRecordFailure(Directory.GetCurrentDirectory(), "down", "Game", failure);
            Require(path is not null && File.ReadAllText(path).Contains($"code {code}", StringComparison.Ordinal),
                "The controlled local exit-code failure message was not preserved in the safe diagnostic.");
        }
    }
    Require(original.ExitCode == code, "The retained original exit code could not be read.");
    Console.WriteLine($"Owned child exit={code}, waitAfterExit={waitAfterExit}: PASS.");
}
static async Task VerifyIdentityFence()
{
    using var child = await Child(0);
    try
    {
        // A reused PID is never the original instance: a different start time means
        // the recorded original is gone, so no handle may be returned or terminated.
        using var rejected = ServiceManagerCommand.OpenOriginalProcess(child.Id, child.StartTime.ToUniversalTime().Ticks + 1);
        Require(rejected is null, "A wrong original StartTime was accepted as the original process.");
        Require(!child.HasExited, "An identity rejection stopped the child.");
    }
    finally
    {
        await child.StandardInput.WriteLineAsync("exit");
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }
    Console.WriteLine("Original PID/StartTime mismatch reports absence and never adopts the reused PID: PASS.");
}
static void VerifySafeDiagnostic()
{
    var workspace = Directory.GetCurrentDirectory();
    Require(File.Exists(Path.Combine(workspace, "AGENTS.md")), "Run this focused check from the workspace.");
    const string secret = "private-test-credential-do-not-record";
    Exception error;
    try { throw new ServiceControlException("password=" + secret, new InvalidDataException("token=" + secret)); }
    catch (ServiceControlException captured) { error = captured; }
    var path = ServiceManagerCommand.TryRecordFailure(workspace, "down", "Game", error);
    Require(path is not null && File.Exists(path), "The safe ignored failure diagnostic was not written.");
    var saved = File.ReadAllText(path!);
    Require(!saved.Contains(secret, StringComparison.Ordinal) && saved.Contains("ServiceControlException", StringComparison.Ordinal)
        && saved.Contains("Program.cs", StringComparison.Ordinal) && saved.Contains("MessageOmitted", StringComparison.Ordinal),
        "Safe diagnostic lost its real stack/type or retained untrusted message material.");
    Console.WriteLine("Safe diagnostic retains type/stack and omits remote/configuration message material: " + path);
}
static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
