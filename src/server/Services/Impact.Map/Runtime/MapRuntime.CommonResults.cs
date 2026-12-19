using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Service.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed class ActionEntry(ActorEntry actor, SceneMapActionReservation reservation,
        MapAssetCostRequest? cost, Action<MapAssetView> install)
    {
        internal ActorEntry Actor { get; } = actor;
        internal SceneMapActionReservation Reservation { get; } = reservation;
        internal MapAssetCostRequest? Cost { get; } = cost;
        internal Action<MapAssetView> Install { get; } = install;
        internal MapAssetView? Prepared;
        internal MapAssetUpdate? Increment;
        internal string? OriginalProposedViewHash;
        internal string? LocalCompletionHash;
        internal int LocalCompletionFailureLogged;
        internal InventorySnapshot BeforeInventory { get; } = actor.AssetView.EquipmentView;
        internal long InputPrefix { get; } = (actor.Output as IMapPublicationContext)?.CurrentInputPrefix ?? 0;
        internal CommonCompletionProof? Completion;
        internal MapGameBusinessRequest? Business;
        internal bool Finalized, Released, Aborted;
    }
    private readonly ConcurrentDictionary<Guid, ActionEntry> actions = new();
    private readonly MapGroundAuthority ground = new();

    public void RecordCommonCompletion(SceneActorIdentity identity, CommonCompletionProof proof, Guid? actionOperationId = null)
    {
        var actor = RequireActor(identity);
        var root = proof.Finalize.Commit.Plan.Identity;
        if (root.Actor != identity || root.Owner != actor.Seed.Owner)
            throw new InvalidDataException("Map publication proof differs from its actual owner/actor.");
        actor.Completion = proof;
        if (actions.TryGetValue(actionOperationId ?? root.OperationId, out var action))
        {
            if (action.Actor != actor || actionOperationId is { } original && action.Cost is { } cost && cost.OperationId != original)
                throw new InvalidDataException("Map publication changed its original retained action.");
            action.Completion = proof;
        }
    }

    public void PrepareCostResult(MapAssetCostRequest request, MapAssetView view)
    {
        if (!actions.TryGetValue(request.OperationId, out var action) || action.Cost != request
            || action.Actor.Seed.Owner != request.Owner || action.Actor.Admission.Actor != request.Actor
            || request.BeforeAssetRevision != action.Actor.AssetView.AssetRevision || view.AssetRevision < request.BeforeAssetRevision)
            throw new InvalidDataException("Map cost lacks its exact qualified original action and immutable asset view.");
        if (request.Kind == MapAssetCostKind.PickUp) ground.ValidateClaim(request);
        PrepareActionValue(action, view);
    }
    public void PrepareCostResult(CommonOperationIdentity identity, MapAssetCostRequest request, MapAssetUpdate update)
    {
        if (!actions.TryGetValue(request.OperationId, out var action)) throw new InvalidDataException("Map original cost is unknown.");
        var view = ResolveIncrement(action, identity, update);
        PrepareCostResult(request, view);
    }
    public void PrepareNaturalResult(CommonOperationIdentity identity, MapNaturalDeath natural, MapAssetUpdate update)
    {
        var actor = RequireActor(identity.Actor);
        var view = actions.TryGetValue(identity.OperationId, out var action) ? ResolveIncrement(action, identity, update)
            : MapAssetProjection.ApplyUpdate(actor.AssetView, actor.ProjectionRevision, identity, update);
        PrepareNaturalResult(identity, natural, view);
        actions[identity.OperationId].Increment = update;
    }
    private static MapAssetView ResolveIncrement(ActionEntry action, CommonOperationIdentity identity, MapAssetUpdate update)
    {
        if (identity.Actor != action.Actor.Admission.Actor || identity.Owner != action.Actor.Seed.Owner)
            throw new InvalidDataException("Map increment belongs to another retained actor action.");
        if (action.Increment is { } retained)
        {
            if (ValueHash(retained) != ValueHash(update)) throw new InvalidDataException("Map increment changed on original-root replay.");
            if (action.Prepared is { } prepared) return prepared;
        }
        var view = MapAssetProjection.ApplyUpdate(action.Actor.AssetView, action.Actor.ProjectionRevision, identity, update);
        action.Increment = update;
        return view;
    }
    public void PrepareNaturalResult(CommonOperationIdentity identity, MapNaturalDeath natural, MapAssetView view)
    {
        actions.TryGetValue(identity.OperationId, out var action);
        try
        {
        var actor = RequireActor(identity.Actor);
        if (natural.RewardOwner != identity.Owner || natural.Scene != identity.Actor.Scene
            || !actor.Scene.Events.Read(0).Any(value => value.SourceId == natural.SourceId && value.Sequence == natural.Sequence
                && value.OwnerSequence == natural.OwnerSequence && value.Scene == natural.Scene
                && ValueHash(value with { FixedDrops = [] }) == ValueHash(natural with { FixedDrops = [] })))
            throw new InvalidDataException("Map reward preparation did not retain the actual original natural source.");
        if (action is null)
        {
            var reservation = actor.Scene.Definition.World.TryReserveMapAction(identity.OperationId, actor.Lease, [], requiresAlive: false)
                ?? throw new IOException("Map reward owner has a real conflicting action; retry the original source later.");
            action = new(actor, reservation, null, assets => InstallProfile(actor, assets));
            if (!actions.TryAdd(identity.OperationId, action)) { reservation.AbortBeforeCommit(); action = actions[identity.OperationId]; }
        }
        PrepareActionValue(action, view);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException)
        {
            // The negative preparation states whether this invocation created
            // the real local reservation. Absence alone is never an Abort proof.
            throw new MapNaturalPreparationRejectedException(identity.OperationId, action is not null, error);
        }
    }
    private void PrepareActionValue(ActionEntry action, MapAssetView view)
    {
        var originalHash = ValueHash(view);
        if (action.OriginalProposedViewHash is { } fixedHash && fixedHash != originalHash)
            throw new InvalidDataException("Map proposed result changed on replay.");
        action.OriginalProposedViewHash ??= originalHash;
        if (action.Prepared is not null)
        {
            return;
        }
        view = FreezeView(view);
        if (view.Appearance is null && action.Actor.AssetView.Appearance is not null)
            view = view with { Appearance = action.Actor.AssetView.Appearance };
        action.Actor.Scene.Definition.World.RetainMapSceneEventProductionAllowance(action.Reservation,
            view.SceneEventProductionAllowance);
        if (view.RegisteredSkills is null && gameplay is not null)
            view = view with { RegisteredSkills = gameplay.Skills.GetLevelAbilities(view.Profile,
                action.Actor.AssetView.RegisteredSkills?.Keys ?? action.Actor.Seed.RegisteredSkills.Keys)
                .ToDictionary(value => value.SkillId, value => (ushort)value.RawValue) };
        // Compile the canonical result outside all shared protocol metadata
        // gates. The reservation freezes only the actual participants.
        action.Reservation.Inspect(() => ProjectEquipment(action.Actor, view));
        ground.PrepareProjection(action.Reservation.OperationId, action.Actor.Admission.Actor.Scene, view);
        PrepareMountEquipment(action, view);
        action.Prepared = view;
    }
    public void FinalizeCost(Guid operation) => FinalizeAction(operation);
    public void FinalizeNaturalResult(Guid operation) => FinalizeAction(operation);
    private void FinalizeAction(Guid operation)
    {
        if (!actions.TryGetValue(operation, out var action) || action.Prepared is null)
            throw new InvalidDataException("Map has no exact compiled action result for Finalize.");
        if (action.Finalized) return;
        action.Reservation.Install(() =>
        {
            if (mountEquipmentCuts.TryGetValue(action, out var beforeMount))
                action.Actor.Scene.Definition.World.ValidateMapMountEquipment(beforeMount);
            action.Install(action.Prepared);
            if (mountEquipmentCuts.TryGetValue(action, out var mount))
                action.Actor.Scene.Definition.World.InstallMapMountEquipment(mount);
            ground.Install(operation, action.Actor.Admission.Actor.Scene, action.Prepared);
            action.Actor.AssetView = action.Prepared;
            if (action.Increment is { } increment) action.Actor.ProjectionRevision = increment.ProjectionRevision;
            return true;
        });
        action.Finalized = true;
    }
    public Task ReleaseCostAsync(Guid operation) => ReleaseActionAsync(operation);
    public Task ReleaseNaturalResultAsync(Guid operation) => ReleaseActionAsync(operation);
    private async Task ReleaseActionAsync(Guid operation)
    {
        if (!actions.TryGetValue(operation, out var action) || !action.Finalized)
            throw new InvalidDataException("Map cannot release an uninstalled or unknown joint result.");
        if (action.Released) return;
        if (action.Completion is null) throw new InvalidDataException("Map release lacks its actual common completion proof.");
        if (action.Actor.Output is { IsClosed: false } output && output is IMapPublicationContext publication)
        {
            var view = action.Prepared!;
            var attributes = action.Reservation.Inspect(() =>
                action.Actor.Scene.Definition.World.ReadPlayerAttributes(action.Actor.Lease));
            var profile = action.Reservation.Inspect(() => action.Actor.Scene.Definition.World.TryReadPlayerState(action.Actor.Lease, out var player, out _)
                && player.Attributes?.Core?.PanelProfile is { } compiled
                    ? compiled with { CurrentHp = player.CurrentHp } : ProjectEquipment(action.Actor, view).Profile);
            var frames = action.Business is null && action.Increment is null
                ? InventoryStatePublisher.Prepare(action.BeforeInventory, view.EquipmentView, gameplay!.Items).ToList()
                : view.BusinessFrames.ToList();
            if (action.Business is null) frames.AddRange(view.QuestFrames);
            if (action.Business is not null) frames.AddRange(BusinessCapabilityFrames(action));
            if (action.Business is not null) frames.AddRange(SelfItemBusinessFrames(action));
            if (action.Actor.View is null || attributes?.Core?.PanelProfile is null)
                frames.AddRange(PlayerDerivedStatsPublisher.Prepare(action.Actor.Lease.ActorId, profile,
                    attributes?.Core?.PanelProfile is not null ? attributes : null));
            // Enqueue the fixed native group before revealing the installed
            // actor/ground image to AOI. Socket acknowledgement owns no scene
            // or common metadata gate and cannot roll back this completed root.
            void Enqueue(IReadOnlyList<byte[]> group)
            {
                if (view.SceneChange?.ItemBuffs is { } buffs)
                {
                    var owner = new CombatEffectEntity(action.Actor.Lease.ActorId, action.Actor.Lease.Token);
                    var sceneElapsed = action.Reservation.Inspect(() => action.Actor.Scene.Definition.World.ReadSceneElapsed());
                    action.Actor.Buffs.EnqueueItemRecovery(buffs, owner,
                        BuffDisplayTime.FromUtcMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), sceneElapsed),
                        buffFrames => publication.EnqueueCommonResult(action.InputPrefix,
                            action.Completion, group.Concat(buffFrames).ToArray()));
                }
                else publication.EnqueueCommonResult(action.InputPrefix, action.Completion, group);
            }
            if (action.Actor.View is { } sceneView) await sceneView.EnqueueCommittedResultAsync(profile, frames, Enqueue,
                view.SceneChange?.RecoveryTicks, attributes).ConfigureAwait(false);
            else Enqueue(frames);
        }
        if (action.Prepared?.SceneChange?.Transfer is { } transfer)
            action.Reservation.Inspect(() =>
            {
                if (action.Actor.Transfer is { } previous && previous != transfer
                    || !action.Actor.Scene.Definition.World.FreezeMapPlayerRetirement(action.Actor.Lease))
                    throw new InvalidDataException("Completed transfer cannot freeze its original still-owned source actor.");
                action.Actor.Transfer = transfer;
                return true;
            });
        action.Reservation.ConfirmCompletion(); ground.ReleaseProjection(operation);
        if (action.Cost?.Kind == MapAssetCostKind.PickUp) ground.ReleaseClaim(operation, true);
        action.Released = true;
    }
    public void AbortCost(Guid operation) => AbortAction(operation);
    public void AbortNaturalResult(Guid operation, bool allowMissingBeforePreparation = false)
    {
        if (allowMissingBeforePreparation)
        {
            if (actions.ContainsKey(operation)) throw new InvalidDataException("Confirmed no-reservation preparation contradicts a real Map action.");
            return;
        }
        AbortAction(operation);
    }
    private void AbortAction(Guid operation)
    {
        if (!actions.TryGetValue(operation, out var action)) throw new InvalidDataException("Map original action is unknown.");
        action.Reservation.AbortBeforeCommit(); ground.AbortProjection(operation);
        if (action.Cost?.Kind == MapAssetCostKind.PickUp) ground.ReleaseClaim(operation, false);
        action.Aborted = true;
    }
    private void AcceptRejectedCost(MapAssetCostRequest request, MapAssetCostResult result)
    {
        if (result.OperationId != request.OperationId || result.Accepted || !actions.TryGetValue(request.OperationId, out var action))
            throw new InvalidDataException("Map rejected acknowledgement changed its original action.");
        if (action.Aborted) return;
        if (!result.RejectedBeforeAdmission)
            throw new InvalidDataException("Map rejection has no certain pre-admission rejection or actual joint Abort.");
        AbortAction(request.OperationId);
    }
    private void InstallProfile(ActorEntry actor, MapAssetView view)
    {
        InstallProgressFollower(actor, view);
        if (MapAssetProjection.CombatInputsEqual(actor.AssetView, view)) return;
        var projected = ProjectEquipment(actor, view);
        actor.Scene.Definition.World.InstallMapAssetProfile(actor.Lease, projected.Profile,
            projected.Capability is { } main ? Impact.Server.Persistence.ClientData.ClientMainWeaponCatalog.ComposeSkillAttacker(main) : null);
        actor.Scene.Definition.World.SynchronizePlayerProfession(actor.Lease, projected.Profile.ClassMask | projected.Profile.SecondaryClassMask);
        ReconcileQuestTransportBenefit(actor, projected.Profile);
    }
    private MapAssetView FreezeView(MapAssetView view)
        => gameplay is { } catalogs ? catalogs.FreezeTransferredAssetView(view)
            : view.EquipmentEvents.Count == 0 ? MapAssetProjection.Freeze(view)
            : throw new InvalidDataException("Map equipment events require the current canonical gameplay catalogs.");
    private static string ValueHash<T>(T value) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        Impact.Persistence.Contracts.ArchiveJson.Canonicalize(Impact.Persistence.Contracts.ArchiveJson.ToElement(value)))).ToLowerInvariant();
    private PlayerWeaponResourceReceipt ProjectEquipment(ActorEntry actor, MapAssetView? view = null,
        float? activePercent = null, uint? currentHp = null)
    {
        if (gameplay is null) throw new InvalidDataException("Map gameplay catalog composition has not been installed.");
        view ??= actor.AssetView;
        var percent = activePercent ?? actor.Scene.Definition.World.PlayerFuryAttackPercent(actor.Lease);
        if (!float.IsFinite(percent) || percent is < 0 or > 100)
            throw new InvalidDataException("Map Fury percentage is outside the qualified composition range.");
        PlayerWeaponResourceReceipt compiled;
        lock (actor.CombatProjectionGate)
        {
            compiled = actor.CombatProjections.LastOrDefault(value => value.Fury == percent
                && MapAssetProjection.CombatInputsEqual(value.View, view)).Receipt!;
            if (compiled is null)
            {
                var activeProjection = actor.CombatProjections.LastOrDefault(value => value.Fury == percent
                    && MapAssetProjection.AttributeInputsEqual(value.View, view)).Receipt;
                compiled = CompileTransferredEquipment(actor, view, percent, activeProjection);
                actor.CombatProjections.Add((view, percent, compiled));
                if (actor.CombatProjections.Count > 4) actor.CombatProjections.RemoveAt(0);
            }
        }
        // HP is deliberately absent from the cache key: it belongs to Map and
        // is rebound on every read. Buff expiry stays in the live factory; this
        // cache only describes immutable Game sources plus the explicit Fury rate.
        var hp = currentHp ?? (actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _)
            ? player.CurrentHp : actor.Seed.CurrentHp);
        var profile = compiled.Profile with { CurrentHp = Math.Min(hp, compiled.Profile.MaxHp) };
        return compiled with { Profile = profile,
            Capability = compiled.Capability is { } main ? main with { Profile = profile } : null,
            UnarmedCapability = compiled.UnarmedCapability is { } empty ? empty with { Profile = profile } : null };
    }

    private PlayerWeaponResourceReceipt CompileTransferredEquipment(ActorEntry actor, MapAssetView view, float percent,
        PlayerWeaponResourceReceipt? activeProjection = null)
    {
        var catalogs = gameplay!;
        var plan = view.Profile.AttributeBuildPlan
            ?? throw new InvalidDataException("Map combat requires its Game-qualified permanent attribute baseline.");
        var identity = PlayerCombatEquipmentProjection.QualifyTransferredIdentity(catalogs.Weapons, catalogs.EquipmentCombos,
            view.Profile, view.EquipmentView, actor.Seed.Owner.Key.CharacterId, plan);
        return PlayerCombatEquipmentProjection.ComposeQualified(view.Profile, view.EquipmentView, plan, identity,
            new(percent, 0, 0, 0, 0, 0), actor.Lease.ActorId, catalogs.Weapons.GetDefaultOrdinaryRange(),
            activeProjection: activeProjection);
    }
}

public sealed class MapNaturalPreparationRejectedException(Guid operation, bool reservationCreated, Exception cause)
    : IOException("Map natural preparation was explicitly rejected: " + cause.Message, cause)
{
    public Guid OperationId { get; } = operation;
    public bool ReservationCreated { get; } = reservationCreated;
}
