using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Map;

internal sealed partial class MapCommonRpcHandler : IServiceRpcHandler
{
    private readonly ServiceHostContext host;
    private readonly MapRuntime runtime;
    private readonly ServiceRpcClient game;
    private readonly ServiceInstanceIdentity originalGame;
    private readonly MapConfiguration configuration;
    private readonly MapCommonParticipantAdapter participant;
    private readonly ConcurrentDictionary<Guid, MapActorAdmission> reservations = new();
    private readonly ConcurrentDictionary<MapRouteBinding, Route> routes = new();
    private readonly ConcurrentDictionary<MapRouteBinding, MapRouteClosed> retired = new();
    private readonly ConcurrentQueue<MapRouteBinding> retirementOrder = new();
    private sealed class RetirementConfirmation(string hash)
    {
        internal readonly object Gate = new();
        internal string Hash { get; } = hash;
        internal bool Completed;
    }
    private readonly ConcurrentDictionary<CommonRetirementIdentity, RetirementConfirmation> retirementConfirmations = new();
    private readonly ConcurrentQueue<CommonRetirementIdentity> confirmationOrder = new();
    private readonly CancellationTokenSource workerLifetime = new();
    private readonly Task naturalDiscovery;
    private int closed;
    private sealed class Route(MapRouteBinding binding, MapGatewayConnection? connection)
    {
        internal readonly object Gate = new();
        internal MapRouteBinding Binding { get; } = binding;
        internal MapGatewayConnection? Connection = connection;
        internal Task Session = Task.CompletedTask;
        internal Task<MapRouteClosed>? Closing;
        internal TimeSpan? PendingMenuExitAt;
        internal bool MenuExitConfirmed;
        internal MapGameTransferIntent? Transfer;
        internal CancellationTokenSource? MenuWatchStop;
        internal Task? MenuWatch;
        internal readonly Dictionary<Guid, (long Sequence, bool Accepted)> Inputs = new();
        internal readonly Queue<Guid> InputOrder = new();
        internal readonly Dictionary<ushort, long> UnmigratedMessages = new();
        internal long UnmigratedOverflow;
    }
    internal MapCommonRpcHandler(ServiceHostContext host, MapRuntime runtime, ServiceRpcClient game, MapConfiguration configuration)
    {
        this.host = host; this.runtime = runtime; this.game = game; this.configuration = configuration;
        originalGame = game.TargetIdentity ?? throw new InvalidDataException("Map requires its actual authenticated Game instance before handler installation.");
        participant = new(host.Identity, runtime); naturalDiscovery = DiscoverNaturalEventsAsync();
    }
    internal int Count => routes.Count;
    internal int Unresolved => participant.Unresolved + routes.Values.Count(route => route.Session.IsFaulted
        || route.Closing is { IsCompletedSuccessfully: false }) + naturalOwners.Values.Count(owner => owner.Failure is not null)
        + (naturalDiscovery.IsFaulted ? 1 : 0);
    internal void CloseAdmission() => Interlocked.Exchange(ref closed, 1);
    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (context.Target != host.Identity) throw new InvalidDataException("Map request changed its real target runtime.");
        if (context.Source.Kind == ServiceKind.Gateway || operation == ServiceRpcOperation.MapRouteClose)
            return await HandleRouteAsync(context, operation, requestId, arguments, acceptedLifetime).ConfigureAwait(false);
        if (context.Source != originalGame) throw new InvalidDataException("Only original authenticated Game may control Map participants.");
        object? response;
        switch (operation)
        {
            case ServiceRpcOperation.MapManagement:
                return ArchiveJson.ToElement(await runtime.ManageAsync(ArchiveJson.DeserializeValue<ServiceManagementRequest>(arguments)).ConfigureAwait(false));
            case ServiceRpcOperation.MapBusinessPresence:
                response = runtime.CaptureBusinessPresence(); break;
            case ServiceRpcOperation.MapBusinessPublication:
            {
                var publication = ArchiveJson.DeserializeValue<MapBusinessPublicationRequest>(arguments);
                if (publication.MessageId != requestId) throw new InvalidDataException("Publication changed its original transport root.");
                response = runtime.EnqueueBusinessPublication(publication); break;
            }
            case ServiceRpcOperation.MapActorReserve:
            {
                var value = ArchiveJson.DeserializeValue<MapReserveActorRequest>(arguments);
                if (value.Seed.Owner.Authority != context.Source) throw new InvalidDataException("Actor seed changed its real Game owner.");
                var result = runtime.ReserveActorForEntry(value.OperationId, value.Seed);
                if (result.Rejection is not null) { response = result; break; }
                var actual = result.Admission!;
                if (reservations.TryGetValue(value.OperationId, out var previous) && previous != actual)
                    throw new InvalidDataException("Actor reservation replay changed incarnation.");
                reservations[value.OperationId] = actual; response = result; break;
            }
            case ServiceRpcOperation.CommonPrepare:
                response = participant.TryPrepare(context.Source, ArchiveJson.DeserializeValue<MapCommonPrepareRequest>(arguments)); break;
            case ServiceRpcOperation.MapGameLocalCompletion:
                await participant.CompleteGameLocalAsync(context.Source,
                    ArchiveJson.DeserializeValue<MapGameLocalCompletionRequest>(arguments)).ConfigureAwait(false);
                response = true; break;
            case ServiceRpcOperation.CommonDecision:
            {
                var value = ArchiveJson.DeserializeValue<MapCommonDecisionRequest>(arguments);
                var decided = participant.Decide(context.Source, value);
                if (decided.Aborted is not null) reservations.TryRemove(value.Decision.Plan.Identity.OperationId, out _);
                response = decided; break;
            }
            case ServiceRpcOperation.CommonFinalize:
                response = participant.Finalize(context.Source, ArchiveJson.DeserializeValue<MapCommonFinalizeRequest>(arguments)); break;
            case ServiceRpcOperation.CommonConfirmCompletion:
                response = participant.Confirm(context.Source, ArchiveJson.DeserializeValue<MapCommonConfirmRequest>(arguments)); break;
            case ServiceRpcOperation.CommonRelease:
            {
                var value = ArchiveJson.DeserializeValue<MapCommonReleaseRequest>(arguments); await participant.ReleaseAsync(context.Source, value).ConfigureAwait(false);
                response = true; break;
            }
            case ServiceRpcOperation.CommonResolve:
                response = participant.Resolve(context.Source, ArchiveJson.DeserializeValue<MapCommonResolveRequest>(arguments)); break;
            case ServiceRpcOperation.MapRetirementCapture:
                response = await CaptureRetirementAsync(context.Source, ArchiveJson.DeserializeValue<MapRetirementCaptureRequest>(arguments)).ConfigureAwait(false); break;
            case ServiceRpcOperation.CommonConfirmSavedPrefix:
                participant.ConfirmSavedPrefix(context.Source, ArchiveJson.DeserializeValue<CommonSavedPrefixReceipt>(arguments)); response = true; break;
            case ServiceRpcOperation.CommonRejectedOwnerRelease:
                participant.ForgetRejectedOwner(context.Source, ArchiveJson.DeserializeValue<CommonRejectedOwnerRelease>(arguments)); response = true; break;
            case ServiceRpcOperation.MapRetirementConfirm:
            {
                var value = ArchiveJson.DeserializeValue<MapRetirementConfirmRequest>(arguments);
                if (value.Identity != value.Retirement.Identity || value.Identity.Owner.Authority != context.Source
                    || value.Identity.Actor.Scene.Authority != host.Identity || value.Retirement.Phase != CommonRetirementPhase.FinalSaved
                    || value.Retirement.SceneFence?.Actor != value.Identity.Actor || value.Retirement.GameFence?.Owner != value.Identity.Owner)
                    throw new InvalidDataException("Retirement cleanup requires original actor/owner fences and exact final Archive commitment.");
                var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(arguments))).ToLowerInvariant();
                var confirmation = retirementConfirmations.GetOrAdd(value.Identity, _ => new(hash));
                lock (confirmation.Gate)
                {
                    if (confirmation.Hash != hash) throw new InvalidDataException("Original retirement confirmation changed its fixed final proof.");
                    if (!confirmation.Completed)
                    {
                        participant.ForgetRetiredOwner(context.Source, value.Retirement);
                        runtime.ConfirmRetirement(value.Identity.Actor);
                        confirmation.Completed = true; confirmationOrder.Enqueue(value.Identity);
                        ForgetNaturalOwner(value.Identity.Owner, value.Identity.Actor.Scene);
                    }
                }
                while (retirementConfirmations.Count > configuration.MaximumActors * 8 && confirmationOrder.TryDequeue(out var oldest))
                    retirementConfirmations.TryRemove(oldest, out _);
                response = true; break;
            }
            default: throw new InvalidDataException("Map rejects operations outside its closed participant and route responsibilities.");
        }
        return ArchiveJson.ToElement(response);
    }
    private async Task<MapRetirementCaptureResult> CaptureRetirementAsync(ServiceInstanceIdentity source, MapRetirementCaptureRequest request)
    {
        if (request.Identity.Owner.Authority != source || request.Identity.Actor.Scene.Authority != host.Identity)
            throw new InvalidDataException("Map capture must preserve its actual owner and retired actor.");
        var route = routes.Values.SingleOrDefault(value => value.Binding.Owner == request.Identity.Owner
            && value.Binding.Actor == request.Identity.Actor && value.Binding.RouteGeneration == request.Identity.RouteGeneration);
        if (route is null) throw new InvalidDataException("The exact retirement route has not been retained.");
        if (route.Connection is not null)
        {
            route.Connection.EndInput(request.LastAcceptedInput); await AwaitSettledNativeSessionAsync(route).ConfigureAwait(false);
        }
        await StopMenuWatchAsync(route).ConfigureAwait(false);
        await runtime.StopObserverAsync(request.Identity.Actor, CancellationToken.None).ConfigureAwait(false);
        var naturalPrefix = await runtime.BeginActorRetirementAsync(request.Identity.Actor, CancellationToken.None).ConfigureAwait(false);
        await DrainOwnerNaturalAsync(request.Identity.Owner, request.Identity.Actor.Scene, naturalPrefix).ConfigureAwait(false);
        var state = await runtime.RetireActorAsync(request.Identity.Actor, request.LastAcceptedInput,
            request.LastOutputSequence, CancellationToken.None).ConfigureAwait(false);
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(state));
        var payload = new ServicePayloadIdentity("map/retirement-state", 1, 1,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.Length);
        var capture = new CommonSceneRetirementCapture(request.Identity, payload, state.LastAcceptedInput,
            state.NaturalEventPrefix, participant.Capture(state.Actor));
        var fence = new CommonSceneFenceEvidence(state.Actor, CommonFenceEvidenceKind.ActorRetired, host.Identity,
            Stage(request.Identity.RetirementId, "scene-fence"), payload.CanonicalPayloadHash);
        return new(state, capture, fence);
    }
    private async Task<TResponse> CallGameAsync<TRequest, TResponse>(ServiceRpcOperation operation, TRequest value, Guid root)
    {
        while (true)
        {
            if (game.TargetIdentity != originalGame) throw new InvalidDataException("Unknown Map work cannot move to another Game runtime.");
            try { return await game.InvokeAsync<TRequest, TResponse>(operation, root, value, CancellationToken.None).ConfigureAwait(false); }
            catch (ServiceRpcException error)
            {
                // A consumed transport failure is a query for the same semantic
                // fixed source, never another decision or another RNG roll.
                if (error.MayHaveExecuted && error.InnerException is not OperationCanceledException) root = Guid.NewGuid();
                await Task.Delay(250).ConfigureAwait(false);
            }
            catch (System.Net.Sockets.SocketException) { await Task.Delay(250).ConfigureAwait(false); }
        }
    }
    internal async Task DrainAsync()
    {
        CloseAdmission();
        var snapshot = routes.Values.ToArray();
        await Task.WhenAll(snapshot.Select(route => CloseRouteAsync(route, -1))).ConfigureAwait(false);
        if (runtime.CurrentAdmissions.Count != 0 || participant.Unresolved != 0)
            throw new InvalidDataException("Map retains original provisional actors or unknown common participants.");
        await DiscoverNaturalOnceAsync().ConfigureAwait(false);
        await Task.WhenAll(naturalOwners.Values.Select(value => value.Work ?? Task.CompletedTask)).ConfigureAwait(false);
        workerLifetime.Cancel(); await naturalDiscovery.ConfigureAwait(false);
    }
    private static Guid Stage(Guid root, string stage) => new(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToString("N") + "/" + stage)).AsSpan(0, 16));
}
