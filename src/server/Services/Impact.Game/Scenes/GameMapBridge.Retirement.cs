using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Hosting;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, Task<GameMapRetireResult>> retirementWork = new();
    private Task<GameMapRetireResult> RetireRouteAsync(GameMapRetireRequest request)
    {
        lock (ingress)
        {
            if (!routes.TryGetValue(request.Binding.Connection, out var route)
                || !route.Admission.IsCompletedSuccessfully || route.Admission.Result.Binding != request.Binding)
                throw new InvalidDataException("Retirement requires the exact previously admitted Zone route.");
            if (route.Retirement is not null) return route.Retirement;
            var work = route.Retirement = RetireCoreAsync(request);
            retirementWork[Stage(request.Binding.EntryOperationId, "retirement")] = work;
            _ = ObserveRetirementWorkAsync(request.Binding, work);
            return work;
        }
    }
    private async Task ObserveRetirementWorkAsync(MapRouteBinding binding, Task<GameMapRetireResult> work)
    {
        try
        {
            await work;
            retirementWork.TryRemove(new KeyValuePair<Guid, Task<GameMapRetireResult>>(
                Stage(binding.EntryOperationId, "retirement"), work));
        }
        catch (Exception error)
        {
            // Retain the original root for recovery and normal drain, while
            // keeping a later Abort/output failure from silently hiding it.
            Console.Error.WriteLine($"Game/Map exact retirement retained: operation={Stage(binding.EntryOperationId, "retirement"):N}; character={binding.Owner.Key.CharacterId}; type={error.GetType().FullName}.");
            if (error.StackTrace is { } stack) Console.Error.WriteLine(stack);
            _ = work.Exception;
        }
    }
    private async Task<GameMapRetireResult> RetireCoreAsync(GameMapRetireRequest request)
    {
        await Task.Yield();
        var binding = request.Binding;
        var root = Stage(binding.EntryOperationId, "retirement");
        var identity = new CommonRetirementIdentity(root, binding.Owner, binding.Actor, binding.RouteGeneration);
        retirements.Begin(identity);
        var captured = await Call<MapRetirementCaptureRequest, MapRetirementCaptureResult>(ServiceRpcOperation.MapRetirementCapture,
            new(identity, request.LastAcceptedInput, request.LastOutputSequence));
        if (captured.State.Actor != binding.Actor || captured.State.Owner != binding.Owner || !captured.State.Detached
            || captured.Capture.Identity != identity || captured.Fence.Actor != binding.Actor)
            throw new InvalidDataException("Map retirement changed its original captured actor or final state.");
        // The original Map drains only this actor's outstanding causal events.
        // A pending event is retained, never replaced by another death or RNG.
        if (AcceptedNaturalPrefix(binding.Owner) != captured.State.NaturalEventPrefix)
            throw new InvalidDataException("The retired actor's original natural-event prefix has not completed in Game.");
        var state = captured.State;
        if (state.PendingSceneEvents.Any(source => source.Owner.ActorId != binding.Actor.ActorId
            || source.Owner.Token != binding.Actor.LeaseToken))
            throw new InvalidDataException("Retired scene event prefix changed its original actor lease or owner.");
        var capturedLocation = new CharacterLocation(binding.Actor.Scene.MapKey == "" ? throw new InvalidDataException("Missing scene identity.")
                : FindMapClientId(binding), binding.Actor.Scene.MapKey, binding.Actor.Scene.InstanceId,
            state.Position, state.CapturedUtcMs);
        CharacterLocation? finalLocation = null;
        QuestSceneTransferAsset? transfer = null;
        var proof = await ExecuteCommon(root, binding.Owner, binding.Actor, MapCommonKind.Retirement, state,
            source =>
            {
                // The accepted transfer and its destination share the original
                // asset mutation. Retirement captures old Map HP/effects, but
                // must not replace that fixed destination with the old XY.
                var retiringQuests = GameSceneEventBusiness.RetireSceneGraphs(source.State.Quests, FindMapClientId(binding),
                    root, new ScenePlayerLease(binding.Actor.ActorId, binding.Actor.LeaseToken), state.PendingSceneEvents, state.CapturedUtcMs);
                (finalLocation, transfer) = ResolveRetirementDestination(source.State with { Quests = retiringQuests }, capturedLocation);
                var profile = source.State.Profile with { CurrentHp = state.CurrentHp };
                var view = View(source.State with { Profile = profile, LocalSequence = source.State.LocalSequence + 1 });
                var tasks = retiringQuests with { SceneBuffs = state.PersistentSceneBuffs.ToDictionary(buff => buff.EffectId,
                    buff => new QuestPersistentSceneBuff(buff.Level, buff.Stack, buff.ExpiresUtcMs, buff.RestoreWithoutOnce)) };
                return new(source.State.Inventory, profile, view) { Location = finalLocation, Quests = tasks, Changed = true };
            }, (plan, sequence, view) => new(plan, sequence, MapCommonKind.Retirement,
                ProposedAssets: view, Retirement: state));
        // Recapture protocol receipts, while preserving the same frozen typed
        // scene state, after the final common operation actually completes.
        await StopPrefixObserverAsync(binding.Owner);
        captured = await Call<MapRetirementCaptureRequest, MapRetirementCaptureResult>(ServiceRpcOperation.MapRetirementCapture,
            new(identity, request.LastAcceptedInput, request.LastOutputSequence));
        retirements.RecordGameCapture(host.Identity, identity, common.CaptureOwner(binding.Owner));
        retirements.RecordMapCapture(binding.Map, captured.Capture, captured.Fence);
        retirements.ConfirmNaturalEventPrefix(host.Identity, identity, AcceptedNaturalPrefix(binding.Owner));
        await server.CompleteMapHealthAsync(binding.Owner, state);
        await server.MapAssets.FlushAsync(binding.Owner.Key.CharacterId);
        // A single-Game Abort can have no active asset candidate while its
        // actual Map source closure remains unknown. Final save must join
        // those original closures rather than skipping the observer's fence.
        await WaitLocalSourcesClosedAsync(binding.Owner);
        var completedPrefix = common.ReadOwnerPrefixes(binding.Owner).CommonCompletedPrefix;
        var savedCandidate = server.MapAssets.CaptureCommonSaveCandidate(host.Identity, binding.Owner,
            completedPrefix, includeSavedPrefix: true)
            ?? throw new InvalidDataException("Final assets have no actual Archive Committed receipt.");
        if (savedCandidate.CommonCompletedPrefix != completedPrefix)
            throw new InvalidDataException("The actual final saved batch does not cover its complete common prefix.");
        var evidence = savedCandidate.Evidence;
        var actualArchive = new ServiceInstanceIdentity(ServiceKind.Archive,
            GameApplicationConfiguration.Load(host).ArchiveDeploymentId, evidence.ArchiveInstanceId);
        var receipt = evidence.Receipt;
        var saved = new CommonSavedPrefixReceipt(binding.Owner, completedPrefix,
            receipt.AssetVersion ?? throw new InvalidDataException("Archive final receipt has no version."),
            new("snapshot-batch", receipt.Identity.BatchId ?? throw new InvalidDataException("Archive final batch root is missing."),
                receipt.CanonicalPayloadHash), actualArchive);
        retirements.ConfirmFinalSave(actualArchive, identity, saved);
        if (!await Call<CommonSavedPrefixReceipt, bool>(ServiceRpcOperation.CommonConfirmSavedPrefix, saved))
            throw new InvalidDataException("Map has not confirmed the original actually saved retirement prefix.");
        server.MapAssets.ConfirmCommonSavedPrefix(host.Identity, saved, savedCandidate);
        common.ConfirmSavedPrefix(actualArchive, saved);
        await server.MapAssets.DetachAsync(binding.Owner.Key.CharacterId, binding.Connection.ConnectionGeneration);
        var released = server.MapAssets.CaptureCommonReleasedOwner(binding.Owner)
            ?? throw new InvalidDataException("The original Archive asset writer release remains unresolved.");
        var releaseArchive = new ServiceInstanceIdentity(ServiceKind.Archive, actualArchive.DeploymentId, released.ArchiveInstanceId);
        var fence = new CommonGameFenceEvidence(binding.Owner, CommonGameFenceEvidenceKind.ReleasedByArchive,
            releaseArchive, Stage(root, "archive-release"), Hash(released.Receipt));
        retirements.ConfirmGameFence(releaseArchive, identity, fence);
        var completed = retirements.ConfirmRetired(identity);
        if (!await Call<MapRetirementConfirmRequest, bool>(ServiceRpcOperation.MapRetirementConfirm, new(identity, completed)))
            throw new InvalidDataException("Map has not confirmed cleanup of the exact actually fenced actor.");
        var result = new GameMapRetireResult(proof, completed, true);
        CacheConfirmedRetirement(binding, result);
        try
        {
            await server.MapCharacters.ReturnRemoteSelectionAsync(binding.Owner.Key.CharacterId, binding.Connection.ConnectionId,
                binding.Connection.ConnectionGeneration, finalLocation?.MapClientId
                    ?? throw new InvalidDataException("Final retirement has no fixed destination."), CancellationToken.None,
                automaticMapTransition: transfer is not null);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException
            or System.Net.Sockets.SocketException)
        {
            // The committed final save and both retired writers stay complete.
            // A disconnected World's UI is rebuilt by its next actual login.
            Console.WriteLine("Retired World presentation did not complete; the committed retirement is retained.");
        }
        server.MapCharacters.ReleaseZoneLease(binding.Owner.Key.CharacterId, binding.Connection.ConnectionId,
            binding.Connection.ConnectionGeneration);
        server.MapAssets.ForgetCommonRetiredOwner(host.Identity, completed);
        ForgetPrefixObserver(binding.Owner);
        common.ForgetRetiredOwner(completed);
        ForgetBusinessOwner(binding.Owner);
        retirements.ForgetConfirmedRetirement(identity);
        return result;
    }
    private ushort FindMapClientId(MapRouteBinding binding)
    {
        // MapClientId is carried by the original fixed actor seed. Lookup from
        // canonical map key avoids treating scene instance IDs as client IDs.
        return server.ResolveMapClientId(binding.Actor.Scene.MapKey);
    }
    private long AcceptedNaturalPrefix(CharacterOwnerIdentity owner)
        => NaturalPrefixFor(owner, routes.Values.Single(entry => entry.Admission.IsCompletedSuccessfully
            && entry.Admission.Result.Binding.Owner == owner).Admission.Result.Binding.Actor.Scene);
    internal async Task DrainAsync()
    {
        CloseAdmission();
        var closing = routes.Values.Select(async route =>
        {
            var admission = await route.Admission;
            // Map captures the actual input/output prefix itself during drain.
            // The retirement request is the original Map's, not guessed here.
            await Call<MapRouteCloseRequest, MapRouteClosed>(ServiceRpcOperation.MapRouteClose,
                new(admission.Binding, -1, true));
        }).ToArray();
        await Task.WhenAll(closing);
        var pending = retirementWork.Values.ToArray();
        await Task.WhenAll(pending);
        if (routes.Values.Any(route => route.Retirement?.IsCompletedSuccessfully != true))
            throw new InvalidOperationException("An exact Game/Map route retirement is still unknown.");
    }
}
