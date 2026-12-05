using System.Reflection;
using System.Text.Json;
using Impact.Map;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task HostStartupCancellation()
    {
        await VerifyPendingMapConfiguration(observerTimesOut: true);
        await VerifyPendingMapConfiguration(observerTimesOut: false);
        var active = new SettledStartupApplication(); var lifecycle = CreateLifecycle(active);
        await LifecycleTask(lifecycle, "StartApplicationAsync", CancellationToken.None).WaitAsync(Bound);
        var root = Guid.NewGuid(); var drain = LifecycleResult(lifecycle, "BeginDrainAsync", root);
        await active.DrainEntered.Task.WaitAsync(Bound);
        Require(!active.Startup.IsCancellationRequested && !drain.IsCompleted,
            "Normal Active drain cancelled the settled startup token or skipped actual business drain.");
        active.DrainRelease.TrySetResult(); Require((await drain.WaitAsync(Bound)).Completed, "Active role failed its real drain.");
        Require((await LifecycleResult(lifecycle, "QuiesceAsync", root).WaitAsync(Bound)).Completed && active.StopCalls == 1,
            "Active role skipped its real stop.");
        InvokeLifecycle(lifecycle, "TerminalReplyWritten", root);
        Console.WriteLine("PASS startup cancellation: real Map configuration wait, host observer timeout/normal down, exact startup settlement, Map cleanup and Active token isolation.");
    }

    private static async Task VerifyPendingMapConfiguration(bool observerTimesOut)
    {
        var configurationRead = Signal(); var attempts = 0;
        var rpc = await CreateRpc(new RpcHandler((_, operation, _, _) =>
        {
            Require(operation == ServiceRpcOperation.GameConfigurationRead, "Map startup sent a non-configuration business operation.");
            Interlocked.Increment(ref attempts); configurationRead.TrySetResult();
            return Task.FromException<JsonElement>(new InvalidDataException("Game configuration owner has not become ready."));
        }), serverKind: ServiceKind.Game, clientKind: ServiceKind.Map);
        var app = new PartialMapConfigurationApplication(rpc.Client);
        var lifecycle = CreateLifecycle(app, kind: ServiceKind.Map);
        using var observer = new CancellationTokenSource();
        Task? startup = null;
        try
        {
            startup = LifecycleTask(lifecycle, "StartApplicationAsync", observer.Token);
            await configurationRead.Task.WaitAsync(Bound);
            if (observerTimesOut) { observer.CancelAfter(20); await startup.WaitAsync(Bound); }
            var root = Guid.NewGuid(); var drain = LifecycleResult(lifecycle, "BeginDrainAsync", root);
            await app.ConfigurationSettled.Task.WaitAsync(Bound);
            Require(app.ConfigurationWait is { IsCanceled: true } && !drain.IsCompleted && app.DrainCalls == 0,
                "Cancellation did not settle the real Map wait, or the host skipped unfinished startup cleanup.");
            var originalStartup = (Task)lifecycle.GetType().GetField("starting", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lifecycle)!;
            Require(!originalStartup.IsCompleted, "The host fabricated startup completion before its original cleanup settled.");
            app.StartupCleanupRelease.TrySetResult();
            await startup.WaitAsync(Bound);
            Require((await drain.WaitAsync(Bound)).Completed && originalStartup.IsCanceled && app.DrainCalls == 1,
                "The original cancelled startup did not settle before actual Map drain.");
            var health = (ServiceHealthSnapshot)InvokeLifecycle(lifecycle, "GetHealth")!;
            Require(health.State == ServiceHealthState.Draining && !health.AdmitsNewWork,
                "A real completed partial-start drain retained stale startup failure or reopened admission.");
            Require((await LifecycleResult(lifecycle, "QuiesceAsync", root).WaitAsync(Bound)).Completed
                && app.StopCalls == 1 && rpc.Client.ResourcesRetired && !ExitTask(lifecycle).IsCompleted,
                "Partial Map resources were not actually retired before the terminal reply fence.");
            InvokeLifecycle(lifecycle, "TerminalReplyWritten", root); await ExitTask(lifecycle).WaitAsync(Bound);
            Require(attempts > 0, "The original never-ready Game dependency was not observed.");
        }
        finally
        {
            observer.Cancel(); app.StartupCleanupRelease.TrySetResult();
            if (startup is not null) await startup.WaitAsync(Bound);
            await QuietDispose(rpc.Client); await QuietDispose(rpc.Server);
        }
    }

    // Exercise Map's real initial configuration retry and real Drain/Stop
    // without opening a gameplay gateway or creating account/actor data.
    private sealed class PartialMapConfigurationApplication(ServiceRpcClient game) : IServiceApplication
    {
        internal readonly TaskCompletionSource ConfigurationSettled = Signal(), StartupCleanupRelease = Signal();
        internal Task? ConfigurationWait;
        internal int DrainCalls, StopCalls;
        private IServiceApplication? map;
        public async Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
        {
            map = new MapApplicationFactory().Create(context);
            var type = map.GetType();
            type.GetField("game", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(map, game);
            ConfigurationWait = (Task)type.GetMethod("InitializeManagementConfigurationAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(map, [cancellationToken])!;
            try { await ConfigurationWait.ConfigureAwait(false); }
            finally { ConfigurationSettled.TrySetResult(); await StartupCleanupRelease.Task.ConfigureAwait(false); }
        }
        public ServiceApplicationHealth ObserveHealth() => map?.ObserveHealth()
            ?? new(ServiceHealthState.Alive, "Partial Map has no gameplay admission.", false, [], null, 0, new(0, 1, 0, 1, 0, 0), []);
        public void CloseAdmission() => map?.CloseAdmission();
        public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
        { Interlocked.Increment(ref DrainCalls); return map!.DrainAsync(context, cancellationToken); }
        public Task StopAsync(CancellationToken cancellationToken)
        { Interlocked.Increment(ref StopCalls); return map!.StopAsync(cancellationToken); }
    }

    private sealed class SettledStartupApplication : IServiceApplication
    {
        internal CancellationToken Startup;
        internal readonly TaskCompletionSource DrainEntered = Signal(), DrainRelease = Signal();
        internal int StopCalls;
        public Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
        { Startup = cancellationToken; return Task.CompletedTask; }
        public ServiceApplicationHealth ObserveHealth() => new(ServiceHealthState.Ready, "Settled application owns its real business lifetime.", true,
            [], null, 0, new(0, 1, 0, 1, 0, 0), []);
        public void CloseAdmission() { }
        public async Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
        { DrainEntered.TrySetResult(); await DrainRelease.Task; return new(true, 0, "The original admitted work actually drained."); }
        public Task StopAsync(CancellationToken cancellationToken) { Interlocked.Increment(ref StopCalls); return Task.CompletedTask; }
    }
}
