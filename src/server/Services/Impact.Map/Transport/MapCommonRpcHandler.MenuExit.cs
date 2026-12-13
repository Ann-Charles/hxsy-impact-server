using Impact.Server.Protocol;

namespace Impact.Map;

internal sealed partial class MapCommonRpcHandler
{
    private async Task<bool> HandleMenuExitAsync(Route route, ushort message, PacketReader reader)
    {
        var output = route.Connection!;
        if (message == SessionExitRequests.RequestMessage)
        {
            var request = SessionExitRequests.Parse(reader);
            if (request.Field8 != checked((uint)route.Binding.Owner.Key.CharacterId))
                throw new InvalidDataException("Native exit changed its exact Map character.");
            if (!request.IsCharacterMenuExit) return false;
            lock (route.Gate) if (route.PendingMenuExitAt is not null || route.MenuExitConfirmed) return true;
            var state = await runtime.ReadMenuExitStateAsync(route.Binding.Actor, CancellationToken.None).ConfigureAwait(false);
            if (state is null || !state.IsAlive || state.InCombat
                || !await runtime.SetMenuExitSittingAsync(route.Binding.Actor, true, output, CancellationToken.None).ConfigureAwait(false))
            { await output.SendAsync(SessionExitPackets.Cancellation(), CancellationToken.None).ConfigureAwait(false); return true; }
            lock (route.Gate) route.PendingMenuExitAt = state.Elapsed;
            await output.SendAsync(SessionExitPackets.Countdown(), CancellationToken.None).ConfigureAwait(false);
            StartMenuWatch(route); return true;
        }
        if (message == SessionExitRequests.CancelMessage)
        {
            reader.End(); await CancelMenuExitAsync(route).ConfigureAwait(false); return true;
        }
        var channelChange = SessionExitRequests.ParseConfirmation(reader);
        if (channelChange) return false;
        TimeSpan? started; lock (route.Gate) started = route.PendingMenuExitAt;
        if (started is null) return true;
        var current = await runtime.ReadMenuExitStateAsync(route.Binding.Actor, CancellationToken.None, requireSitting: true).ConfigureAwait(false);
        if (current is null || !current.IsAlive || current.InCombat || current.Elapsed - started.Value < TimeSpan.FromSeconds(10))
        { await CancelMenuExitAsync(route).ConfigureAwait(false); return true; }
        lock (route.Gate)
        {
            if (route.PendingMenuExitAt != started) return true;
            route.PendingMenuExitAt = null; route.MenuExitConfirmed = true;
        }
        // The confirmed native protocol has no Zone confirmation packet. Game
        // emits the original World transition after exact final retirement.
        output.EndInput(); await StopMenuWatchAsync(route).ConfigureAwait(false); return true;
    }
    private async Task CancelMenuExitAsync(Route route)
    {
        lock (route.Gate)
        {
            if (route.MenuExitConfirmed || route.PendingMenuExitAt is null) return;
            route.PendingMenuExitAt = null;
        }
        await runtime.SetMenuExitSittingAsync(route.Binding.Actor, false, route.Connection!, CancellationToken.None).ConfigureAwait(false);
        await route.Connection!.SendAsync(SessionExitPackets.Cancellation(), CancellationToken.None).ConfigureAwait(false);
    }
    private void StartMenuWatch(Route route)
    {
        lock (route.Gate)
        {
            if (route.MenuWatch is { IsCompleted: false }) return;
            route.MenuWatchStop?.Dispose(); route.MenuWatchStop = new();
            route.MenuWatch = WatchMenuExitAsync(route, route.MenuWatchStop.Token);
        }
    }
    private async Task WatchMenuExitAsync(Route route, CancellationToken cancellationToken)
    {
        await Task.Yield(); using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                lock (route.Gate) if (route.PendingMenuExitAt is null || route.MenuExitConfirmed) return;
                var state = await runtime.ReadMenuExitStateAsync(route.Binding.Actor, cancellationToken, requireSitting: true).ConfigureAwait(false);
                if (state is null || !state.IsAlive || state.InCombat)
                {
                    using var scope = route.Connection!.BeginPublicationScope(0);
                    await CancelMenuExitAsync(route).ConfigureAwait(false); return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (IOException error) when (route.Connection?.IsClosed == true)
        { Console.Error.WriteLine($"Map menu countdown output retired: {route.Binding.Actor}: {error.Message}"); }
    }
    private static async Task StopMenuWatchAsync(Route route)
    {
        Task? worker; CancellationTokenSource? stop;
        lock (route.Gate) { worker = route.MenuWatch; stop = route.MenuWatchStop; }
        if (stop is not null) await stop.CancelAsync().ConfigureAwait(false);
        if (worker is not null) await worker.ConfigureAwait(false);
    }
    private async Task ObserveMenuRetirementAsync(Route route)
    {
        try { await CloseRouteAsync(route, -1).ConfigureAwait(false); }
        catch (Exception error)
        { Console.Error.WriteLine($"Map exact menu retirement retained for recovery: {route.Binding.Actor}: {error.GetType().Name}."); }
    }
}
