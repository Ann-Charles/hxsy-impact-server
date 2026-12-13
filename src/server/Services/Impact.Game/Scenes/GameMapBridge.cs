using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;
using Impact.World.Operations;

namespace Impact.Game;

// Game is the only common decision maker and character asset owner. Long
// observations are per owner tasks; they never retain a scene or shared lock.
internal sealed partial class GameMapBridge : IServiceRpcHandler
{
    internal sealed class EarlyEntryRejectedException(GameZoneEntryEarlyRejection rejection) : Exception(
        $"Original Zone authorization was refused before admission: {rejection.Reason}.")
    {
        internal GameZoneEntryEarlyRejection Rejection { get; } = rejection;
    }
    private sealed class RouteEntry(Guid request, string hash, Task<MapRouteAdmission> admission)
    {
        internal Guid Request { get; } = request;
        internal string Hash { get; } = hash;
        internal Task<MapRouteAdmission> Admission { get; } = admission;
        internal Task<GameMapRetireResult>? Retirement;
        internal volatile bool RejectionCleanupPending;
    }
    private readonly ServiceHostContext host;
    private readonly LocalServer server;
    private readonly ServiceRpcClient map;
    private readonly CommonOperationCoordinator common;
    private readonly CommonRetirementLedger retirements;
    private readonly GameZoneEntryRejections earlyEntryRejections;
    private readonly ConcurrentDictionary<GatewayConnectionIdentity, RouteEntry> routes = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, SemaphoreSlim> owners = new();
    // The Game asset sequence and the Map projection sequence have different
    // meanings. Ordinary bag/currency changes advance only the former.
    private sealed record ProjectionBaseline(MapAssetView View, long Revision);
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, ProjectionBaseline> projectionBaselines = new();
    private sealed class LocalSourceCloseFence(Guid root)
    {
        internal Guid Root { get; } = root;
        internal TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, ConcurrentDictionary<long, LocalSourceCloseFence>> localSourceClosures = new();
    private readonly ConcurrentDictionary<Guid, (string Hash, Task<MapAssetCostResult> Work)> costs = new();
    private readonly ConcurrentDictionary<Guid, (string Hash, Task<GameMapNaturalEventResult> Work)> natural = new();
    private readonly ConcurrentDictionary<Guid, MapAssetCostRequest> costSources = new();
    private readonly ConcurrentDictionary<Guid, MapNaturalDeath> naturalSources = new();
    private readonly Dictionary<Guid, long> costBytes = new();
    private readonly Dictionary<Guid, long> naturalBytes = new();
    private readonly ConcurrentDictionary<Guid, (string Hash, Task<MapAssetCostResult> Work)> recentCosts = new();
    private readonly ConcurrentDictionary<Guid, (string Hash, Task<GameMapNaturalEventResult> Work)> recentNatural = new();
    private readonly Queue<(bool Natural, Guid Id, long Bytes)> recentReceiptOrder = new();
    private readonly ConcurrentDictionary<(CharacterOwnerIdentity Owner, SceneActorIdentity Actor), long> costPrefixes = new();
    private long recoveryBytes;
    private long recentReceiptBytes;
    private const long MaximumRecoveryBytes = 64L * 1024 * 1024;
    private const long MaximumRecentReceiptBytes = 16L * 1024 * 1024;
    private readonly ConcurrentDictionary<SceneInstanceIdentity, long> naturalPrefixes = new();
    private readonly ConcurrentDictionary<(CharacterOwnerIdentity Owner, SceneInstanceIdentity Scene), long> naturalOwnerPrefixes = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, Task> prefixObservers = new();
    private readonly object prefixObserverGate = new();
    private readonly HashSet<CharacterOwnerIdentity> closingPrefixObservers = [];
    private readonly ConcurrentDictionary<GatewayConnectionIdentity, (Guid Request, string Hash, MapRouteAdmission Admission)> retiredRoutes = new();
    private readonly ConcurrentDictionary<GatewayConnectionIdentity, (MapRouteBinding Binding, GameMapRetireResult Result, long Bytes)> retiredResults = new();
    private readonly ConcurrentDictionary<GatewayConnectionIdentity, (Guid Request, string Hash, CommonRejectedOwnerRelease Release, long Bytes)> rejectedRoutes = new();
    private readonly Queue<GatewayConnectionIdentity> rejectedRouteOrder = new();
    private long rejectedRouteBytes;
    private readonly Queue<GatewayConnectionIdentity> retiredRouteOrder = new();
    private readonly Queue<GatewayConnectionIdentity> retiredResultOrder = new();
    private readonly Guid archiveDeployment;
    private long retiredResultBytes;
    private readonly object ingress = new();
    private long routeGeneration;
    private bool closed;
    internal int Count => routes.Count;
    internal int Unresolved => routes.Values.Count(entry => entry.Admission.IsFaulted || entry.RejectionCleanupPending
        || entry.Retirement is { IsCompletedSuccessfully: false })
        + costs.Values.Count(entry => !entry.Work.IsCompletedSuccessfully) + natural.Values.Count(entry => !entry.Work.IsCompletedSuccessfully)
        + businessWork.Values.Count(entry => !entry.Work.IsCompletedSuccessfully)
        + retirementWork.Values.Count(work => work.IsFaulted || work.IsCanceled);

