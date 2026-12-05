using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Transport;
using Impact.Server.Protocol;

namespace Impact.Gateway;

public sealed partial class GatewayApplication
{
    private async Task RunMapZoneAsync(GatewayClientSession route)
    {
        using var firstDeadline = CancellationTokenSource.CreateLinkedTokenSource(route.InputStopped);
        firstDeadline.CancelAfter(TimeSpan.FromMinutes(3));
        var first = await route.Connection.ReceiveAsync(firstDeadline.Token).ConfigureAwait(false);
        if (first is null) return;
        route.ReceivedSequence = 1;
        route.BackendLinkGeneration = backend!.ConnectionGeneration;
        route.ZoneEntryRequestId = Guid.NewGuid();
        var admission = await WaitForEntryResponseAsync(route.Connection, route.InputStopped,
            options.RpcRequestTimeoutMilliseconds, () => InvokeZoneEntryAsync(route, new(route.Identity, 1, first))).ConfigureAwait(false);
        if (admission is null) return; // A certain new-entry refusal closes only this client below.
        InstallMapAdmission(route, admission);
        if (route.Connection.IsClosed) return; // Close resolves the admitted actor without opening a dead output route.
        route.MapOpened = true; // Unknown Open still owns this exact finalized entry.
        var opened = await InvokeMapAsync<MapRouteOpenRequest, MapRouteAccepted>(route, ServiceRpcOperation.MapRouteOpen,
            route.MapOpenRequestId, new(admission)).ConfigureAwait(false);
        if (!opened.Admitted || opened.Binding != admission.Binding || opened.AcceptedReceiveSequence != 1)
            throw new InvalidDataException("Map did not acknowledge the exact finalized Zone entry and authorization prefix.");
        while (!route.InputStopped.IsCancellationRequested)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(route.InputStopped);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            var payload = await route.Connection.ReceiveAsync(deadline.Token).ConfigureAwait(false);
            if (payload is null) break;
            var sequence = checked(++route.ReceivedSequence);
            var original = Guid.NewGuid(); route.OutstandingInputRequestId = original; route.OutstandingInputSequence = sequence;
            var accepted = await InvokeMapAsync<MapRouteInputRequest, MapRouteAccepted>(route, ServiceRpcOperation.MapRouteInput,
                original, new(admission.Binding, sequence, payload)).ConfigureAwait(false);
            if (!accepted.Admitted || accepted.Binding != admission.Binding || accepted.AcceptedReceiveSequence != sequence)
                throw new InvalidDataException("Map changed the original route or accepted Zone input prefix.");
            route.ConfirmInputPrefix(sequence); route.OutstandingInputRequestId = null;
        }
    }
    internal static async Task<T> WaitForEntryResponseAsync<T>(IGameConnection connection, CancellationToken inputStopped,
        int milliseconds, Func<Task<T>> acceptedWork)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(inputStopped);
        deadline.CancelAfter(milliseconds);
        using var stopped = deadline.Token.Register(() => connection.Abort(
            new IOException("Zone entry reply did not complete; the original accepted operation remains retained for recovery.")));
        try { return await acceptedWork().ConfigureAwait(false); }
        catch
        {
            // A client disconnect does not cancel, clear or re-issue the
            // original Game/Map obligation still being observed below.
            connection.Abort(new IOException("Zone entry failed; its original operation is retained until exact closure."));
            throw;
        }
    }
    private async Task<MapRouteAdmission?> InvokeZoneEntryAsync(GatewayClientSession route, GameZoneEntryRequest request)
    {
        while (true)
        {
            try
            {
                if (route.BackendLinkLost || !backend!.IsConnected || backend.ConnectionGeneration != route.BackendLinkGeneration)
                    throw new IOException("The original Game entry link retired; resolve this entry instead of authorizing another owner.");
                var original = route.ZoneEntryRequestId!.Value;
                var result = await backend.InvokeAsync<GameZoneEntryRequest, GameZoneEntryResolution>(ServiceRpcOperation.GameZoneEntry,
                    original, request).ConfigureAwait(false);
                result.Validate(RequireEntryGameIdentity(), route.Identity, original);
                if (result.Admission is not null) return result.Admission;
                if (result.RejectedBeforeExecution)
                {
                    AcceptRejectedEntry(route, original, result);
                    return null;
                }
                throw new InvalidDataException("Awaited Game entry returned neither its admission nor a certain negative receipt.");
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted)
            {
                route.ZoneEntryRequestId = null; route.Unresolved = 0; throw;
            }
            catch (ServiceRpcException error) when (error.MayHaveExecuted)
            {
                route.Unresolved = 1;
                if (!backend!.IsConnected || error.InnerException is not OperationCanceledException)
                {
                    if (!backend.IsConnected) RetireBackendLink(route);
                    throw new IOException("Zone entry is unresolved under its original Game and request identity.", error);
                }
                await Task.Delay(250).ConfigureAwait(false);
            }
        }
    }
    private void InstallMapAdmission(GatewayClientSession route, MapRouteAdmission admission)
    {
        var binding = admission.Binding;
        if (binding.Connection != route.Identity || binding.Owner.Authority != backend!.TargetIdentity
            || binding.Map != map!.TargetIdentity || binding.Actor.Scene.Authority != binding.Map
            || admission.AcceptedReceiveSequence != 1)
            throw new InvalidDataException("Game authorization changed the real owner, client generation or selected Map runtime.");
        binding.RequireCompletion(admission.Completion, true);
        route.MapLinkGeneration = map.ConnectionGeneration;
        route.MapAdmission = admission; route.ConfirmInputPrefix(1); route.Unresolved = 0;
    }
    private async Task ResolveZoneEntryAsync(GatewayClientSession route)
    {
        var original = route.ZoneEntryRequestId!.Value;
        while (true)
        {
            route.Unresolved = 1;
            try
            {
                var result = await backend!.InvokeAsync<GameZoneEntryResolveRequest, GameZoneEntryResolution>(
                    ServiceRpcOperation.GameZoneEntryResolve, Guid.NewGuid(), new(route.Identity, original)).ConfigureAwait(false);
                result.Validate(RequireEntryGameIdentity(), route.Identity, original);
                if (result.Admission is not null) { InstallMapAdmission(route, result.Admission); return; }
                if (result.RejectedBeforeExecution && result.UnresolvedOperations == 0)
                {
                    AcceptRejectedEntry(route, original, result); return;
                }
            }
            catch (Exception error) when (IsRecoverableMapObservation(error)) { }
            await Task.Delay(500).ConfigureAwait(false);
        }
    }
    private void AcceptRejectedEntry(GatewayClientSession route, Guid original, GameZoneEntryResolution result)
    {
        result.Validate(RequireEntryGameIdentity(), route.Identity, original);
        if (!result.RejectedBeforeExecution || result.Admission is not null || result.UnresolvedOperations != 0)
            throw new InvalidDataException("The original entry has no certain negative result.");
        if (result.EarlyRejection is { } early)
        {
            if (early.MapReservationRejection is { } reservation && reservation.Map != map?.TargetIdentity)
                throw new InvalidDataException("Entry refusal changed its actual original Map.");
            Console.Error.WriteLine($"Gateway entry refused before admission: connection={route.Identity.ConnectionId}; root={original:N}; reason={early.Reason}.");
        }
        else if (result.RejectedOwnerRelease is { } release) RequireRejectedEntry(route, original, release);
        else throw new InvalidDataException("A consumed entry cannot be canceled without its actual negative evidence.");
        route.ZoneEntryRequestId = null; route.Unresolved = 0;
    }
    private ServiceInstanceIdentity RequireEntryGameIdentity() => backend?.TargetIdentity
        ?? throw new InvalidDataException("Zone entry requires its actual authenticated Game identity.");
    private void RequireRejectedEntry(GatewayClientSession route, Guid original, CommonRejectedOwnerRelease release)
    {
        var capture = release.Capture; var owner = capture.Owner;
        if (route.Identity.Gateway != host.Identity || owner.Authority != backend!.TargetIdentity
            || release.AssetWriterRelease.Owner != owner || release.AssetWriterRelease.Kind != CommonGameFenceEvidenceKind.ReleasedByArchive
            || release.AssetWriterRelease.Verifier.Kind != ServiceKind.Archive || capture.AdmittedPrefix <= 0
            || capture.CommonCompletedPrefix != capture.AdmittedPrefix || capture.ArchiveSavedPrefix != 0
            || capture.Operations.Count != capture.AdmittedPrefix || !capture.Operations.Any(value => value.Plan.Identity.OperationId == original))
            throw new InvalidDataException("Rejected entry lacks its original Game root and actual Archive writer release.");
        foreach (var value in capture.Operations)
            if (value.Plan.Identity.Owner != owner || value.Plan.Identity.Actor.Scene.Authority != map!.TargetIdentity
                || value.Progress.LastCertainPhase != CommonOperationPhase.Aborted || value.Decision is not { Decision: CommonDecisionKind.Abort } decision
                || decision.DurableCommit is not null || value.Applied.Count != 0 || value.Completion is not null
                || value.Aborted.Count != value.Plan.Participants.Count || value.Plan.Participants.Any(participant => !value.Aborted.Any(receipt =>
                    receipt.Identity == value.Plan.Identity && receipt.Participant == participant && receipt.DecisionId == decision.DecisionId)))
                throw new InvalidDataException("Unpublished entry still has an unknown or committed participant; retain its original route.");
    }
    private async Task<TResponse> InvokeMapAsync<TRequest, TResponse>(GatewayClientSession route,
        ServiceRpcOperation operation, Guid requestId, TRequest arguments)
    {
        while (true)
        {
            try
            {
                if (operation is ServiceRpcOperation.MapRouteOpen or ServiceRpcOperation.MapRouteInput
                    && (route.MapLinkLost || !map!.IsConnected || map.ConnectionGeneration != route.MapLinkGeneration))
                    throw new IOException("The original Map link retired; old input cannot move to another peer or incarnation.");
                var result = await map!.InvokeAsync<TRequest, TResponse>(operation, requestId, arguments).ConfigureAwait(false);
                route.Unresolved = 0; return result;
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted && operation == ServiceRpcOperation.MapRouteInput)
            {
                route.OutstandingInputRequestId = null; throw;
            }
            catch (Exception error) when (IsRecoverableMapObservation(error))
            {
                route.Unresolved = 1;
                if (operation is ServiceRpcOperation.MapRouteOpen or ServiceRpcOperation.MapRouteInput
                    && (error is not ServiceRpcException { MayHaveExecuted: true, InnerException: OperationCanceledException } || !map!.IsConnected))
                {
                    if (!map!.IsConnected) RetireMapLink(route);
                    throw new IOException("The exact Map input or Open result remains unresolved.", error);
                }
                // A previously consumed Close failure is not a business result;
                // a new query may observe the same immutable retirement receipt.
                if (operation == ServiceRpcOperation.MapRouteClose) requestId = Guid.NewGuid();
                await Task.Delay(500).ConfigureAwait(false);
            }
        }
    }
    private async Task ResolveMapInputAsync(GatewayClientSession route)
    {
        var binding = route.MapAdmission!.Binding; var original = route.OutstandingInputRequestId!.Value;
        while (true)
        {
            route.Unresolved = 1;
            try
            {
                var result = await map!.InvokeAsync<MapRouteResolveInputRequest, MapRouteInputResolution>(ServiceRpcOperation.MapRouteResolveInput,
                    Guid.NewGuid(), new(binding, route.OutstandingInputSequence, original)).ConfigureAwait(false);
                if (result.Binding != binding || result.ReceiveSequence != route.OutstandingInputSequence
                    || result.Accepted && result.RejectedBeforeExecution || result.AcceptedReceiveSequence < route.AcceptedReceiveSequence
                    || result.AcceptedReceiveSequence > route.ReceivedSequence)
                    throw new InvalidDataException("Map input resolution changed its route or original FIFO prefix.");
                // A retired route has a fixed final input prefix even when the
                // late request itself no longer has an active-route receipt.
                // Settle this observation without claiming that input executed;
                // CloseMapZoneAsync still requires the exact retirement proof.
                if (result.Accepted && result.AcceptedReceiveSequence >= route.OutstandingInputSequence || result.RejectedBeforeExecution
                    || result.Finalized && result.UnresolvedOperations == 0)
                {
                    route.ConfirmInputPrefix(result.AcceptedReceiveSequence); route.OutstandingInputRequestId = null; route.Unresolved = 0; return;
                }
            }
            catch (Exception error) when (IsRecoverableMapObservation(error)) { }
            await Task.Delay(500).ConfigureAwait(false);
        }
    }
    private async Task CloseMapZoneAsync(GatewayClientSession route)
    {
        if (route.ZoneEntryRequestId.HasValue && route.MapAdmission is null) await ResolveZoneEntryAsync(route).ConfigureAwait(false);
        if (route.MapAdmission is null) return;
        if (route.OutstandingInputRequestId.HasValue) await ResolveMapInputAsync(route).ConfigureAwait(false);
        var binding = route.MapAdmission.Binding;
        var result = await InvokeMapAsync<MapRouteCloseRequest, MapRouteClosed>(route, ServiceRpcOperation.MapRouteClose,
            route.CloseRequestId, new(binding, route.AcceptedReceiveSequence, route.Connection.IsClosed)).ConfigureAwait(false);
        if (result.Binding != binding || result.AcceptedReceiveSequence != route.AcceptedReceiveSequence || !result.Finalized
            || result.UnresolvedOperations != 0 || result.RetirementCompletion is null
            || result.RetirementCompletion.Finalize.Commit.Plan.Identity.OperationId == binding.EntryOperationId)
        { route.Unresolved = Math.Max(1, result.UnresolvedOperations); throw new InvalidDataException("Map and Game have not proved exact actor and owner retirement."); }
        binding.RequireCompletion(result.RetirementCompletion);
    }
    private void RetireMapLink(GatewayClientSession route)
    {
        route.MapLinkLost = true; route.Unresolved = 1;
        route.Connection.Abort(new IOException("The original Map transport retired; the route requires exact actor retirement recovery."));
    }
    private async ValueTask<JsonElement> HandleMapOutputAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (map?.TargetIdentity != context.Source || context.Target != host.Identity)
            throw new InvalidDataException("Only the original authenticated Map may publish Zone frames.");
        GatewayClientSession Resolve(MapRouteBinding binding)
        {
            if (binding.Map != context.Source || binding.Connection.Gateway != host.Identity
                || !routes.TryGetValue(binding.Connection.ConnectionId, out var route)
                || route.Identity != binding.Connection || route.MapAdmission?.Binding != binding)
                throw new InvalidDataException("Map publication targets a stale owner, actor incarnation or route generation.");
            return route;
        }
        switch (operation)
        {
            case ServiceRpcOperation.MapRouteOutput:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteOutputRequest>(arguments); var route = Resolve(value.Binding);
                if (value.Completion is not null) value.Binding.RequireCompletion(value.Completion);
                await route.WaitForInputPrefixAsync(value.RequiredInputPrefix, acceptedLifetime).ConfigureAwait(false);
                var fixedHash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();
                var result = await route.OutputAsync(new(value.Binding.Connection, value.SendSequence, value.PlaintextFrames, value.RequireWritten), fixedHash).ConfigureAwait(false);
                return ArchiveJson.ToElement(new MapRouteOutputResult(value.Binding, result.SendSequence, result.Admitted, result.Written));
            }
            case ServiceRpcOperation.MapRouteFlush:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteFlushRequest>(arguments); var route = Resolve(value.Binding);
                var result = await route.FlushAsync(new(value.Binding.Connection, value.LastSendSequence), acceptedLifetime).ConfigureAwait(false);
                return ArchiveJson.ToElement(new MapRouteFlushResult(value.Binding, result.LastSendSequence, result.Written));
            }
            case ServiceRpcOperation.MapRouteAbort:
            {
                var value = ArchiveJson.DeserializeValue<MapRouteAbortRequest>(arguments);
                Resolve(value.Binding).Connection.Abort(new IOException("Authenticated Map retired this exact actor route."));
                return ArchiveJson.ToElement(true);
            }
            default: throw new InvalidDataException("The Gateway rejects non-publication Map operations.");
        }
    }
    private static bool IsRecoverableMapObservation(Exception error)
        => error is ServiceRpcException or SocketException or IOException;
}
