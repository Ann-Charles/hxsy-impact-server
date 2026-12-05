using System.Reflection;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task HostLifecycleAtomicity()
    {
        await VerifyMapDrainDependency();
        var app = new LifecycleApplication(); var lifecycle = CreateLifecycle(app);
        var startup = LifecycleTask(lifecycle, "StartApplicationAsync", CancellationToken.None);
        await app.Started.Task.WaitAsync(Bound);
        var root = Guid.NewGuid(); var drain = LifecycleResult(lifecycle, "BeginDrainAsync", root);
        Require(ReferenceEquals(drain, LifecycleResult(lifecycle, "BeginDrainAsync", root)) && app.DrainCalls == 0 && app.CloseCalls > 0,
            "Drain duplicated its accepted root or passed an unfinished startup.");
        var premature = await LifecycleResult(lifecycle, "QuiesceAsync", root);
        Require(!premature.Completed && app.StopCalls == 0, "Quiesce skipped an actual unfinished drain.");
        app.StartRelease.TrySetResult(); await startup.WaitAsync(Bound); await app.DrainEntered.Task.WaitAsync(Bound);
        await ExpectAsync<TimeoutException>(() => drain.WaitAsync(TimeSpan.FromMilliseconds(20)));
        Require(app.DrainCalls == 1, "An observation timeout re-executed actual application drain.");
        app.DrainRelease.TrySetResult(); Require((await drain.WaitAsync(Bound)).Completed, "Original drain did not finish.");
        var quiesce = LifecycleResult(lifecycle, "QuiesceAsync", root); await app.StopEntered.Task.WaitAsync(Bound);
        Require(ReferenceEquals(quiesce, LifecycleResult(lifecycle, "QuiesceAsync", root)) && !ExitTask(lifecycle).IsCompleted && app.StopCalls == 1,
            "Stop duplicated or host exit preceded actual stop.");
        app.StopRelease.TrySetResult(); Require((await quiesce.WaitAsync(Bound)).Completed && !ExitTask(lifecycle).IsCompleted,
            "Host exited before its original terminal reply was written.");
        Expect<TargetInvocationException>(() => InvokeLifecycle(lifecycle, "TerminalReplyWritten", Guid.NewGuid()));
        InvokeLifecycle(lifecycle, "TerminalReplyWritten", root); await ExitTask(lifecycle).WaitAsync(Bound);

        var late = new LifecycleApplication(); late.StartRelease.TrySetResult();
        var lateLifecycle = CreateLifecycle(late, 100); await LifecycleTask(lateLifecycle, "StartApplicationAsync", CancellationToken.None);
        var lateRoot = Guid.NewGuid(); var lateDrain = await LifecycleResult(lateLifecycle, "BeginDrainAsync", lateRoot).WaitAsync(Bound);
        Require(!lateDrain.Completed && late.DrainCalls == 1 && !ExitTask(lateLifecycle).IsCompleted, "Host deadline forged a completed drain.");
        late.DrainRelease.TrySetResult();
        await Eventually(() => ((ServiceDrainResult)InvokeLifecycle(lateLifecycle, "Resolve", lateRoot)!).Completed);
        late.StopRelease.TrySetResult(); Require((await LifecycleResult(lateLifecycle, "QuiesceAsync", lateRoot)).Completed
            && late.DrainCalls == 1 && late.StopCalls == 1, "Late actual completion did not recover the same lifecycle root.");
        InvokeLifecycle(lateLifecycle, "TerminalReplyWritten", lateRoot);

        var failing = new LifecycleApplication { FailStop = true };
        failing.StartRelease.TrySetResult(); failing.DrainRelease.TrySetResult(); failing.StopRelease.TrySetResult();
        var failedLifecycle = CreateLifecycle(failing); await LifecycleTask(failedLifecycle, "StartApplicationAsync", CancellationToken.None);
        var failedRoot = Guid.NewGuid(); await LifecycleResult(failedLifecycle, "BeginDrainAsync", failedRoot);
        Require(!(await LifecycleResult(failedLifecycle, "QuiesceAsync", failedRoot)).Completed
            && !(await LifecycleResult(failedLifecycle, "QuiesceAsync", failedRoot)).Completed
            && failing.StopCalls == 1 && !ExitTask(failedLifecycle).IsCompleted, "Actual stop failure was retried or declared a safe host exit.");
        Console.WriteLine("Host lifecycle: actual startup/drain/stop sequencing, timeout recovery, terminal reply fence and retained stop failure passed.");
    }

    private static object CreateLifecycle(IServiceApplication application, int drainMilliseconds = 1000,
        ServiceKind kind = ServiceKind.Game)
    {
        var options = new ServiceHostConfiguration
        {
            Workspace = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", "public-host-" + Guid.NewGuid().ToString("N")),
            Kind = kind, DeploymentId = Guid.NewGuid(),
            ManagementAddress = "127.0.0.1", ManagementPort = 1, ManagementPrincipalId = Guid.NewGuid(),
            ManagementAuthenticationKeyFile = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "unused-test-key"),
            DrainTimeoutMilliseconds = drainMilliseconds, QuiesceTimeoutMilliseconds = 1000
        };
        Directory.CreateDirectory(Path.GetDirectoryName(options.StateFile)!);
        var context = new ServiceHostContext(options, new(kind, options.DeploymentId, Guid.NewGuid()),
            Hash, Environment.ProcessId, DateTimeOffset.UtcNow);
        var type = typeof(ServiceHostContext).Assembly.GetType("Impact.Service.Hosting.ServiceLifecycleCoordinator", throwOnError: true)!;
        return Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null, args: [context, application], culture: null)!;
    }
    private static object? InvokeLifecycle(object target, string method, params object[] arguments)
        => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);
    private static Task LifecycleTask(object target, string method, params object[] arguments)
        => (Task)InvokeLifecycle(target, method, arguments)!;
    private static Task<ServiceDrainResult> LifecycleResult(object target, string method, params object[] arguments)
        => (Task<ServiceDrainResult>)InvokeLifecycle(target, method, arguments)!;
    private static Task ExitTask(object target)
        => ((TaskCompletionSource)target.GetType().GetProperty("Exit", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!).Task;
    private sealed class LifecycleApplication : IServiceApplication
    {
        internal readonly TaskCompletionSource Started = Signal(), StartRelease = Signal(), DrainEntered = Signal(),
            DrainRelease = Signal(), StopEntered = Signal(), StopRelease = Signal();
        internal int CloseCalls, DrainCalls, StopCalls;
        internal bool FailStop;
        public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
        { Started.TrySetResult(); await StartRelease.Task; }
        public ServiceApplicationHealth ObserveHealth() => new(ServiceHealthState.Ready, "Test role has actual lifecycle state.", true,
            [], null, 0, new(0, 1, 0, 1, 0, 0), []);
        public void CloseAdmission() => Interlocked.Increment(ref CloseCalls);
        public async Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
        { Interlocked.Increment(ref DrainCalls); DrainEntered.TrySetResult(); await DrainRelease.Task; return new(true, 0, "Actual test drain completed."); }
        public async Task StopAsync(CancellationToken cancellationToken)
        { Interlocked.Increment(ref StopCalls); StopEntered.TrySetResult(); await StopRelease.Task; if (FailStop) throw new IOException("Actual test stop failed."); }
    }
}