    internal GameMapBridge(ServiceHostContext host, LocalServer server, ServiceRpcClient map)
    {
        this.host = host; this.server = server; this.map = map;
        archiveDeployment = GameApplicationConfiguration.Load(host).ArchiveDeploymentId;
        common = new(host.Identity, server.MapAssets.CommonCapacityLimits); retirements = new(host.Identity);
        earlyEntryRejections = new(host.Identity);
    }
    internal void CloseAdmission() { lock (ingress) closed = true; }
    internal Task<MapRouteAdmission> EnterZoneAsync(GameZoneEntryRequest request, Guid requestId)
    {
        request.Connection.Validate();
        if (request.Connection.Endpoint != ClientEndpoint.Zone || request.ReceiveSequence != 1)
            throw new InvalidDataException("Map entry requires the original Zone first frame.");
        var hash = Hash(request);
        lock (ingress)
        {
            if (routes.TryGetValue(request.Connection, out var prior))
            {
                if (prior.Request != requestId || prior.Hash != hash) throw new InvalidDataException("Zone entry replay changed its original source.");
                return prior.Admission;
            }
            if (retiredRoutes.ContainsKey(request.Connection))
                throw new InvalidDataException("The original retired Gateway generation cannot open another actor route.");
            if (earlyEntryRejections.Replay(request, requestId) is { } early)
                return Task.FromException<MapRouteAdmission>(new EarlyEntryRejectedException(early));
            if (rejectedRoutes.TryGetValue(request.Connection, out var rejected))
            {
                if (rejected.Request != requestId || rejected.Hash != hash)
                    throw new InvalidDataException("A rejected Zone generation changed its original entry root.");
                throw new GameMapProposalRejectedException("The original actor admission was jointly aborted and its asset writer released.");
            }
            if (closed || routes.Count >= 512)
                throw RejectUnownedEntry(request, requestId, GameZoneAuthorizationFailure.AdmissionUnavailable);
            var work = EnterCoreAsync(request, requestId);
            routes[request.Connection] = new(requestId, hash, work);
            _ = work.ContinueWith(failed =>
            {
                // Keep the original entry root for exact recovery. Diagnostics
                // must expose the execution site without request/SQL/config data.
                var error = failed.Exception?.GetBaseException();
                if (error is EarlyEntryRejectedException knownRejection)
                {
                    Console.Error.WriteLine($"Map entry refused before admission: root={requestId:N}; connection={request.Connection.ConnectionId}; reason={knownRejection.Rejection.Reason}.");
                    return;
                }
                if (error is GameMapProposalRejectedException && rejectedRoutes.TryGetValue(request.Connection, out var rejected)
                    && rejected.Request == requestId)
                {
                    Console.Error.WriteLine($"Map entry jointly refused and released: root={requestId:N}; connection={request.Connection.ConnectionId}.");
                    return;
                }
                Console.Error.WriteLine($"Map entry retained: root={requestId:N}; connection={request.Connection.ConnectionId}; type={error?.GetType().FullName}.{Environment.NewLine}{error?.StackTrace}");
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return work;
        }
    }
    internal GameZoneEntryResolution ResolveEntry(GameZoneEntryResolveRequest request)
    {
        if (!routes.TryGetValue(request.Connection, out var entry))
        {
            if (earlyEntryRejections.Observe(request) is { } early)
                return new(request.Connection, null, true, 0) { EarlyRejection = early };
            if (rejectedRoutes.TryGetValue(request.Connection, out var rejected))
            {
                if (rejected.Request != request.OriginalEntryRequestId)
                    throw new InvalidDataException("Rejected entry observation changed its original request root.");
                return new(request.Connection, null, true, 0) { RejectedOwnerRelease = rejected.Release };
            }
            if (retiredRoutes.TryGetValue(request.Connection, out var retired))
            {
                if (retired.Request != request.OriginalEntryRequestId) throw new InvalidDataException("Retired entry observation changed its original request root.");
                return new(request.Connection, retired.Admission, false, 0);
            }
            return new(request.Connection, null, false, 1);
        }
        if (entry.Request != request.OriginalEntryRequestId) throw new InvalidDataException("Zone resolution changed its original root.");
        return new(request.Connection, entry.Admission.IsCompletedSuccessfully ? entry.Admission.Result : null,
            false, entry.Admission.IsCompletedSuccessfully ? 0 : 1);
    }
    private async Task<MapRouteAdmission> EnterCoreAsync(GameZoneEntryRequest request, Guid operation)
    {
        await Task.Yield();
        byte[] token;
        try
        {
            var reader = new PacketReader(request.Plaintext);
            if (reader.U16() != ZonePackets.LoginMessage) throw new InvalidDataException("Zone entry is not the current native ticket frame.");
            token = reader.Raw(22); reader.End();
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        { throw RejectUnownedEntry(request, operation, GameZoneAuthorizationFailure.MalformedInput); }
        GameZoneEntryReservation authorized;
        try
        {
            authorized = await server.MapCharacters.AuthorizeZoneAsync(token, request.Connection.ConnectionId,
                request.Connection.ConnectionGeneration, CancellationToken.None, request.Connection);
        }
        catch (GameZoneAuthorizationRejectedException error)
        {
            // Authorize never granted this request a Zone lease or writer and
            // no Map call has begun. Preserve any older lease; only this new
            // route gets a fixed negative result under its original root.
            throw RejectUnownedEntry(request, operation, error.Reason);
        }
        using var selection = authorized;
        var preparation = new MapEntryPreparation();
        MapActorSeed seed;
        try
        {
            seed = await server.PrepareMapSeedAsync(selection.Character, request.Connection, host.Identity,
                CancellationToken.None, preparation);
            businessCharacters[seed.Owner] = selection.Character;
            moduleWorlds[seed.Owner] = selection.Owner;
            var cards = server.MapCards.Read(seed.Owner.Key.AccountId, seed.Owner.Key.CharacterId);
            seed = seed with { ReadyFrames = [.. seed.ReadyFrames,
                .. PresentCards(selection.Owner, cards),
                .. GuardianPackets.State(server.MapGuardians.Read(seed.Owner.Key.AccountId, seed.Owner.Key.CharacterId))] };
            businessSkills[seed.Owner] = seed.RegisteredSkills;
            var restoredTemporarySkills = ReadTemporarySkills(new(true, seed.PersistentSceneBuffs
                .Where(b => b.DurationTenths != 0).GroupBy(b => b.EffectId).ToDictionary(g => g.Key, g => g.Max(b => b.Stack))), seed.RegisteredSkills);
            temporarySkills[seed.Owner] = restoredTemporarySkills;
            var restoredRegistrations = restoredTemporarySkills
                .Where(p => seed.RegisteredSkills.GetValueOrDefault(p.Key) < p.Value).ToArray();
            seed = seed with { ReadyFrames = [.. seed.ReadyFrames,
                .. restoredRegistrations.Select(p => PlayerSkillRegistrationPackets.Register(p.Key, p.Value)),
                .. (restoredRegistrations.Length == 0 ? Array.Empty<byte[]>()
                    : [PlayerSkillRegistrationPackets.UpdateRegisteredStates(restoredRegistrations)])] };
            if (restoredTemporarySkills.Any(value => value.Value == 0))
            {
                if (!server.MapAssets.TryRead(seed.Owner.Key.AccountId, seed.Owner.Key.CharacterId, out var restoredAssets)
                    || restoredAssets!.OwnerEpoch != seed.Owner.Epoch)
                    throw new InvalidDataException("Temporary skill restoration lost its authoritative learned/hotbar snapshot.");
                seed = seed with { ReadyFrames = [.. seed.ReadyFrames,
                    .. PrepareTemporarySkillPublication(new Dictionary<ushort, ushort>(), seed.RegisteredSkills,
                        restoredTemporarySkills, restoredAssets.Quests.Hotbars)] };
            }
            if (server.Eidolons is not null)
            {
                if (!server.MapAssets.TryRead(seed.Owner.Key.AccountId, seed.Owner.Key.CharacterId, out var assets)
                    || assets!.OwnerEpoch != seed.Owner.Epoch)
                    throw new InvalidDataException("Eidolon admission lost its authoritative Game profile.");
                var eidolonBaseline = QuestEidolonRewards.Project(
                    preparation.EidolonBaseline ?? throw new InvalidDataException("Eidolon entry baseline was not captured before attribute qualification."), assets.Profile);
                eidolonBaselines[seed.Owner] = eidolonBaseline;
                seed = seed with { ReadyFrames = [.. seed.ReadyFrames,
                    .. EidolonPackets.TeamSnapshot(eidolonBaseline, server.ReadEidolonBaseAttributes)] };
            }
        }
        catch (Exception error) when (EntryQualificationFailures.IsCertain(error)
            && (!preparation.AssetsStarted || preparation.Owner is not null))
        {
            Console.Error.WriteLine($"Entry preparation refused: root={operation:N}; character={selection.Character.Id}; type={error.GetType().FullName}.{Environment.NewLine}{error.StackTrace}");
            // This catch ends before the first Map reservation send. A failed
            // Map response or partially acquired cold owner is never inferred
            // to have no writers from its exception type.
            throw await RejectPreparationAsync(request, operation, selection, preparation);
        }
        MapActorReservationResult reserved;
        try { reserved = await Call<MapReserveActorRequest, MapActorReservationResult>(ServiceRpcOperation.MapActorReserve, new(operation, seed)); }
        catch (ServiceRpcException error) when (!error.MayHaveExecuted)
        { throw await RejectPreparationAsync(request, operation, selection, preparation); }
        reserved.Validate(map.TargetIdentity ?? throw new InvalidDataException("Original Map identity is unavailable."), seed.Owner, operation, Hash(seed));
        if (reserved.Rejection is { } refused)
            throw await RejectPreparationAsync(request, operation, selection, preparation, refused);
        var admission = reserved.Admission!;
        CommonCompletionProof proof;
        try
        {
            var entryLocation = new CharacterLocation(seed.MapClientId, admission.Actor.Scene.MapKey,
                admission.Actor.Scene.InstanceId, seed.Position, seed.CapturedUtcMs);
            entryLocation.Validate();
            proof = await ExecuteCommon(operation, seed.Owner, admission.Actor, MapCommonKind.Admission, seed,
                source => PlanMapAdmission(source, seed, entryLocation),
                (plan, sequence, view) => new(plan, sequence, MapCommonKind.Admission,
                    Admission: admission, ProposedAssets: view));
        }
        catch (GameMapProposalRejectedException)
        {
            MarkEntryCleanupPending(request, operation);
            // Only ExecuteCommon's actual two original negative receipts
            // authorize retiring the acquired seed/health writer and Zone lease.
            await server.AbortMapSeedAsync(seed.Owner, request.Connection);
            var nativeRelease = server.MapAssets.CaptureCommonReleasedOwner(seed.Owner)
                ?? throw new InvalidDataException("The jointly aborted entry has no actual Archive writer Release.");
            var archive = new ServiceInstanceIdentity(ServiceKind.Archive, archiveDeployment, nativeRelease.ArchiveInstanceId);
            var negative = new CommonRejectedOwnerRelease(common.CaptureOwner(seed.Owner),
                new(seed.Owner, CommonGameFenceEvidenceKind.ReleasedByArchive, archive,
                    Stage(operation, "aborted-archive-release"), Hash(nativeRelease.Receipt)));
            if (!await Call<CommonRejectedOwnerRelease, bool>(ServiceRpcOperation.CommonRejectedOwnerRelease, negative))
                throw new InvalidDataException("The original Map's rejected owner cleanup remains unresolved.");
            await StopPrefixObserverAsync(seed.Owner);
            server.MapAssets.ForgetCommonRejectedOwner(host.Identity, negative);
            common.ForgetRejectedOwner(negative);
            ForgetPrefixObserver(seed.Owner);
            ForgetBusinessOwner(seed.Owner);
            CacheRejectedEntry(request, operation, negative);
            await server.MapCharacters.ReturnFailedEntryAsync(selection, request.Connection.ConnectionId,
                request.Connection.ConnectionGeneration, seed.MapClientId);
            throw;
        }
        await PresentGuildAsync(selection.Owner, seed.Owner.Key.CharacterId, seed.MapClientId).ConfigureAwait(false);
        return new(new(seed.Owner, admission.Actor, request.Connection, Interlocked.Increment(ref routeGeneration),
            admission.Actor.Scene.Authority, operation), proof, 1);
    }
    private async Task<CommonCompletionProof> ExecuteCommon<TFixed>(Guid operation, CharacterOwnerIdentity owner,
        SceneActorIdentity actor, MapCommonKind kind, TFixed fixedValue,
        Func<CharacterAssetMutationContext, CharacterAssetMutation<MapAssetView>> calculate,
        Func<CommonOperationPlan, long, MapAssetView, MapCommonPrepareRequest> remotePrepare,
        Action<MapAssetView>? capturePreparedResult = null)
    {
        var timingStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var timingLast = timingStarted;
        var timings = new List<string>();
        var capacityWaits = 0;
        void Mark(string phase)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            timings.Add(phase + "=" + System.Diagnostics.Stopwatch.GetElapsedTime(timingLast, now).TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            timingLast = now;
        }
        var serial = owners.GetOrAdd(owner, _ => new(1, 1)); await serial.WaitAsync();
        Mark("owner-wait");
        try
        {
            var payload = Payload("map/" + kind.ToString().ToLowerInvariant(), fixedValue);
            var identity = new CommonOperationIdentity(operation, Stage(operation, "command"), owner, actor, payload,
                CommonConsistency.OrdinaryMemory, null);
            var observedSource = fixedValue is MapGameBusinessRequest { SourceAccess: MapGameBusinessSourceAccess.AssetObservation };
            var plan = new CommonOperationPlan(identity, observedSource
                ? [CommonParticipantIdentity.ForCharacter(owner)]
                : [CommonParticipantIdentity.ForCharacter(owner), CommonParticipantIdentity.ForActor(actor)])
            { CapacityClass = kind == MapCommonKind.Retirement ? CommonOperationCapacityClass.Completion : CommonOperationCapacityClass.Data };
            var sequence = common.ReadOwnerPrefixes(owner).AdmittedPrefix + 1;
            var existing = common.Resolve(identity);
            if (existing is not null) { sequence = existing.OwnerSubmitSequence; plan = existing.Plan; }
            CharacterCommonAssetProposal<MapAssetView>? candidate = null;
            Exception? qualificationFailure = null;
            try
            {
                candidate = await Turn(owner, "common-plan", () => server.MapAssets.PlanCommonMutation(host.Identity,
                    identity, calculate, mutation =>
                    {
                        var bytes = ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(mutation));
                        return (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.LongLength);
                    }), expectedFailure: IsQualificationFailure);
            }
            catch (Exception error) when (IsQualificationFailure(error))
            {
                LogCommonQualificationFailure(identity, kind, "game-plan", error);
                qualificationFailure = error;
            }
            MapAssetUpdate? projectionUpdate = null;
            if (candidate is not null && kind != MapCommonKind.Admission)
            {
                if (!projectionBaselines.TryGetValue(owner, out var baseline))
                    throw new InvalidDataException("An ordinary actor update requires its actually completed admission baseline.");
                projectionUpdate = MapAssetProjection.CreateUpdate(identity, baseline.View, candidate.Result, baseline.Revision);
            }
            if (observedSource)
            {
                if (projectionUpdate is { } observedUpdate)
                {
                    try { MapBusinessSourcePolicy.RequireObservationResult(observedUpdate); }
                    catch (InvalidDataException error)
                    {
                        LogCommonQualificationFailure(identity, kind, "observation-result", error);
                        qualificationFailure = error; candidate = null;
                    }
                }
                // A pre-Commit refusal must close the exact non-freezing source
                // through the same single Game terminal proof as success.
                if (projectionUpdate is null)
                {
                    var source = (MapGameBusinessRequest)(object)fixedValue!;
                    var baseline = projectionBaselines.GetValueOrDefault(owner)
                        ?? throw new InvalidDataException("Observed source lost its actual Map projection baseline.");
                    projectionUpdate = new(identity.OperationId, owner, actor, source.Facts.BeforeAssetRevision,
                        source.Facts.BeforeAssetRevision, baseline.Revision, baseline.Revision);
                }
            }
            if (candidate is not null && kind == MapCommonKind.GameBusiness
                && fixedValue is MapGameBusinessRequest localSource && projectionUpdate is { } localUpdate
                && !MapAssetProjection.HasProjectionChanges(localUpdate)
                && !MapAssetProjection.HasSceneMutations(localUpdate.SceneChange)
                && localUpdate.GroundAdded.Count == 0 && localUpdate.GroundRemoved.Count == 0)
            {
                if (existing is null)
                {
                    // Only a not-yet-admitted candidate binds its Map source
                    // watermark here. Existing plans and already frozen local
                    // closure requests keep their original body on recovery.
                    projectionUpdate = MapGameLocalCompletionRequest.BindSourceWatermark(identity, localSource, localUpdate);
                    plan = new(identity, [CommonParticipantIdentity.ForCharacter(owner)]);
                }
            }
            var budget = candidate is null ? checked(payload.SerializedBytes * 2 + 4096)
                : candidate.AdmittedBudgetBytes ?? Math.Max(checked(payload.SerializedBytes * 2 + 8192), checked(candidate.RequiredBytes + payload.SerializedBytes * 2 + 4096));
            Mark("plan");
            while (true)
            {
                try
                {
                    if (common.Resolve(identity) is not { } admitted)
                        sequence = common.ReadOwnerPrefixes(owner).AdmittedPrefix + 1;
                    else sequence = admitted.OwnerSubmitSequence;
                    // Saved-prefix reclamation is independent housekeeping.
                    // An ordinary proposal with available reserved capacity
                    // must not await a Map RPC for an earlier Archive batch.
                    if (candidate is not null)
                    {
                        server.MapAssets.RefreshCommonProposalBudget(host.Identity, candidate);
                        budget = candidate.AdmittedBudgetBytes ?? checked(candidate.RequiredBytes + payload.SerializedBytes * 2 + 4096);
                        server.MapAssets.RequireCommonProposalCapacity(host.Identity, candidate, plan.CapacityClass, budget);
                    }
                    if (qualificationFailure is null) common.Admit(plan, sequence, budget);
                    else common.AdmitForRejection(plan, sequence, budget);
                    break;
                }
                catch (CharacterAssetCapacityException error) when (!error.RetryAfterSave)
                {
                    LogCommonQualificationFailure(identity, kind, "game-capacity", error);
                    candidate = null; qualificationFailure = error; budget = checked(payload.SerializedBytes * 2 + 4096);
                }
                catch (Exception error) when (error is CharacterAssetCapacityException or CommonOperationCapacityException)
                {
                    if (++capacityWaits == 1)
                        Console.WriteLine($"Game common admission pressure: character={owner.Key.CharacterId}; root={operation:N}; kind={kind}; "
                            + $"reservationBytes={budget}; coordinatorBytes={common.RetainedBytes}; type={error.GetType().Name}; "
                            + error.Message.Replace('\r', ' ').Replace('\n', ' '));
                    // The source already owns its real Map actor reservation.
                    // Another same-owner proposal must not overtake it and hold
                    // this serial while awaiting that reservation. The await
                    // occupies no worker/scene/PG gate; this owner's ordinary
                    // Archive writer progresses independently. Only actual
                    // capacity pressure joins this owner's coalesced observer;
                    // it does not Flush or occupy a command execution worker.
                    await StartPrefixObserver(owner);
                    await Task.Delay(100);
                }
                catch (CharacterAssetVersionConflictException error) when (common.Resolve(identity) is null)
                {
                    LogCommonQualificationFailure(identity, kind, "game-admission", error);
                    candidate = null; qualificationFailure = error; budget = checked(payload.SerializedBytes * 2 + 4096);
                }
            }
            if (qualificationFailure is not null)
            {
                await AbortCommon(identity, plan, sequence, budget,
                    remotePrepare(plan, sequence, null!) with { AssetUpdate = projectionUpdate }, localPrepared: false);
                throw new GameMapProposalRejectedException("The fixed Game candidate was refused before business admission.",
                    qualificationFailure, qualificationFailure is CharacterAssetUnavailableException);
            }
            CharacterCommonAssetPreparation<MapAssetView> local;
            Mark("admit");
            MapCommonPrepareRequest? originalRemotePrepare = null;
            bool IsUnpreparedQualificationFailure(Exception error) => IsQualificationFailure(error)
                && common.Resolve(identity)?.Decision is null
                && !server.MapAssets.CaptureCommonOperations(host.Identity, owner).Operations.Any(value => value.Plan.Identity == identity);
            try
            {
                local = await Turn(owner, "common-prepare", () => server.MapAssets.PrepareFixedCommonMutation(host.Identity,
                    plan, sequence, candidate!, budget), expectedFailure: IsUnpreparedQualificationFailure);
            }
            catch (Exception error) when (IsUnpreparedQualificationFailure(error))
            {
                LogCommonQualificationFailure(identity, kind, "game-prepare", error);
                originalRemotePrepare = remotePrepare(plan, sequence, null!) with { AssetUpdate = projectionUpdate };
                await AbortCommon(identity, plan, sequence, budget, originalRemotePrepare, localPrepared: false);
                throw new GameMapProposalRejectedException("The fixed Game qualification rejected this proposal before installation.",
                    error, error is CharacterAssetUnavailableException or CommonOperationCapacityException);
            }
            common.RecordPrepared(host.Identity, local.Prepared);
            capturePreparedResult?.Invoke(local.Result);
            originalRemotePrepare = remotePrepare(plan, sequence, local.Result);
            if (projectionUpdate is not null)
                originalRemotePrepare = originalRemotePrepare with { ProposedAssets = null, AssetUpdate = projectionUpdate };
            Mark("local-prepare");
            if (plan.IsCharacterOnly)
            {
                // There is one real mutating authority. Reuse its exact
                // journal and asset installation, without inventing a Map
                // participant or sending six remote phase requests.
                var localDecision = common.Decide(identity, Stage(operation, "decision"), CommonDecisionKind.Commit);
                var applied = await Turn(owner, "local-asset-apply", () => server.MapAssets.ApplyCommonMutation(host.Identity, localDecision));
                common.RecordApplied(host.Identity, applied);
                var finalizeLocal = common.DecideFinalize(identity, Stage(operation, "finalize"));
                var finalizedLocal = await Turn(owner, "local-asset-finalize", () => server.MapAssets.FinalizeCommonMutation(host.Identity, finalizeLocal));
                var localProof = common.RecordFinalized(host.Identity, finalizedLocal)
                    ?? throw new InvalidDataException("The actual Game asset participant has not finalized.");
                var confirmedLocal = await Turn(owner, "local-asset-confirm", () => server.MapAssets.ConfirmCommonMutation(host.Identity, localProof));
                BeginLocalSourceClose(owner, sequence, operation);
                var completedLocal = common.RecordCompletionConfirmed(host.Identity, confirmedLocal);
                Mark("game-asset");
                if (!await Call<MapGameLocalCompletionRequest, bool>(ServiceRpcOperation.MapGameLocalCompletion,
                    new(originalRemotePrepare.BusinessSource
                            ?? throw new InvalidDataException("Game-only completion lost its exact Map native source."),
                        completedLocal, projectionUpdate
                            ?? throw new InvalidDataException("Game-only completion lost its fixed output increment."))))
                    throw new InvalidDataException("The original Map has not closed the actually completed Game-only source.");
                CompleteLocalSourceClose(owner, sequence, operation);
                await Turn(owner, "local-asset-release", () => { server.MapAssets.ReleaseCommonMutation(host.Identity, completedLocal); return true; });
                RememberProjection(owner, local.Result, projectionUpdate);
                Mark("source-close");
                return localProof;
            }
            var remote = await Call<MapCommonPrepareRequest, MapCommonPrepareResult>(ServiceRpcOperation.CommonPrepare,
                originalRemotePrepare);
            while (remote.CapacityNotAdmitted && plan.CapacityClass == CommonOperationCapacityClass.Completion)
            {
                await Task.Delay(100);
                remote = await Call<MapCommonPrepareRequest, MapCommonPrepareResult>(ServiceRpcOperation.CommonPrepare, originalRemotePrepare);
            }
            if (remote.RejectedBeforePreparation)
            {
                if (remote.Prepared is not null) throw new InvalidDataException("A rejected Map preparation cannot also claim a reservation.");
                LogCommonQualificationFailure(identity, kind, "map-prepare", null, remote.Diagnostic);
                await AbortCommon(identity, plan, sequence, budget, originalRemotePrepare, localPrepared: true);
                throw new GameMapProposalRejectedException(remote.Diagnostic, retryable: remote.Retryable);
            }
            common.RecordPrepared(actor.Scene.Authority, remote.Prepared
                ?? throw new InvalidDataException("Map Prepare is unknown; its absence cannot become Abort."));
            var decision = common.Decide(identity, Stage(operation, "decision"), CommonDecisionKind.Commit);
            Mark("remote-prepare");
            var localApplied = await Turn(owner, "common-apply", () => server.MapAssets.ApplyCommonMutation(host.Identity, decision));
            common.RecordApplied(host.Identity, localApplied);
            var remoteApplied = await Call<MapCommonDecisionRequest, MapCommonDecisionResult>(ServiceRpcOperation.CommonDecision,
                new(decision, CommonParticipantIdentity.ForActor(actor))
                // Positive Commit follows this exact Map's authenticated
                // Prepared receipt. Only unprepared Abort recovery needs to
                // carry the original fixed preparation body again.
                { OwnerSubmitSequence = sequence });
            common.RecordApplied(actor.Scene.Authority, remoteApplied.Applied ?? throw new InvalidDataException("Original Map Commit has no Applied receipt."));
            var finalize = common.DecideFinalize(identity, Stage(operation, "finalize"));
            Mark("apply");
            var localFinalized = await Turn(owner, "common-finalize", () => server.MapAssets.FinalizeCommonMutation(host.Identity, finalize));
            common.RecordFinalized(host.Identity, localFinalized);
            var remoteFinalized = await Call<MapCommonFinalizeRequest, CommonFinalizedReceipt>(ServiceRpcOperation.CommonFinalize,
                new(finalize, CommonParticipantIdentity.ForActor(actor)));
            var proof = common.RecordFinalized(actor.Scene.Authority, remoteFinalized)
                ?? throw new InvalidDataException("Both actual participants have not finalized.");
            var localConfirmed = await Turn(owner, "common-confirm", () => server.MapAssets.ConfirmCommonMutation(host.Identity, proof));
            Mark("finalize");
            common.RecordCompletionConfirmed(host.Identity, localConfirmed);
            var remoteConfirmed = await Call<MapCommonConfirmRequest, CommonCompletionConfirmedReceipt>(ServiceRpcOperation.CommonConfirmCompletion,
                new(proof, CommonParticipantIdentity.ForActor(actor)));
            var completed = common.RecordCompletionConfirmed(actor.Scene.Authority, remoteConfirmed);
            Mark("confirm");
            // Neither the half-applied asset view nor a local-only confirmation
            // may enter an Archive batch or another conflicting scene action.
            if (!await Call<MapCommonReleaseRequest, bool>(ServiceRpcOperation.CommonRelease,
                MapCommonReleaseRequest.FromCompleted(completed, CommonParticipantIdentity.ForActor(actor))))
                throw new InvalidDataException("The original Map has not released its actual joint result.");
            await Turn(owner, "common-release", () => { server.MapAssets.ReleaseCommonMutation(host.Identity, completed); return true; });
            RememberProjection(owner, local.Result, projectionUpdate);
            Mark("release");
            return proof;
        }
        finally
        {
            serial.Release();
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(timingStarted).TotalMilliseconds;
            if (elapsed >= 500 || ServicePerformanceDiagnostics.Enabled)
                Console.WriteLine($"Game common slow: character={owner.Key.CharacterId}; root={operation:N}; kind={kind}; totalMs={elapsed:F1}; {string.Join(';', timings)}. capacityWaits:{capacityWaits}.");
        }
    }
    private void RememberProjection(CharacterOwnerIdentity owner, MapAssetView result, MapAssetUpdate? update)
    {
        var previous = projectionBaselines.GetValueOrDefault(owner);
        var baseline = MapAssetProjection.Freeze(result) with
        {
            GroundAdded = [],
            GroundRemoved = [],
            QuestFrames = [],
            BusinessFrames = [],
            SceneChange = null,
            RegisteredSkills = result.RegisteredSkills ?? previous?.View.RegisteredSkills
        };
        projectionBaselines[owner] = new(baseline, update?.ProjectionRevision ?? 0);
    }
    private void BeginLocalSourceClose(CharacterOwnerIdentity owner, long sequence, Guid root)
    {
        var pending = localSourceClosures.GetOrAdd(owner, _ => new());
        if (pending.GetOrAdd(sequence, _ => new(root)).Root != root)
            throw new InvalidDataException("An unresolved local source sequence cannot change its fixed root.");
    }
    private void CompleteLocalSourceClose(CharacterOwnerIdentity owner, long sequence, Guid root)
    {
        if (!localSourceClosures.TryGetValue(owner, out var pending)
            || !pending.TryGetValue(sequence, out var fence) || fence.Root != root)
            throw new InvalidDataException("The original Game-only source-close fence is unknown.");
        fence.Closed.TrySetResult();
        pending.TryRemove(new KeyValuePair<long, LocalSourceCloseFence>(sequence, fence));
    }
    private long SourceClosedPrefix(CharacterOwnerIdentity owner, long completedPrefix)
    {
        if (!localSourceClosures.TryGetValue(owner, out var pending)) return completedPrefix;
        foreach (var sequence in pending.Keys) completedPrefix = Math.Min(completedPrefix, sequence - 1);
        return completedPrefix;
    }
    private async Task WaitLocalSourcesClosedAsync(CharacterOwnerIdentity owner)
    {
        while (localSourceClosures.TryGetValue(owner, out var pending) && !pending.IsEmpty)
            await Task.WhenAll(pending.Values.Select(value => value.Closed.Task));
    }
    private static void RequireLocalSceneQualification(MapGameBusinessRequest source, MapGameSceneChange? change)
    {
        if (change?.RequireOutOfCombat == true && source.Facts.InCombat)
            throw new InvalidDataException("The original actor source does not qualify for an out-of-combat action.");
        if (change?.NpcAuthority is { } npc && !source.Facts.Npcs.Any(value => value.Authority == npc))
            throw new InvalidDataException("Game-only qualification changed the original reserved NPC incarnation or range.");
    }
    private static void LogCommonQualificationFailure(CommonOperationIdentity identity, MapCommonKind kind,
        string phase, Exception? error, string? remoteDiagnostic = null)
    {
        // Log the original semantic root before a negative receipt/transport
        // failure can obscure its cause. Do not serialize owners, native input,
        // connection configuration or credentials into failure diagnostics.
        Console.Error.WriteLine($"Game/Map fixed proposal rejected: operation={identity.OperationId:N}; character={identity.Owner.Key.CharacterId}; kind={kind}; phase={phase}; type={error?.GetType().FullName ?? "RemoteQualification"}.");
        if (error?.Message is { Length: > 0 } diagnostic)
            Console.Error.WriteLine("Original Game qualification: " + diagnostic[..Math.Min(diagnostic.Length, 2048)]
                .Replace('\r', ' ').Replace('\n', ' '));
        if (error?.StackTrace is { } stack) Console.Error.WriteLine(stack);
        if (remoteDiagnostic is { Length: > 0 })
            Console.Error.WriteLine("Original Map qualification: " + remoteDiagnostic[..Math.Min(remoteDiagnostic.Length, 2048)]
                .Replace('\r', ' ').Replace('\n', ' '));
    }
    private async Task AbortCommon(CommonOperationIdentity identity, CommonOperationPlan plan, long sequence,
        long budget, MapCommonPrepareRequest originalRemotePrepare, bool localPrepared)
    {
        // This is reached only by a proved pre-Commit qualification rejection.
        // Unknown transport/Applied/Committed states never enter this branch.
        var abort = common.Decide(identity, Stage(identity.OperationId, "decision"), CommonDecisionKind.Abort);
        var local = await Turn(identity.Owner, "common-abort", () => localPrepared
            ? server.MapAssets.AbortCommonMutation(host.Identity, abort)
            : server.MapAssets.RejectCommonBeforePreparation(host.Identity, abort, sequence, budget));
        if (plan.IsCharacterOnly) BeginLocalSourceClose(identity.Owner, sequence, identity.OperationId);
        var completed = common.RecordAborted(host.Identity, local);
        if (plan.IsCharacterOnly)
        {
            if (!await Call<MapGameLocalCompletionRequest, bool>(ServiceRpcOperation.MapGameLocalCompletion,
                new(originalRemotePrepare.BusinessSource
                        ?? throw new InvalidDataException("A Game-only Abort lost its exact native source."),
                    completed, EmptyAbortedUpdate(originalRemotePrepare.AssetUpdate
                            ?? throw new InvalidDataException("A Game-only Abort lost its fixed qualification output."),
                        originalRemotePrepare.BusinessSource!.BeforeAssetRevision))))
                throw new InvalidDataException("The original Map has not closed the actual Game-only Abort source.");
            CompleteLocalSourceClose(identity.Owner, sequence, identity.OperationId);
            return;
        }
        var remote = await Call<MapCommonDecisionRequest, MapCommonDecisionResult>(ServiceRpcOperation.CommonDecision,
            new(abort, CommonParticipantIdentity.ForActor(identity.Actor))
            { OwnerSubmitSequence = sequence, OriginalPreparation = originalRemotePrepare });
        common.RecordAborted(identity.Actor.Scene.Authority, remote.Aborted
            ?? throw new InvalidDataException("The original Map reservation has not acknowledged its unique Abort."));
        if (common.Resolve(identity)?.Progress.LastCertainPhase != CommonOperationPhase.Aborted)
            throw new InvalidDataException("Both actual participants must acknowledge the original Abort before rejection is final.");
    }
    private static MapAssetUpdate EmptyAbortedUpdate(MapAssetUpdate original, long sourceAssetRevision)
        => new(original.OperationId, original.Owner, original.Actor, sourceAssetRevision,
            sourceAssetRevision, original.ExpectedProjectionRevision, original.ExpectedProjectionRevision);
    private static bool IsQualificationFailure(Exception error) => error is InvalidDataException
        or CharacterAssetUnavailableException or CharacterAssetVersionConflictException or InventoryOperationException
        or ServiceContractException or CommonOperationCapacityException;

    // Starts one owned observation per character and returns promptly. A single
    // disconnected/unknown prefix never occupies the app's monitor or B's turn.
    public Task ObserveCommittedPrefixesAsync()
    {
        foreach (var owner in owners.Keys) _ = StartPrefixObserver(owner);
        TrimRetiredRoutes();
        return Task.CompletedTask;
    }

    private Task StartPrefixObserver(CharacterOwnerIdentity owner)
    {
        var prefixes = common.ReadOwnerPrefixes(owner);
        if (prefixes.CommonCompletedPrefix <= prefixes.ArchiveSavedPrefix) return Task.CompletedTask;
        TaskCompletionSource completion;
        lock (prefixObserverGate)
        {
            if (closingPrefixObservers.Contains(owner) || !owners.ContainsKey(owner)) return Task.CompletedTask;
            if (prefixObservers.TryGetValue(owner, out var previous))
            {
                if (!previous.IsCompleted) return previous;
                _ = previous.Exception;
            }
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            prefixObservers[owner] = completion.Task;
        }
        _ = ObserveOwnerPrefixAsync(owner, completion);
        return completion.Task;
    }

    // Final retirement closes only this owner's observation admission before
    // its last saved-prefix proof. A stale earlier RPC cannot then arrive after
    // that final proof or recreate housekeeping for a retired owner epoch.
    private async Task StopPrefixObserverAsync(CharacterOwnerIdentity owner)
    {
        Task? observation;
        lock (prefixObserverGate)
        {
            closingPrefixObservers.Add(owner);
            prefixObservers.TryGetValue(owner, out observation);
        }
        if (observation is null) return;
        try { await observation; }
        catch when (observation.IsCompleted) { _ = observation.Exception; }
    }

    private void ForgetPrefixObserver(CharacterOwnerIdentity owner)
    {
        lock (prefixObserverGate)
        {
            if (localSourceClosures.TryGetValue(owner, out var pending) && !pending.IsEmpty)
                throw new InvalidDataException("An unresolved original local source cannot be forgotten at owner retirement.");
            owners.TryRemove(owner, out _);
            projectionBaselines.TryRemove(owner, out _);
            localSourceClosures.TryRemove(owner, out _);
            prefixObservers.TryRemove(owner, out _);
            closingPrefixObservers.Remove(owner);
        }
    }

    private async Task ObserveOwnerPrefixAsync(CharacterOwnerIdentity owner, TaskCompletionSource completion)
    {
        await Task.Yield();
        try
        {
            // Frozen Archive evidence and the participant's own trim gate
            // protect the covered prefix. No gameplay-owner serial spans IPC;
            // later operations keep their own exact submission sequence.
            await ObserveOwnerPrefixCoreAsync(owner);
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); _ = completion.Task.Exception; }
    }

    private async Task ObserveOwnerPrefixCoreAsync(CharacterOwnerIdentity owner)
    {
        var prefixes = common.ReadOwnerPrefixes(owner);
        var sourceClosedPrefix = SourceClosedPrefix(owner, prefixes.CommonCompletedPrefix);
        if (sourceClosedPrefix <= prefixes.ArchiveSavedPrefix) return;
        var candidate = server.MapAssets.CaptureCommonSaveCandidate(host.Identity, owner, sourceClosedPrefix);
        if (candidate is null) return;
        var captured = common.CaptureOwner(owner);
        var original = candidate.Evidence.Receipt;
        var archive = new ServiceInstanceIdentity(ServiceKind.Archive, archiveDeployment, candidate.Evidence.ArchiveInstanceId);
        var saved = new CommonSavedPrefixReceipt(owner, candidate.CommonCompletedPrefix,
            original.AssetVersion ?? throw new InvalidDataException("Original Committed save lacks its version."),
            new("snapshot-batch", original.Identity.BatchId ?? throw new InvalidDataException("Original Committed save lacks its fixed root."),
                original.CanonicalPayloadHash), archive);
        if (!await Call<CommonSavedPrefixReceipt, bool>(ServiceRpcOperation.CommonConfirmSavedPrefix, saved))
            throw new InvalidDataException("The original Map has not acknowledged the actually saved common prefix.");
        server.MapAssets.ConfirmCommonSavedPrefix(host.Identity, saved, candidate); common.ConfirmSavedPrefix(archive, saved);
        var terminal = captured.Operations.Where(operation => operation.OwnerSubmitSequence <= candidate.CommonCompletedPrefix)
            .Select(operation => operation.Plan.Identity.OperationId).ToHashSet();
        foreach (var pair in costs.Where(pair => terminal.Contains(pair.Key) && pair.Value.Work.IsCompletedSuccessfully).ToArray())
            RetainCostReceipt(pair.Key, pair.Value);
        foreach (var pair in natural.Where(pair => pair.Value.Work.IsCompletedSuccessfully && pair.Value.Work.Result.Completion is { } proof
            && terminal.Contains(proof.Finalize.Commit.Plan.Identity.OperationId)).ToArray()) RetainNaturalReceipt(pair.Key, pair.Value);
    }

    private void TrimRetiredRoutes()
    {
        foreach (var pair in routes.Where(pair => pair.Value.Retirement?.IsCompletedSuccessfully == true).ToArray())
        {
            var result = pair.Value.Retirement!.Result;
            if (!result.Retired || !pair.Value.Admission.IsCompletedSuccessfully) continue;
            CacheConfirmedRetirement(pair.Value.Admission.Result.Binding, result);
        }
    }

    // Called before presentation and before the detailed protocol roots are
    // forgotten. A failed UI send can observe this exact final result.
    internal void CacheConfirmedRetirement(MapRouteBinding binding, GameMapRetireResult result)
    {
        if (!result.Retired || result.Retirement.Identity.Owner != binding.Owner
            || result.Retirement.Identity.Actor != binding.Actor
            || result.Retirement.Identity.RouteGeneration != binding.RouteGeneration
            || result.Retirement.Phase != CommonRetirementPhase.FinalSaved
            || result.Retirement.FinalSaved is null || result.Retirement.GameFence is null
            || result.Retirement.SceneFence is null)
            throw new InvalidDataException("Only the actually confirmed original retirement can enter the terminal cache.");
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(result)).LongLength;
        lock (ingress)
        {
            if (retiredResults.TryGetValue(binding.Connection, out var existing))
            {
                if (existing.Binding != binding || existing.Result != result)
                    throw new InvalidDataException("A confirmed retirement cannot change its fixed result.");
                return;
            }
            if (!routes.TryGetValue(binding.Connection, out var route) || !route.Admission.IsCompletedSuccessfully
                || route.Admission.Result.Binding != binding)
                throw new InvalidDataException("The retirement cache requires its actual original route.");
            // A bound is an admission condition; never discard the only final
            // proof just because its full participant capture is large.
            if (bytes > MaximumRecentReceiptBytes)
                throw new InvalidDataException("Confirmed retirement evidence exceeds the retained final-result budget.");
            while (retiredRouteOrder.Count >= 2048) retiredRoutes.TryRemove(retiredRouteOrder.Dequeue(), out _);
            retiredRoutes[binding.Connection] = (route.Request, route.Hash, route.Admission.Result);
            retiredRouteOrder.Enqueue(binding.Connection);
            while (retiredResultOrder.Count > 0 && (retiredResultOrder.Count >= 128
                || bytes > MaximumRecentReceiptBytes - retiredResultBytes))
                if (retiredResults.TryRemove(retiredResultOrder.Dequeue(), out var removed)) retiredResultBytes -= removed.Bytes;
            retiredResults[binding.Connection] = (binding, result, bytes);
            retiredResultOrder.Enqueue(binding.Connection); retiredResultBytes += bytes;
            routes.TryRemove(new KeyValuePair<GatewayConnectionIdentity, RouteEntry>(binding.Connection, route));
        }
        foreach (var pair in costs.Where(pair => pair.Value.Work.IsCompletedSuccessfully
            && costSources.TryGetValue(pair.Key, out var source) && source.Owner == binding.Owner).ToArray())
            RetainCostReceipt(pair.Key, pair.Value);
        foreach (var pair in natural.Where(pair => pair.Value.Work.IsCompletedSuccessfully
            && naturalSources.TryGetValue(pair.Key, out var source) && source.RewardOwner == binding.Owner).ToArray())
            RetainNaturalReceipt(pair.Key, pair.Value);
        naturalOwnerPrefixes.TryRemove((binding.Owner, binding.Actor.Scene), out _);
        naturalOrder.TryRemove((binding.Owner, binding.Actor.Scene), out _);
        costPrefixes.TryRemove((binding.Owner, binding.Actor), out _);
    }

