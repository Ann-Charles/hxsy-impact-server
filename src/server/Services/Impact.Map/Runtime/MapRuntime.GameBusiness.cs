using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    public void BindGameBusiness(MapRouteBinding binding,
        Func<MapGameBusinessRequest, Task<MapGameBusinessResult>> submit,
        Action<MapGameTransferIntent>? onTransfer = null)
    {
        var actor = RequireActor(binding.Actor);
        if (binding.Owner != actor.Seed.Owner || binding.Connection != actor.Seed.Connection)
            throw new InvalidDataException("Game business binding changed its actual actor owner or connection.");
        actor.BusinessBinding = binding; actor.SubmitBusiness = submit; actor.OnTransfer = onTransfer;
        RestoreClientTriggerSlot(actor, binding);
    }

    public async Task<bool> ForwardGameBusinessAsync(MapRouteBinding binding, long inputPrefix, byte[] plaintext)
    {
        if (!MapGameBusinessMessages.Contains(plaintext)) return false;
        var actor = RequireActor(binding.Actor);
        if (await DeferNativeBusinessUntilReadyAsync(actor, binding, inputPrefix, plaintext).ConfigureAwait(false)) return true;
        try
        {
            await ExecuteGameBusinessAsync(actor, inputPrefix, plaintext,
                MapGameBusinessSourceKind.NativeInput).ConfigureAwait(false);
        }
        catch (LocalGmException error)
        {
            if (actor.Output is { IsClosed: false } output)
                await output.SendAsync(GmChatPackets.Reply("[GM] " + error.Message), CancellationToken.None).ConfigureAwait(false);
        }
        catch (NativeGatewayActivationRefused error)
        {
            // This private type is emitted only by the native warm/capture
            // qualifiers, before an ActionEntry or common submission exists.
            // Capture's negative path already releases its real reservation.
            // Never convert an installed/uncertain business error into refusal.
            log($"[{DateTimeOffset.UtcNow:O}] Map native gateway refused: character={actor.Seed.Owner.Key.CharacterId}; "
                + $"map={actor.Seed.MapClientId}; inputPrefix={inputPrefix}; stage={error.Stage}; "
                + $"rootEvent={error.Input.RootEvent}; selectedNode={error.Input.SelectedNode}; activationKind={error.Input.ActivationKind}; "
                + $"sourcePosition={error.Position.X.ToString(System.Globalization.CultureInfo.InvariantCulture)},"
                + $"{error.Position.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}; reason={error.Message}");
        }
        return true;
    }

    private async Task<MapGameBusinessResult?> ExecuteGameBusinessAsync(ActorEntry actor, long inputPrefix, byte[] plaintext,
        MapGameBusinessSourceKind kind, MapSceneEventRegistration? sceneEvent = null,
        Guid? managementRoot = null, LocalGmPresentation? presentation = null)
    {
        // This FIFO belongs to one real actor. It never retains Commands or a
        // scene gate during remote planning or common completion.
        var root = managementRoot ?? Guid.NewGuid();
        var timingStarted = ServicePerformanceDiagnostics.Timestamp();
        await actor.BusinessTurn.WaitAsync().ConfigureAwait(false);
        var turnWaitMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(timingStarted);
        double commandWaitMs = 0, npcVisibleMs = 0, factsMs = 0, submitMs = 0;
        var visibleCount = 0; var npcCount = 0; var attempts = 0;
        try
        {
            if (actor.Retiring || actor.Transfer is not null) return null;
            if (actor.BusinessBinding is not { } binding || actor.SubmitBusiness is null)
                throw new InvalidDataException("The original actor business route is unavailable.");
            ActionEntry? action = null;
            MapGameBusinessRequest? request = null;
            while (action is null)
            {
                var commandStarted = ServicePerformanceDiagnostics.Timestamp();
                await actor.Commands.WaitAsync().ConfigureAwait(false);
                commandWaitMs += ServicePerformanceDiagnostics.ElapsedMilliseconds(commandStarted);
                attempts++;
                try
                {
                    if (!actor.Active || !actor.Ready || actor.Retiring)
                        throw new InvalidDataException("Game business arrived outside the original active ready actor.");
                    var world = actor.Scene.Definition.World;
                    if (kind == MapGameBusinessSourceKind.SceneEventProduction) WarmSceneEventProduction(actor);
                    if (kind == MapGameBusinessSourceKind.NativeInput && SceneGatewayActivationPackets.IsRequest(plaintext))
                        if (WarmNativeGatewayActivation(actor, plaintext, inputPrefix)) return null;
                    if (!await DismountForQuestItemUseAsync(actor, plaintext).ConfigureAwait(false)) return null;
                    WarmBusinessSelfItemResources(actor, plaintext);
                    IReadOnlyList<CombatEffectEntity> targets = sceneEvent is null
                        ? await GetBusinessReservationTargets(actor, plaintext, root).ConfigureAwait(false)
                        : GetSceneEventReservationTargets(actor, sceneEvent);
                    if (plaintext.Length >= 2 && new PacketReader(plaintext).U16() == ItemUseRequests.NormalMessage)
                    {
                        var item = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
                        if (gameplay!.ItemUse.LookupTargetTool(item.TemplateId).Definition is { } tool
                            && world.CaptureMapTargetTool(actor.Lease, item.TargetActorId, tool) is { } toolTarget)
                            targets = targets.Append(new CombatEffectEntity(toolTarget.Target.ActorId, toolTarget.Incarnation)).Distinct().ToArray();
                    }
                    var needsNpc = plaintext.Length >= 2 && new PacketReader(plaintext).U16() is
                        NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage
                        or NpcInteractionPackets.BuyMessage or QuestPackets.OperationMessage
                        or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage;
                    var npcStarted = ServicePerformanceDiagnostics.Timestamp();
                    var visibleNpcs = needsNpc ? await CaptureVisibleBusinessNpcsAsync(actor).ConfigureAwait(false)
                        : (IReadOnlySet<uint>)new HashSet<uint>();
                    npcVisibleMs += ServicePerformanceDiagnostics.ElapsedMilliseconds(npcStarted);
                    visibleCount = visibleNpcs.Count;
                    var observation = kind == MapGameBusinessSourceKind.NativeInput
                        && MapBusinessSourcePolicy.IsAssetObservation(plaintext);
                    var reservation = observation ? world.TryObserveMapSource(root, actor.Lease)
                        : world.TryReserveMapAction(root, actor.Lease, targets, requiresAlive: false);
                    if (reservation is not null)
                    {
                        try
                        {
                            var factsStarted = ServicePerformanceDiagnostics.Timestamp();
                            request = reservation.Inspect(() => CaptureBusinessFacts(actor, binding, root,
                                inputPrefix, plaintext, kind, visibleNpcs, reservation, sceneEvent)) with { Presentation = presentation };
                            factsMs += ServicePerformanceDiagnostics.ElapsedMilliseconds(factsStarted);
                            npcCount = request.Facts.Npcs.Count;
                            action = new(actor, reservation, null, view =>
                            {
                                if (view.SceneChange?.ToolRemoval is { } tool)
                                {
                                    var definition = gameplay!.ItemUse.LookupTargetTool(tool.TemplateId).Definition
                                        ?? throw new InvalidDataException("Prepared tool resource is unavailable.");
                                    world.InstallMapTargetTool(root, actor.Lease, definition, tool.Authority);
                                }
                                InstallWeaponClassEffects(actor, view);
                                InstallEidolon(actor, view);
                                if (view.SceneChange?.ResetFury == true && !world.ResetPlayerFury(actor.Lease, retainOwner: true))
                                    throw new InvalidDataException("Prepared class reset lost its source actor.");
                                InstallSelfItem(actor, view);
                                InstallBusinessRevive(actor, view);
                                InstallProfile(actor, view);
                                world.InstallMapBusinessChange(actor.Lease, view.SceneChange);
                                InstallBusinessCapabilities(actor, view);
                                InstallSceneEventStep(actor, view);
                                if (view.SceneChange?.Recovery is { } recovery) actor.Recovery = recovery;
                                if (kind == MapGameBusinessSourceKind.ItemCastCompletion) actor.ItemCast = null;
                                if (view.SceneChange?.StartItemCast is { } cast) actor.ItemCast = cast;
                            })
                            { Business = request };
                            if (!actions.TryAdd(root, action)) throw new InvalidDataException("Map business source root collision.");
                        }
                        catch (WeaponClassParticipantsChanged)
                        { reservation.AbortBeforeCommit(); }
                        catch (MapSceneEventSourceUnavailableException)
                        { reservation.AbortBeforeCommit(); return null; }
                        catch (IOException) when (sceneEvent is not null || kind == MapGameBusinessSourceKind.SceneEventProduction)
                        { reservation.AbortBeforeCommit(); }
                        catch { reservation.AbortBeforeCommit(); throw; }
                    }
                }
                finally { actor.Commands.Release(); }
                if (action is null) await Task.Delay(10).ConfigureAwait(false);
            }
            var submitStarted = ServicePerformanceDiagnostics.Timestamp();
            MapGameBusinessResult result;
            try { result = await actor.SubmitBusiness(request!).ConfigureAwait(false); }
            finally { submitMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(submitStarted); }
            if (result.OperationId != root || !result.Handled)
                throw new InvalidDataException("Game changed or failed to classify the original supported business source.");
            if (!result.Accepted)
            {
                if (!action.Aborted)
                {
                    if (!result.RejectedBeforeAdmission)
                        throw new InvalidDataException("Game rejection has no original joint Abort or certain pre-admission rejection.");
                    AbortAction(root);
                }
                if (actor.Output is { IsClosed: false } output)
                    foreach (var frame in result.RejectionFrames) await output.SendAsync(frame, CancellationToken.None).ConfigureAwait(false);
                if (kind == MapGameBusinessSourceKind.ItemCastCompletion) actor.ItemCast = null;
                if (result.RejectedBeforeAdmission) actions.TryRemove(root, out _);
                if (sceneEvent is not null) DeferSceneEventStep(actor, sceneEvent);
                if (kind == MapGameBusinessSourceKind.SceneEventProduction) DeferSceneEventProduction(actor);
            }
            else if (result.Completion is not { } proof || !action.Released
                || proof.Finalize.Commit.Plan.Identity.OperationId != root)
                throw new InvalidDataException("Game business has no actual two-participant completed result.");
            else if (result.Transfer is { } transfer)
            {
                if (action.Prepared?.SceneChange?.Transfer != transfer)
                    throw new InvalidDataException("Completed transfer changed its original common destination root.");
                actor.Transfer = transfer;
                actor.OnTransfer?.Invoke(transfer);
            }
            return result;
        }
        finally
        {
            actor.BusinessTurn.Release();
            if (ServicePerformanceDiagnostics.Enabled)
                ServicePerformanceDiagnostics.Record("map-business", kind.ToString(), root, 0,
                    [("totalMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(timingStarted)), ("actorTurnWaitMs", turnWaitMs),
                        ("commandsWaitMs", commandWaitMs), ("npcVisibleMs", npcVisibleMs), ("factsMs", factsMs),
                        ("submitMs", submitMs), ("visibleActorCount", visibleCount), ("npcCount", npcCount),
                        ("reservationAttemptsCount", attempts)], "source");
        }
    }

    private static Task<IReadOnlySet<uint>> CaptureVisibleBusinessNpcsAsync(ActorEntry actor)
        => actor.View is { } view ? view.CaptureVisibleActorIdsAsync(CancellationToken.None)
            : Task.FromResult<IReadOnlySet<uint>>(new HashSet<uint>());
    private MapGameBusinessRequest CaptureBusinessFacts(ActorEntry actor, MapRouteBinding binding,
        Guid root, long inputPrefix, byte[] plaintext, MapGameBusinessSourceKind kind, IReadOnlySet<uint> visibleNpcs,
        SceneMapActionReservation reservation, MapSceneEventRegistration? sceneEvent)
    {
        var world = actor.Scene.Definition.World;
        if (!reservation.IsObservation) world.CaptureMapSkillSourceChanges(actor.Lease, reservation);
        if (!world.TryReadGmPlayer(actor.Lease, out var source) || source is null)
            throw new InvalidDataException("Map business source detached.");
        var npcs = world.CaptureMapBusinessNpcs(actor.Lease, visibleNpcs);
        var menu = world.TryGetPlayerMenuExitState(actor.Lease, out var menuState) ? menuState : null;
        var itemsAllowed = world.TryReadCombatControls(new(actor.Lease.ActorId, actor.Lease.Token), out var controls)
            && controls!.IsComplete && controls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) == 0;
        var facts = new MapGameBusinessFacts(source.CurrentHp, source.MaxHp, source.CommittedMaxHp ?? source.MaxHp,
            source.Level, world.PlayerFuryAttackPercent(actor.Lease), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Random.Shared.Next(), source.Position, world.CaptureCommittedPlayerEnchants(actor.Lease), npcs)
        {
            GodMode = source.GmGodMode,
            QuestExperienceBonus = world.ReadMapQuestExperienceBonus(actor.Lease),
            BeforeAssetRevision = actor.AssetView.AssetRevision,
            Eidolon = world.ReadMapEidolon(actor.Lease),
            EidolonComboCooldownTenths = world.ReadMapEidolonComboCooldownTenths(actor.Lease),
            EidolonRetirements = kind == MapGameBusinessSourceKind.RecoveryTick
                ? world.CaptureMapEidolonRetirements(actor.Lease, reservation) : [],
            SceneEventProductionOutstanding = world.MapSceneEventProductionOutstanding(actor.Lease),
            PlayerDeath = source.Death,
            PlayerReviveSequence = source.PlayerReviveSequence,
            MovementStopSequence = source.MovementStopSequence,
            MovementEpoch = source.MovementEpoch,
            InCombat = menu?.InCombat ?? true,
            ItemsAllowed = itemsAllowed
                    && (actor.ItemCast is null || kind == MapGameBusinessSourceKind.ItemCastCompletion)
                    && (kind != MapGameBusinessSourceKind.ItemCastCompletion
                        || actor.ItemCast is { } pending && !ItemCastWasInterrupted(actor, pending)),
            CharacterProgressAllowed = source.IsAlive && menu is { InCombat: false } && actor.ItemCast is null,
            CompletedItemCast = kind == MapGameBusinessSourceKind.ItemCastCompletion ? actor.ItemCast : null
        };
        facts = CaptureBusinessCapabilitiesFacts(actor, facts, plaintext, root);
        facts = CaptureSelfItemFacts(actor, facts, plaintext, reservation);
        facts = CaptureWeaponClassEffects(actor, facts, plaintext, reservation);
        if (plaintext.Length >= 2 && new PacketReader(plaintext).U16() == ItemUseRequests.NormalMessage)
        {
            var item = ItemUseRequests.ParseNormal(new PacketReader(plaintext.AsSpan(2).ToArray()));
            if (gameplay!.ItemUse.LookupTargetTool(item.TemplateId).Definition is { } definition)
                facts = facts with { ToolTarget = world.CaptureMapTargetTool(actor.Lease, item.TargetActorId, definition) };
        }
        var step = sceneEvent is null ? null : CaptureSceneEventStep(actor, reservation, sceneEvent, facts.CapturedUtcMs);
        var production = kind == MapGameBusinessSourceKind.SceneEventProduction ? CaptureSceneEventProduction(actor, reservation)
            : kind == MapGameBusinessSourceKind.NativeInput && SceneGatewayActivationPackets.IsRequest(plaintext)
                ? CaptureNativeGatewayActivation(actor, reservation, plaintext)
                : kind == MapGameBusinessSourceKind.NativeInput && SceneClientTriggerPackets.IsCompletion(plaintext)
                    ? CaptureClientTriggerCompletion(actor, reservation, plaintext) : null;
        facts = facts with { SceneEventProductionOutstanding = world.MapSceneEventProductionOutstanding(actor.Lease) };
        return new(root, binding, inputPrefix, plaintext.ToArray(), facts)
        {
            SourceSequence = checked(++actor.BusinessSequence),
            Kind = kind,
            EventStep = step,
            Production = production,
            SourceAccess = reservation.IsObservation ? MapGameBusinessSourceAccess.AssetObservation : MapGameBusinessSourceAccess.Exclusive
        };
    }

    public MapGameBusinessRequest ResolveGameBusinessSource(CommonOperationIdentity identity,
        MapGameBusinessSourceReference reference)
        => ResolveGameBusinessSourceAction(identity, reference).Business!;

    private ActionEntry ResolveGameBusinessSourceAction(CommonOperationIdentity identity,
        MapGameBusinessSourceReference reference)
    {
        if (reference is null
            || !actions.TryGetValue(identity.OperationId, out var action) || action.Business is not { } retained
            || retained.OperationId != identity.OperationId || retained.SourceSequence <= 0
            || retained.Facts.BeforeAssetRevision < 0 || retained.Binding.Owner != identity.Owner
            || retained.Binding.Actor != identity.Actor || action.Actor.Seed.Owner != identity.Owner
            || action.Actor.Admission.Actor != identity.Actor || action.Actor.Seed.Connection != retained.Binding.Connection)
            throw new InvalidDataException("Game business reference has no exact retained Map source and actor.");
        var actual = GameBusinessPayload(retained);
        if (identity.FixedProposal != actual)
            throw new InvalidDataException("Game business proposal differs from Map's full canonical source.");
        if (reference.OperationId != retained.OperationId || reference.Binding != retained.Binding
            || reference.SourceSequence != retained.SourceSequence
            || reference.BeforeAssetRevision != retained.Facts.BeforeAssetRevision || reference.FixedProposal != actual)
            throw new InvalidDataException("Game business reference changed its actual fixed body, binding, sequence or revision.");
        return action;
    }

    // Same public canonical value contract as GameMapBridge.Payload for the
    // map/gamebusiness vocabulary. Always derive from Map's retained full body.
    private static ServicePayloadIdentity GameBusinessPayload(MapGameBusinessRequest source)
    {
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(source));
        return new("map/gamebusiness", 1, 1,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant(), bytes.LongLength);
    }

    public void PrepareGameBusinessResult(CommonOperationIdentity identity, MapGameBusinessSourceReference reference,
        MapAssetView view)
    {
        var action = ResolveGameBusinessSourceAction(identity, reference);
        PrepareGameBusinessResultCore(action, action.Business!, view);
    }

    public void PrepareGameBusinessResult(CommonOperationIdentity identity, MapGameBusinessSourceReference reference,
        MapAssetUpdate update)
    {
        var action = ResolveGameBusinessSourceAction(identity, reference);
        PrepareGameBusinessResultCore(action, action.Business!, ResolveIncrement(action, identity, update));
    }

    public void ValidateGameLocalCompletion(MapGameLocalCompletionRequest request)
        => _ = QualifyGameLocalCompletion(request);

    public void ReportGameLocalCompletionFailure(MapGameLocalCompletionRequest request, InvalidDataException error)
    {
        MapGameBusinessRequest? original = null;
        if (request.Completed?.Plan is { } plan && request.Source is { } reference)
        {
            try
            {
                var action = ResolveGameBusinessSourceAction(plan.Identity, reference);
                if (Interlocked.Exchange(ref action.LocalCompletionFailureLogged, 1) != 0) return;
                original = action.Business;
            }
            catch (InvalidDataException) { /* A foreign reference cannot identify a retained source for diagnostics. */ }
        }
        // The RPC ledger intentionally emits only exception type/stack. Record
        // this bounded business identity and exact watermark failure here, so
        // a frozen post-Commit refusal is not reduced to an ambiguous line75.
        // No credentials, full packet/body, source replacement or replay occurs.
        log($"[{DateTimeOffset.UtcNow:O}] Map Game-local completion refused: character={request.Source?.Binding.Owner.Key.CharacterId}; "
            + $"root={request.Source?.OperationId}; sourceKind={original?.Kind}; inputPrefix={original?.ReceiveSequence}; "
            + $"sourceSequence={request.Source?.SourceSequence}; sourceAssetRevision={request.Source?.BeforeAssetRevision}; "
            + $"expectedAssetRevision={request.Update?.ExpectedAssetRevision}; resultAssetRevision={request.Update?.AssetRevision}; "
            + $"expectedProjectionRevision={request.Update?.ExpectedProjectionRevision}; projectionRevision={request.Update?.ProjectionRevision}; "
            + $"reason={error.Message}");
    }

    private (ActionEntry Action, string Hash, MapAssetView? View) QualifyGameLocalCompletion(MapGameLocalCompletionRequest request)
    {
        request.Validate();
        var identity = request.Completed.Plan.Identity;
        var action = ResolveGameBusinessSourceAction(identity, request.Source);
        var hash = ValueHash(request);
        if (action.LocalCompletionHash is { } previous && previous != hash)
            throw new InvalidDataException("Game local terminal observation changed its original proof or frames.");
        if (action.Prepared is not null && action.LocalCompletionHash is null || action.Finalized && action.LocalCompletionHash is null)
            throw new InvalidDataException("A joint Map action cannot be changed into a Game-only result.");
        var view = action.Prepared ?? MapAssetProjection.ApplyUpdate(action.Actor.AssetView,
            action.Actor.ProjectionRevision, identity, request.Update);
        if (request.Completed.Progress.LastCertainPhase == CommonOperationPhase.Aborted)
        {
            if (action.Finalized || action.Released) throw new InvalidDataException("A released Game-only action cannot become Abort.");
            return (action, hash, null);
        }
        if (action.Aborted) throw new InvalidDataException("An aborted Map source cannot publish a Game-only Commit.");
        var original = action.Business!;
        // Constraints describe the frozen source, not a new scene mutation or
        // a late database qualification after Game already committed assets.
        if (request.Update.SceneChange is { } constraints
            && (constraints.RequireOutOfCombat && original.Facts.InCombat
                || constraints.NpcAuthority is { } npc && !original.Facts.Npcs.Any(value => value.Authority == npc)))
            throw new InvalidDataException("Game-only constraints differ from the original frozen Map facts.");
        return (action, hash, view);
    }

    public Task CompleteGameLocalAsync(MapGameLocalCompletionRequest request)
    {
        var (action, hash, view) = QualifyGameLocalCompletion(request);
        action.LocalCompletionHash ??= hash;
        if (request.Completed.Progress.LastCertainPhase == CommonOperationPhase.Aborted)
        {
            if (!action.Aborted) AbortAction(request.Completed.Plan.Identity.OperationId);
            return Task.CompletedTask;
        }
        if (action.Released) return Task.CompletedTask;
        action.Increment ??= request.Update;
        action.Prepared = view;
        action.Completion = request.Completed.Completion!;
        if (!action.Finalized)
        {
            action.Reservation.Install(() => { action.Actor.AssetView = view!; return true; });
            action.Finalized = true;
        }
        action.Actor.Completion = action.Completion;
        if (action.Actor.Output is { IsClosed: false } output && output is IMapPublicationContext publication)
            publication.EnqueueCommonResult(action.InputPrefix, action.Completion,
                view!.BusinessFrames.Concat(view.QuestFrames).ToArray());
        action.Reservation.ConfirmCompletion();
        action.Released = true;
        return Task.CompletedTask;
    }

    private void PrepareGameBusinessResultCore(ActionEntry action, MapGameBusinessRequest request, MapAssetView view)
    {
        if (action.Reservation.IsObservation)
            throw new InvalidDataException("A non-freezing source cannot prepare a mutating Map participant.");
        PrepareBusinessTransferDestination(action.Actor, view, request);
        action.Reservation.Inspect(() =>
        {
            if (action.Actor.AssetView.AssetRevision != request.Facts.BeforeAssetRevision)
                throw new InvalidDataException("Game business source asset revision changed before common preparation.");
            action.Actor.Scene.Definition.World.ValidateMapBusinessChange(action.Actor.Lease, view.SceneChange);
            ValidateBusinessCapabilities(action.Actor, view);
            ValidateSelfItem(action.Actor, view);
            ValidateWeaponClassEffects(action.Actor, view);
            ValidateEidolon(action.Actor, view);
            _ = ProgressFollowerSource(view.Profile);
            ValidateSceneEventStep(action.Actor, view);
            if (view.SceneChange?.StartItemCast is { ToolTarget: { } target } starting)
            {
                var authority = request.Facts.ToolTarget
                    ?? throw new InvalidDataException("Tool preparation has no retained Map target source.");
                if (starting.StartOperationId != request.OperationId || target.ActorId != authority.Target.ActorId
                    || target.Incarnation != authority.Incarnation)
                    throw new InvalidDataException("Tool preparation changed its original target identity.");
                action.Actor.Scene.Definition.World.ValidateMapTargetTool(request.OperationId, action.Actor.Lease,
                    gameplay!.ItemUse.LookupTargetTool(starting.TemplateId).Definition
                        ?? throw new InvalidDataException("Tool preparation resource is unavailable."), authority);
            }
            if (view.SceneChange?.ToolRemoval is { } tool)
                action.Actor.Scene.Definition.World.ValidateMapTargetTool(request.OperationId, action.Actor.Lease,
                    gameplay!.ItemUse.LookupTargetTool(tool.TemplateId).Definition
                        ?? throw new InvalidDataException("Tool resource is unavailable."), tool.Authority);
            return true;
        });
        PrepareActionValue(action, view);
    }
    public void FinalizeGameBusiness(Guid root) => FinalizeAction(root);
    public Task ReleaseGameBusinessAsync(Guid root) => ReleaseActionAsync(root);
    public void AbortGameBusiness(Guid root) => AbortAction(root);

    private void StartBusinessRecovery(ActorEntry actor)
    {
        if (actor.Retiring || actor.Transfer is not null || actor.RecoveryWork is { IsCompleted: false } || actor.SubmitBusiness is null
            || !(actor.Recovery.Effects.Any(value => value.NextTickUtcMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                || InventoryExpiryDue(actor) || actor.ItemCast is not null
                || actor.Scene.Definition.World.HasMapEidolonRetirements(actor.Lease)
                || actor.Scene.Definition.World.HasMapSkillSourceChanges(actor.Lease))) return;
        actor.RecoveryWork = ObserveBusinessRecoveryAsync(actor);
    }
    private async Task ObserveBusinessRecoveryAsync(ActorEntry actor)
    {
        await Task.Yield();
        try
        {
            if (await CancelInvalidItemCastAsync(actor).ConfigureAwait(false)) return;
            if (await AdvanceSelfItemCastPhaseAsync(actor).ConfigureAwait(false)) return;
            var cast = actor.ItemCast;
            if (cast is not null && cast.CompleteUtcMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                await ExecuteGameBusinessAsync(actor, 0, cast.OriginalPlaintext, MapGameBusinessSourceKind.ItemCastCompletion).ConfigureAwait(false);
            else if (InventoryExpiryDue(actor) || actor.Recovery.Effects.Any(value => value.NextTickUtcMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                || actor.Scene.Definition.World.HasMapEidolonRetirements(actor.Lease)
                || actor.Scene.Definition.World.HasMapSkillSourceChanges(actor.Lease))
                await ExecuteGameBusinessAsync(actor, 0, [], MapGameBusinessSourceKind.RecoveryTick).ConfigureAwait(false);
        }
        catch (Exception error) { log($"Map business recovery retained: {actor.Admission.Actor}: {error.Message}"); throw; }
    }

    private static bool InventoryExpiryDue(ActorEntry actor) => actor.AssetView.NextInventoryExpiryUtcSeconds is > 0
        && actor.AssetView.NextInventoryExpiryUtcSeconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}
