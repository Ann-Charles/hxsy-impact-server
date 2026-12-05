using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map;

internal sealed partial class MapCommonRpcHandler
{
    private async ValueTask<JsonElement> HandleRouteAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        switch (operation)
        {
            case ServiceRpcOperation.MapRouteOpen:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteOpenRequest>(arguments); var binding = value.Admission.Binding;
                RequireGateway(context.Source, binding); binding.RequireCompletion(value.Admission.Completion, true);
                ValidateSeed(binding);
                if (retired.ContainsKey(binding)) throw new InvalidDataException("The exact Map route has already retired.");
                if (!routes.TryGetValue(binding, out var route))
                {
                    var connection = new MapGatewayConnection(binding, context, configuration.PublicationOutput); var candidate = new Route(binding, connection);
                    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); candidate.Session = started.Task;
                    route = routes.GetOrAdd(binding, candidate);
                    if (ReferenceEquals(route, candidate)) _ = OwnNativeSessionAsync(route, value.Admission.Completion, started);
                    else { started.TrySetResult(); await connection.DisposeAsync().ConfigureAwait(false); }
                }
                if (route.Connection is null) throw new InvalidDataException("This exact Map route already started retirement without a native connection.");
                runtime.BindGameBusiness(binding, SubmitGameBusinessAsync, transfer => SignalTransfer(binding, transfer));
                return ArchiveJson.ToElement(new MapRouteAccepted(binding, route.Connection.AcceptedInputPrefix));
            }
            case ServiceRpcOperation.MapRouteInput:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteInputRequest>(arguments); RequireGateway(context.Source, value.Binding);
                var route = FindRoute(value.Binding); var connection = route.Connection ?? throw new InvalidDataException("Map native route was never opened.");
                try { connection.Accept(value.ReceiveSequence, value.Plaintext); }
                catch { RecordInput(route, requestId, value.ReceiveSequence, false); throw; }
                RecordInput(route, requestId, value.ReceiveSequence, true);
                return ArchiveJson.ToElement(new MapRouteAccepted(value.Binding, connection.AcceptedInputPrefix));
            }
            case ServiceRpcOperation.MapRouteResolveInput:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteResolveInputRequest>(arguments); RequireGateway(context.Source, value.Binding);
                if (value.ReceiveSequence <= 1 || value.OriginalInputRequestId == Guid.Empty || value.OriginalInputRequestId == requestId)
                    throw new InvalidDataException("Map input observation requires its original request and exact positive sequence.");
                await context.WaitForRequestAsync(value.OriginalInputRequestId, ServiceRpcOperation.MapRouteInput, acceptedLifetime).ConfigureAwait(false);
                if (retired.TryGetValue(value.Binding, out var completed))
                    return ArchiveJson.ToElement(new MapRouteInputResolution(value.Binding, value.ReceiveSequence, false, false,
                        completed.AcceptedReceiveSequence, true, 0));
                var route = FindRoute(value.Binding);
                lock (route.Gate)
                {
                    var known = route.Inputs.TryGetValue(value.OriginalInputRequestId, out var receipt);
                    if (known && receipt.Sequence != value.ReceiveSequence) throw new InvalidDataException("Map input observation changed its original sequence.");
                    var prefix = route.Connection?.AcceptedInputPrefix ?? 1;
                    return ArchiveJson.ToElement(new MapRouteInputResolution(value.Binding, value.ReceiveSequence,
                        known && receipt.Accepted && prefix >= value.ReceiveSequence, known && !receipt.Accepted, prefix, false, known ? 0 : 1));
                }
            }
            case ServiceRpcOperation.MapRouteClose:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteCloseRequest>(arguments);
                var fromGame = context.Source == originalGame;
                if (!fromGame) RequireGateway(context.Source, value.Binding);
                if (value.LastReceiveSequence < 1 && !(fromGame && value.LastReceiveSequence == -1))
                    throw new InvalidDataException("Only real Game may ask Map drain to capture its own exact input prefix.");
                if (retired.TryGetValue(value.Binding, out var previous))
                {
                    if (value.LastReceiveSequence != -1 && value.LastReceiveSequence != previous.AcceptedReceiveSequence)
                        throw new InvalidDataException("Retired Map route changed its exact accepted prefix.");
                    return ArchiveJson.ToElement(previous);
                }
                return ArchiveJson.ToElement(await CloseBoundRouteAsync(value).ConfigureAwait(false));
            }
            default: throw new InvalidDataException("Gateway cannot call Map asset, participant or database operations.");
        }
    }
    private void ValidateSeed(MapRouteBinding binding)
    {
        if (binding.Map != host.Identity || binding.Owner.Authority != originalGame
            || !reservations.TryGetValue(binding.EntryOperationId, out var admission)
            || admission.Actor != binding.Actor || admission.Owner != binding.Owner
            || runtime.GetActorSeed(binding.Actor).Connection != binding.Connection)
            throw new InvalidDataException("Map binding differs from its actual prepared owner, actor or original connection.");
    }
    private static void RequireGateway(ServiceInstanceIdentity source, MapRouteBinding binding)
    {
        source.RequireKind(ServiceKind.Gateway); binding.Connection.Validate();
        if (binding.Connection.Gateway != source) throw new InvalidDataException("Gateway does not own the exact native connection generation.");
    }
    private Route FindRoute(MapRouteBinding binding) => routes.TryGetValue(binding, out var route)
        ? route : throw new InvalidDataException("The original Map route is unknown.");
    private Task<MapRouteClosed> CloseBoundRouteAsync(MapRouteCloseRequest value)
    {
        // Retirement confirmation can remove the live actor while this exact
        // route still awaits its original Game result. Its retained close is
        // the authority then; a fresh live-seed lookup would reject the replay.
        if (!routes.TryGetValue(value.Binding, out var route))
        {
            try { ValidateSeed(value.Binding); }
            catch (InvalidDataException)
            {
                // A final close may publish its proof between the caller's
                // first cache lookup and removal of the route/live actor.
                if (routes.TryGetValue(value.Binding, out route)) return CloseRetained(route);
                if (retired.TryGetValue(value.Binding, out var complete))
                {
                    if (value.LastReceiveSequence != -1 && value.LastReceiveSequence != complete.AcceptedReceiveSequence)
                        throw new InvalidDataException("Retired Map route changed its exact accepted prefix.");
                    return Task.FromResult(complete);
                }
                throw;
            }
            route = routes.GetOrAdd(value.Binding, binding => new(binding, null));
        }
        return CloseRetained(route);

        Task<MapRouteClosed> CloseRetained(Route retainedRoute)
        {
            if (value.PeerClosed) retainedRoute.Connection?.RetirePresentation();
            return CloseRouteAsync(retainedRoute, value.LastReceiveSequence);
        }
    }
    private static void RecordInput(Route route, Guid request, long sequence, bool accepted)
    {
        lock (route.Gate)
        {
            if (route.Inputs.ContainsKey(request)) return;
            while (route.InputOrder.Count >= 64) route.Inputs.Remove(route.InputOrder.Dequeue());
            route.Inputs[request] = (sequence, accepted); route.InputOrder.Enqueue(request);
        }
    }
    private async Task RunNativeSessionAsync(Route route, CommonCompletionProof entryProof)
    {
        await Task.Yield(); var connection = route.Connection!; connection.EnableReceiveQueue();
        var gameplay = new ConnectionGameplayDispatch(error => connection.Abort(error));
        try
        {
            using (connection.BeginPublicationScope(1, entryProof))
                await connection.SendAsync(ZonePackets.AuthenticationReady(), CancellationToken.None).ConfigureAwait(false);
        }
        catch (MapPresentationUnavailableException) when (connection.IsClosed)
        { /* Continue the exact accepted input FIFO after initial output loss. */ }
        try
        {
            while (true)
            {
                var plaintext = await connection.ReceiveAsync(CancellationToken.None).ConfigureAwait(false); if (plaintext is null) break;
                var prefix = connection.DeliveredInputPrefix;
                var message = new PacketReader(plaintext).U16();
                if (SessionExitRequests.IsLifecycleMessage(message) || !runtime.CanPipelineNativeInput(route.Binding.Actor))
                {
                    // Initial construction and lifecycle own a whole-route
                    // barrier. Unknown business never disappears on a timeout.
                    await gameplay.DrainAsync(timeoutMilliseconds: null).ConfigureAwait(false);
                    await ProcessAsync(plaintext, prefix).ConfigureAwait(false);
                }
                else if (!gameplay.TrySubmit(checked(plaintext.LongLength + 4096), () =>
                    runtime.ScheduleNativeInputAsync(route.Binding, prefix, plaintext, () => ProcessAsync(plaintext, prefix))))
                    break;
            }
        }
        catch (Exception error)
        {
            // Close the actual presentation before joining admitted work: a
            // common result may itself be waiting for this lost output. Its
            // original business root still has to settle below and in retirement.
            connection.Abort(error);
            throw;
        }
        finally { await gameplay.DrainAsync(close: true, timeoutMilliseconds: null).ConfigureAwait(false); }
        if (!connection.IsClosed)
            try { await connection.FlushAsync().ConfigureAwait(false); }
            catch (MapPresentationUnavailableException) when (connection.IsClosed)
            { /* Presentation failed after the original input FIFO actually settled. */ }

        async Task ProcessAsync(byte[] plaintext, long prefix)
        {
            // The worker has its own ExecutionContext. Bind this immutable
            // receive prefix here, never read the pump's advancing cursor.
            using var scope = connection.BeginPublicationScope(prefix);
            try
            {
                var message = new PacketReader(plaintext).U16();
                if (route.MenuExitConfirmed || route.Transfer is not null || runtime.HasCompletedTransfer(route.Binding.Actor))
                {
                    LogUnmigrated(route, message, "accepted after native menu confirmation; no business mutation");
                    return;
                }
                if (SessionExitRequests.IsLifecycleMessage(message))
                {
                    if (!await HandleMenuExitAsync(route, message, new PacketReader(plaintext.AsSpan(2).ToArray())).ConfigureAwait(false))
                        LogUnmigrated(route, message, "lifecycle mode is not migrated");
                    return;
                }
                var handled = await runtime.HandleNativeInputAsync(route.Binding.Actor, plaintext, connection, CancellationToken.None).ConfigureAwait(false);
                if (!handled) handled = await runtime.ForwardGameBusinessAsync(route.Binding, prefix, plaintext).ConfigureAwait(false);
                if (!handled)
                {
                    var operation = SharedWindowCommandPackets.TryGetOperation(plaintext, out var inner)
                        ? $"; innerOperation={inner}" : string.Empty;
                    LogUnmigrated(route, message, $"business handler is not migrated; no success was published; inputPrefix={prefix}{operation}");
                }
            }
            catch (MapPresentationUnavailableException) when (connection.IsClosed)
            { /* Original accepted FIFO keeps its real business outcomes after presentation loss. */ }
            catch (Exception error)
            {
                Console.Error.WriteLine($"Map native input failed: character={route.Binding.Owner.Key.CharacterId}; "
                    + $"routeGeneration={route.Binding.RouteGeneration}; message={new PacketReader(plaintext).U16()}; "
                    + $"inputPrefix={prefix}; error={error}");
                throw;
            }
        }
    }
    private async Task OwnNativeSessionAsync(Route route, CommonCompletionProof proof, TaskCompletionSource completion)
    {
        try
        {
            await RunNativeSessionAsync(route, proof).ConfigureAwait(false); completion.TrySetResult();
            if (route.MenuExitConfirmed || route.Transfer is not null) _ = ObserveMenuRetirementAsync(route);
        }
        catch (Exception error)
        {
            route.Connection?.Abort(error);
            completion.TrySetException(error);
            Console.Error.WriteLine($"Map native session ended with failure: character={route.Binding.Owner.Key.CharacterId}; "
                + $"routeGeneration={route.Binding.RouteGeneration}; error={error.GetType().Name}: {error.Message}");
        }
    }
    private static void LogUnmigrated(Route route, ushort message, string reason)
    {
        var first = false;
        lock (route.Gate)
        {
            if (route.UnmigratedMessages.TryGetValue(message, out var count))
            { if (count != long.MaxValue) route.UnmigratedMessages[message] = count + 1; }
            else if (route.UnmigratedMessages.Count < 256)
            { route.UnmigratedMessages[message] = 1; first = true; }
            else if (route.UnmigratedOverflow != long.MaxValue) route.UnmigratedOverflow++;
        }
        if (first) Console.Error.WriteLine($"Map native unsupported: character={route.Binding.Owner.Key.CharacterId}, routeGeneration={route.Binding.RouteGeneration}, message={message}: {reason}.");
    }
    private Task<MapRouteClosed> CloseRouteAsync(Route route, long requestedPrefix)
    {
        lock (route.Gate)
        {
            var actual = route.Connection?.AcceptedInputPrefix ?? 1;
            if (requestedPrefix != -1 && requestedPrefix != actual) throw new InvalidDataException("Map Close changed its actual accepted input prefix.");
            route.Connection?.EndInput(actual);
            return route.Closing ??= CloseRouteCoreAsync(route, actual);
        }
    }
    private async Task<MapRouteClosed> CloseRouteCoreAsync(Route route, long acceptedPrefix)
    {
        await Task.Yield(); await AwaitSettledNativeSessionAsync(route).ConfigureAwait(false);
        await StopMenuWatchAsync(route).ConfigureAwait(false);
        long outputSequence = 0;
        if (route.Connection is not null)
        {
            await runtime.StopObserverAsync(route.Binding.Actor, CancellationToken.None).ConfigureAwait(false);
            var eventPrefix = await runtime.BeginActorRetirementAsync(route.Binding.Actor, CancellationToken.None).ConfigureAwait(false);
            await DrainOwnerNaturalAsync(route.Binding.Owner, route.Binding.Actor.Scene, eventPrefix).ConfigureAwait(false);
            if (!route.Connection.IsClosed)
                try { await route.Connection.FlushAsync().ConfigureAwait(false); }
                catch (MapPresentationUnavailableException) when (route.Connection.IsClosed)
                { /* Presentation loss cannot roll back the settled business FIFO or prevent final saving. */ }
            outputSequence = route.Connection.OutputSequence;
        }
        // Unknown/no Open is validated by the exact Game before any local
        // detach. Its Capture callback then performs the original retirement.
        var retiredResult = await CallGameAsync<GameMapRetireRequest, GameMapRetireResult>(ServiceRpcOperation.CommonRetire,
            new(route.Binding, acceptedPrefix, outputSequence), Stage(route.Binding.EntryOperationId, "route-close")).ConfigureAwait(false);
        if (!retiredResult.Retired || retiredResult.Retirement.Identity.Owner != route.Binding.Owner
            || retiredResult.Retirement.Identity.Actor != route.Binding.Actor || retiredResult.Retirement.Identity.RouteGeneration != route.Binding.RouteGeneration)
            throw new InvalidDataException("Game has not finalized the exact original asset owner and Map actor retirement.");
        route.Binding.RequireCompletion(retiredResult.Completion);
        var completed = new MapRouteClosed(route.Binding, acceptedPrefix, true, 0, retiredResult.Completion);
        retired[route.Binding] = completed; retirementOrder.Enqueue(route.Binding);
        while (retired.Count > configuration.MaximumActors * 8 && retirementOrder.TryDequeue(out var oldest)) retired.TryRemove(oldest, out _);
        if (route.Connection is not null) await route.Connection.DisposeAsync().ConfigureAwait(false);
        route.MenuWatchStop?.Dispose();
        routes.TryRemove(route.Binding, out _); reservations.TryRemove(route.Binding.EntryOperationId, out _);
        return completed;
    }

    private static async Task AwaitSettledNativeSessionAsync(Route route)
    {
        try { await route.Session.ConfigureAwait(false); }
        catch (Exception) when (route.Session.IsFaulted && route.Connection is { IsClosed: true })
        {
            // The session has really ended and its presentation is closed.
            // An input failure is not a permanent retirement veto. Keep the
            // original session fault for diagnostics, then run the existing
            // actor/common-root fences and final Archive commitment unchanged.
        }
    }
}