    private void CacheRejectedEntry(GameZoneEntryRequest request, Guid operation, CommonRejectedOwnerRelease release)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(release)).LongLength;
        var hash = Hash(request);
        lock (ingress)
        {
            while (rejectedRouteOrder.Count > 0 && (rejectedRouteOrder.Count >= 256
                || bytes > 4L * 1024 * 1024 - rejectedRouteBytes))
                if (rejectedRoutes.TryRemove(rejectedRouteOrder.Dequeue(), out var old)) rejectedRouteBytes -= old.Bytes;
            if (bytes > 4L * 1024 * 1024)
                throw new InvalidDataException("The actual negative entry proof exceeds its bounded observation cache.");
            rejectedRoutes[request.Connection] = (operation, hash, release, bytes);
            rejectedRouteOrder.Enqueue(request.Connection); rejectedRouteBytes += bytes;
            routes.TryRemove(request.Connection, out _);
        }
    }

    private void RetainCostReceipt(Guid id, (string Hash, Task<MapAssetCostResult> Work) value)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(value.Work.Result)).LongLength;
        lock (ingress)
        {
            if (!costs.TryRemove(new KeyValuePair<Guid, (string Hash, Task<MapAssetCostResult> Work)>(id, value))) return;
            if (costBytes.Remove(id, out var reserved)) recoveryBytes -= reserved;
            costSources.TryRemove(id, out _);
            TrimRecentReceipts(bytes);
            if (bytes <= MaximumRecentReceiptBytes)
            { recentCosts[id] = value; recentReceiptOrder.Enqueue((false, id, bytes)); recentReceiptBytes += bytes; }
        }
    }
    private void RetainNaturalReceipt(Guid id, (string Hash, Task<GameMapNaturalEventResult> Work) value)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(value.Work.Result)).LongLength;
        lock (ingress)
        {
            if (!natural.TryRemove(new KeyValuePair<Guid, (string Hash, Task<GameMapNaturalEventResult> Work)>(id, value))) return;
            if (naturalBytes.Remove(id, out var reserved)) recoveryBytes -= reserved;
            naturalSources.TryRemove(id, out _);
            questItems.TryRemove(id, out _); naturalFacts.TryRemove(id, out _);
            TrimRecentReceipts(bytes);
            if (bytes <= MaximumRecentReceiptBytes)
            { recentNatural[id] = value; recentReceiptOrder.Enqueue((true, id, bytes)); recentReceiptBytes += bytes; }
        }
    }
    private void TrimRecentReceipts(long incomingBytes)
    {
        while (recentReceiptOrder.Count > 0 && (recentReceiptOrder.Count >= 1024
            || incomingBytes > MaximumRecentReceiptBytes - recentReceiptBytes))
        {
            var expired = recentReceiptOrder.Dequeue();
            if (expired.Natural ? recentNatural.TryRemove(expired.Id, out _) : recentCosts.TryRemove(expired.Id, out _))
                recentReceiptBytes -= expired.Bytes;
        }
    }
    private Task<T> Turn<T>(CharacterOwnerIdentity owner, string kind, Func<T> execute,
        Func<Exception, bool>? expectedFailure = null)
        => server.MapAssets.RunCommandAsync(owner.Key.AccountId, owner.Key.CharacterId, kind,
            () => Task.FromResult(execute()), expectedFailure: expectedFailure);
    private async Task<TResponse> Call<TRequest, TResponse>(ServiceRpcOperation operation, TRequest value)
    {
        var actual = map.TargetIdentity ?? throw new InvalidDataException("Map has no authenticated real instance.");
        var transportRequest = Guid.NewGuid();
        var localClosure = value is MapGameLocalCompletionRequest fixedClosure ? fixedClosure : null;
        var networkReported = false;
        void RetainLocalNetworkFailure(Exception error)
        {
            if (networkReported || localClosure is null) return;
            networkReported = true;
            Console.Error.WriteLine($"Game-only source closure retained: character={localClosure.Source.Binding.Owner.Key.CharacterId}; "
                + $"root={localClosure.Source.OperationId:N}; type={error.GetType().Name}.");
        }
        while (true)
        {
            if (map.TargetIdentity != actual) throw new InvalidDataException("Unknown work cannot move to another Map incarnation.");
            if (operation == ServiceRpcOperation.MapGameLocalCompletion)
            {
                try { await map.ConnectAsync(CancellationToken.None); }
                catch (Exception error) when (IsLocalClosureNetworkFailure(error))
                {
                    RetainLocalNetworkFailure(error); await Task.Delay(250); continue;
                }
                catch (ServiceRpcException error)
                {
                    RetainLocalNetworkFailure(error); throw;
                }
                // Authentication/identity failures are not transient admission
                // failures. Connect's protocol exceptions are deliberately not
                // caught by the following original-request retry loop.
                if (map.TargetIdentity != actual)
                    throw new InvalidDataException("The retained Game-only source cannot reconnect to another Map incarnation.");
            }
            try { return await map.InvokeAsync<TRequest, TResponse>(operation, transportRequest, value, CancellationToken.None); }
            catch (Exception error) when (operation == ServiceRpcOperation.MapGameLocalCompletion
                && IsLocalClosureNetworkFailure(error))
            {
                RetainLocalNetworkFailure(error); await Task.Delay(250);
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted
                && operation == ServiceRpcOperation.MapGameLocalCompletion)
            {
                // The fixed asset result is already terminal. Certainly
                // unexecuted transport capacity cannot fault its retained
                // business task or turn the original result into Abort.
                transportRequest = Guid.NewGuid();
                await Task.Delay(100);
            }
            catch (ServiceRpcException error) when (error.MayHaveExecuted)
            {
                // A healthy observation timeout retains its original bounded
                // waiter. A consumed/failed transport result instead requires
                // an independent read of the actual participant journal.
                if (error.InnerException is not OperationCanceledException)
                {
                    var recovered = await ResolveCall<TRequest, TResponse>(operation, value, actual);
                    if (recovered.Found) return recovered.Value!;
                    transportRequest = Guid.NewGuid();
                }
                await Task.Delay(250);
            }
            catch (ServiceRpcException error) when (!error.MayHaveExecuted && operation == ServiceRpcOperation.CommonPrepare)
            {
                if (value is MapCommonPrepareRequest { Plan.CapacityClass: CommonOperationCapacityClass.Completion })
                {
                    // The positive completion was already admitted locally.
                    // A certainly unexecuted transport admission cannot reject
                    // that original business root or turn it into Abort.
                    transportRequest = Guid.NewGuid(); await Task.Delay(100); continue;
                }
                return ArchiveJson.DeserializeValue<TResponse>(ArchiveJson.ToElement(new MapCommonPrepareResult(null,
                    true, "The original Map Prepare factory was rejected before execution: " + error.GetType().Name)
                { Retryable = true }));
            }
        }
    }
    private static bool IsLocalClosureNetworkFailure(Exception error) => error is System.Net.Sockets.SocketException
        or OperationCanceledException || error is IOException and not ServiceRpcException;
    private async Task<(bool Found, TResponse? Value)> ResolveCall<TRequest, TResponse>(ServiceRpcOperation operation,
        TRequest value, ServiceInstanceIdentity originalMap)
    {
        CommonOperationIdentity? identity = value switch
        {
            MapCommonPrepareRequest request => request.Plan.Identity,
            MapCommonDecisionRequest request => request.Decision.Plan.Identity,
            MapCommonFinalizeRequest request => request.Finalize.Commit.Plan.Identity,
            MapCommonConfirmRequest request => request.Completion.Finalize.Commit.Plan.Identity,
            _ => null
        };
        if (identity is null) return (false, default);
        if (map.TargetIdentity != originalMap) throw new InvalidDataException("Resolution cannot cross the original Map incarnation.");
        var resolutionRequest = new MapCommonResolveRequest(identity, CommonParticipantIdentity.ForActor(identity.Actor));
        CommonParticipantSnapshot? observed;
        try
        {
            observed = await map.InvokeAsync<MapCommonResolveRequest, CommonParticipantSnapshot?>(ServiceRpcOperation.CommonResolve,
                Guid.NewGuid(), resolutionRequest, CancellationToken.None);
        }
        catch (ServiceRpcException) { return (false, default); }
        if (observed is null) return (false, default); // unknown, never proof of nonexecution
        observed.Plan.Identity.RequireSame(identity);
        object? result = operation switch
        {
            ServiceRpcOperation.CommonPrepare => new MapCommonPrepareResult(observed.Prepared, false, "Resolved original prepared participant."),
            ServiceRpcOperation.CommonDecision when observed.Applied is not null => new MapCommonDecisionResult(observed.Applied, null),
            ServiceRpcOperation.CommonDecision when observed.Aborted is not null => new MapCommonDecisionResult(null, observed.Aborted),
            ServiceRpcOperation.CommonFinalize => observed.Finalized,
            ServiceRpcOperation.CommonConfirmCompletion when observed.Completion is not null
                => new CommonCompletionConfirmedReceipt(observed.Completion, observed.Participant),
            _ => null
        };
        return result is null ? (false, default)
            : (true, ArchiveJson.DeserializeValue<TResponse>(ArchiveJson.ToElement(result)));
    }
    internal static MapAssetView View(CharacterAssetSnapshot state) => MapAssetProjection.CreateView(state.Profile,
        state.Inventory, state.LocalSequence, allowance: GameSceneEventBusiness.ProductionAllowance(state.Quests));
    internal static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();
    internal static ServicePayloadIdentity Payload<T>(string vocabulary, T value)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(value));
        return new(vocabulary, 1, 1, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.Length);
    }
    internal static Guid Stage(Guid root, string stage) => new(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToString("N") + "/" + stage)).AsSpan(0, 16));
}

internal sealed class GameMapProposalRejectedException(string message, Exception? inner = null, bool retryable = false)
    : InvalidOperationException(message, inner)
{ internal bool Retryable { get; } = retryable; }
internal sealed class GameMapProposalNotAdmittedException(string message, Exception? inner = null)
    : InvalidOperationException(message, inner);
