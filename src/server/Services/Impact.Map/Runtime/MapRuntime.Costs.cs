using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private async Task<bool> ExecuteQualifiedSkillAsync(ActorEntry actor, QualifiedTargetSkill qualification,
        Func<(QualifiedTargetSkill? Qualification, string? Diagnostic)> requalify,
        TargetedSkillRequest request, IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        var operation = Guid.NewGuid();
        var inputPrefix = (output as IMapPublicationContext)?.CurrentInputPrefix ?? 0;
        SceneMapActionReservation? reservation;
        var qualificationAttempts = 0;
        while (true)
        {
            var participants = SceneActionParticipants(actor, qualification.Target, qualification.Profile);
            reservation = world.TryReserveMapAction(operation, actor.Lease, participants, out var pending);
            if (reservation is null)
            {
                if (pending.Count == 0)
                {
                    log($"Map skill admission refused: character={actor.Seed.Owner.Key.CharacterId}; skill={request.SkillId}; phase=reservation; reason=participant-unavailable.");
                    return false;
                }
                // These are original results for actual participants, never a
                // map-wide batch or a storage barrier. Common completion may
                // need this role's Commands, so retain only the native input's
                // ordering/dependency slot while awaiting their real closure.
                actor.Commands.Release();
                try { await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false); }
                finally { await actor.Commands.WaitAsync(CancellationToken.None).ConfigureAwait(false); }
                if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null)
                    return false;
                var next = requalify();
                if (next.Qualification is null)
                {
                    log($"Map skill admission refused: character={actor.Seed.Owner.Key.CharacterId}; skill={request.SkillId}; phase=requalification; reason={next.Diagnostic}.");
                    return false;
                }
                qualification = next.Qualification;
                continue;
            }
            try
            {
                var fresh = reservation.Inspect(requalify);
                if (fresh.Qualification is null)
                {
                    log($"Map skill admission refused: character={actor.Seed.Owner.Key.CharacterId}; skill={request.SkillId}; phase=requalification; reason={fresh.Diagnostic}.");
                    reservation.AbortBeforeCommit(); return false;
                }
                qualification = fresh.Qualification;
                var actual = reservation.Inspect(() => SceneActionParticipants(actor, qualification.Target, qualification.Profile)
                    .Append(new(actor.Lease.ActorId, actor.Lease.Token)).ToHashSet());
                if (actual.SetEquals(reservation.Participants)) break;
                // Team/pet membership can change before reservation discovery.
                // A fresh descriptor may never expand a capability it does not
                // own. Release the unused root and discover the same input anew.
                reservation.AbortBeforeCommit();
                if (++qualificationAttempts < 4) continue;
                log($"Map skill admission refused: character={actor.Seed.Owner.Key.CharacterId}; skill={request.SkillId}; phase=requalification; reason=participant-set-changed.");
                return false;
            }
            catch { reservation.AbortBeforeCommit(); throw; }
        }
        var target = qualification.Target; var targetProfile = qualification.TargetProfile;
        var profile = qualification.Profile; var furyDelta = qualification.FuryDelta;
        ScenePlayerTargetSkillError? preflightError;
        try { preflightError = world.PreflightMapTargetSkill(reservation, target, targetProfile?.Attributes, profile, furyDelta); }
        catch
        {
            // This boundary has not entered Install or submitted a Game cost.
            // Preserve unexpected diagnostics while settling the unused root.
            reservation.AbortBeforeCommit();
            throw;
        }
        if (preflightError is not null)
        {
            log($"Map skill admission refused: character={actor.Seed.Owner.Key.CharacterId}; skill={profile.Definition.SkillId}; "
                + $"phase=preflight; operation={operation:N}; ownerEpoch={actor.Seed.Owner.Epoch}; inputPrefix={inputPrefix}; reason={preflightError}.");
            reservation.AbortBeforeCommit(); return false;
        }
        var equipment = reservation.Inspect(() => ProjectEquipment(actor));
        var weapon = equipment.Capability;
        if (!ClientMainWeaponCatalog.TryComposeSkillSource(equipment, profile.Definition, out _, out _))
        { reservation.AbortBeforeCommit(); return false; }
        var item = uint.TryParse(profile.Definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var required) ? required : 0;
        ScenePlayerTargetSkillPlan? installed = null;
        var wear = new DeferredWear(this, actor, target?.Actor.ActorId ?? actor.Lease.ActorId,
            profile.Definition.WeaponMask, () => installed?.CastId ?? 0);
        void Install(MapAssetView view)
        {
            InstallProfile(actor, view);
            if (actor.Retiring) return;
            var projection = ProjectEquipment(actor, view);
            if (!ClientMainWeaponCatalog.TryComposeSkillSource(projection, profile.Definition, out var attacker, out var cache))
                throw new InvalidDataException("Finalized Map skill equipment source is unavailable.");
            var executable = profile with { SourceCache = cache, Attacker = attacker };
            ScenePlayerSkillResourceCommit Accept() => new(true, projection.Profile,
                attacker, cache);
            var error = target is null
                ? world.TryBeginPlayerCenteredSkill(actor.Lease, executable, Accept, out installed, furyDelta,
                    impactObservationCommit: profile.Definition.IsSelfEffectCast ? null : wear.Resolve)
                : world.TryBeginPlayerTargetSkill(actor.Lease, target, targetProfile!.Attributes, executable,
                    Accept, out installed, furyDelta, impactObservationCommit: wear.Resolve);
            if (error is not null) throw new InvalidDataException($"Prepared Map skill failed its fixed Finalize: {error}; "
                + $"operation={operation:N}; character={actor.Seed.Owner.Key.CharacterId}; ownerEpoch={actor.Seed.Owner.Epoch}; "
                + $"inputPrefix={inputPrefix}; skill={profile.Definition.SkillId}; requiredItem={item}. "
                + "Installation is already entered; its original outcome remains retained and cannot be changed to Abort.");
        }
        if (item == 0)
        {
            reservation.Install(() => { Install(actor.AssetView); return true; });
            reservation.ConfirmCompletion();
        }
        else
        {
            var cost = FixedCost(new(operation, actor.Seed.Owner, actor.Admission.Actor, actor.AssetView.AssetRevision,
                MapAssetCostKind.CastItem, item, 1, weapon!.Weapon.InstanceId, weapon.Weapon.Durability,
                0, profile.Definition.WeaponMask, reservation.BeforeSource.CurrentHp, string.Empty)
            { SkillId = request.SkillId, TargetActorId = request.TargetActorId, OwnerCostSequence = Interlocked.Increment(ref actor.CostSequence) });
            var action = new ActionEntry(actor, reservation, cost, Install);
            if (!actions.TryAdd(operation, action)) throw new InvalidDataException("Map action root collision.");
            var result = await StartCost(actor, cost).WaitAsync(cancellationToken);
            if (!result.Accepted) { AcceptRejectedCost(cost, result); return false; }
            RequireCostCompletion(cost, result);
            using var publication = (output as IMapPublicationContext)?.BindCommonCompletion(result.Completion!);
        }
        await actor.View!.RefreshAsync(output, cancellationToken);
        return true;
    }

    private IReadOnlyList<CombatEffectEntity> SceneActionParticipants(ActorEntry actor,
        SceneBiologyCombatTarget? target, ScenePlayerTargetSkillProfile profile)
        => actor.Scene.Definition.World.MapSkillAcceptanceParticipants(actor.Lease, target, profile);

    private sealed record QualifiedOrdinaryAttack(SceneBiologyCombatTarget Target,
        SceneBiologyPlayerCombatProfile TargetProfile, ScenePlayerOrdinaryAttackProfile Profile,
        MainWeaponCombatCapability? MainWeapon);

    private QualifiedOrdinaryAttack? QualifyOrdinaryAttack(ActorEntry actor, OrdinaryAttackRequest request,
        ScenePlayerLease originalSource, bool targetVisible, SceneBiologyCombatTarget? originalTarget, out string? reason)
    {
        reason = null;
        var world = actor.Scene.Definition.World;
        if (request.Mode != 0) { reason = "ordinary-mode-unqualified"; return null; }
        if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null || actor.Lease != originalSource)
        { reason = "source-entry-or-original-lease-unavailable"; return null; }
        if (!world.TryReadPlayerState(originalSource, out var player, out _) || !player.IsAlive)
        { reason = "source-dead-or-original-lease-unavailable"; return null; }
        var catalogs = gameplay;
        if (catalogs is null) { reason = "ordinary-gameplay-catalog-unavailable"; return null; }
        if (!targetVisible) { reason = "target-not-live-published-visible"; return null; }
        if (!world.TryGetBiologyCombatTarget(originalSource, request.TargetActorId, out var target) || target is null)
        { reason = "target-not-live-offensive-biology"; return null; }
        if (originalTarget is not null && (target.Actor.ActorId != originalTarget.Actor.ActorId
            || target.Incarnation != originalTarget.Incarnation))
        { reason = "original-target-incarnation-changed"; return null; }
        if (!actor.Scene.Definition.CombatProfiles.TryGetValue(target.Actor.BiologyId, out var targetProfile))
        { reason = "target-combat-profile-unavailable"; return null; }
        if (targetProfile.BodyRadius is not { } radius || !float.IsFinite(radius) || radius < 0)
        { reason = "target-body-radius-unqualified"; return null; }
        var projection = ProjectEquipment(actor);
        var main = projection.Capability;
        var unarmed = projection.UnarmedCapability;
        ScenePlayerOrdinaryAttackProfile? profile;
        var appearanceBytes = (actor.AssetView.Appearance ?? actor.Seed.Appearance).ToBytes();
        var qualified = main is not null
            ? catalogs.Ordinary.TryCreateQualified(projection.Profile, appearanceBytes, main.Attacker, main.SourceCache,
                main.ActionId, main.EffectiveBaseRange, actor.Scene.Definition.Policy.PlayerAiRadius, radius, out profile, out reason)
            : unarmed is not null
                ? catalogs.Ordinary.TryCreateQualified(projection.Profile, appearanceBytes, unarmed.Attacker, unarmed.SourceCache,
                    unarmed.ActionId, unarmed.EffectiveBaseRange, actor.Scene.Definition.Policy.PlayerAiRadius, radius, out profile, out reason)
                : catalogs.Ordinary.TryCreate(projection.Profile, appearanceBytes, actor.AssetView.EquipmentView,
                    actor.Scene.Definition.Policy.PlayerAiRadius, radius, out profile, out reason);
        if (!qualified || profile is null) { reason ??= "ordinary-profile-unavailable"; return null; }
        return new(target, targetProfile, profile, main);
    }

    private async Task HandleOrdinaryAsync(ActorEntry actor, OrdinaryAttackRequest request, IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        if (request.Mode == 2 && request.TargetActorId == 0) { world.CancelPlayerOrdinaryAttack(actor.Lease); return; }
        var operation = Guid.NewGuid();
        var originalSource = actor.Lease;
        void Diagnostic(string phase, string reason, string status = "refused") => log($"Map ordinary admission {status}: character={actor.Seed.Owner.Key.CharacterId}; "
            + $"target=0x{request.TargetActorId:X8}; operation={operation:N}; phase={phase}; reason={reason}.");
        async Task Refuse(string phase, string? reason)
        {
            Diagnostic(phase, reason ?? "ordinary-qualification-unavailable");
            await output.SendAsync(RequestFailurePackets.Failure(CombatRequests.OrdinaryAttackMessage), cancellationToken);
        }
        if (request.Mode != 0) { await Refuse("qualification", "ordinary-mode-unqualified"); return; }
        if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null || actor.Lease != originalSource)
        { await Refuse("qualification", "source-entry-or-original-lease-unavailable"); return; }
        if (actor.View is not { } initialView) { await Refuse("qualification", "source-view-unavailable"); return; }
        var targetVisible = await initialView.IsVisibleAsync(request.TargetActorId, cancellationToken);
        var qualification = QualifyOrdinaryAttack(actor, request, originalSource, targetVisible, null, out var reason);
        if (qualification is null) { await Refuse("qualification", reason); return; }
        var originalTarget = qualification.Target;
        SceneMapActionReservation? reservation;
        var qualificationAttempts = 0;
        while (true)
        {
            var participants = world.MapOrdinaryTriggerParticipants(originalSource, qualification.Target);
            reservation = world.TryReserveMapAction(operation, originalSource, participants, out var pending);
            if (reservation is null)
            {
                if (pending.Count == 0)
                {
                    await Refuse("reservation", "participant-unavailable-without-pending-completion");
                    return;
                }
                log($"Map ordinary admission pending: character={actor.Seed.Owner.Key.CharacterId}; target=0x{request.TargetActorId:X8}; "
                    + $"operation={operation:N}; phase=reservation; reason=participant-completion-pending; count={pending.Count}.");
                // Await only the actual roots owning these exact participants.
                // Their common cost completion may need this owner's Commands;
                // retain the native input ordering slot, not this semaphore.
                actor.Commands.Release();
                try { await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false); }
                catch (Exception error)
                {
                    Diagnostic("participant-completion", $"original-pending-closure-failed/{error.GetType().Name}", "faulted");
                    throw;
                }
                finally { await actor.Commands.WaitAsync(CancellationToken.None).ConfigureAwait(false); }
                if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null || actor.Lease != originalSource)
                { await Refuse("requalification-after-pending", "source-entry-or-original-lease-unavailable"); return; }
                if (actor.View is not { } resumedView)
                { await Refuse("requalification-after-pending", "source-view-unavailable"); return; }
                targetVisible = await resumedView.IsVisibleAsync(request.TargetActorId, cancellationToken);
                qualification = QualifyOrdinaryAttack(actor, request, originalSource, targetVisible, originalTarget, out reason);
                if (qualification is null) { await Refuse("requalification-after-pending", reason); return; }
                continue;
            }
            (QualifiedOrdinaryAttack? Qualification, string? Diagnostic) fresh;
            HashSet<CombatEffectEntity>? actual;
            try
            {
                // Rebuild the whole profile inside the reserved original
                // incarnations. A completed other-owner wear/effect result can
                // change cache, Fury or trigger participants before admission.
                fresh = reservation.Inspect(() =>
                {
                    var value = QualifyOrdinaryAttack(actor, request, originalSource, targetVisible, originalTarget, out var diagnostic);
                    return (Qualification: value, Diagnostic: diagnostic);
                });
                actual = fresh.Qualification is { } freshQualification
                    ? reservation.Inspect(() => world.MapOrdinaryTriggerParticipants(originalSource, freshQualification.Target)
                        .Append(new(originalSource.ActorId, originalSource.Token)).ToHashSet()) : null;
            }
            catch (Exception error)
            {
                reservation.AbortBeforeCommit();
                Diagnostic("reserved-requalification", $"qualification-exception/{error.GetType().Name}", "faulted");
                throw;
            }
            if (fresh.Qualification is null)
            {
                reservation.AbortBeforeCommit();
                await Refuse("reserved-requalification", fresh.Diagnostic);
                return;
            }
            qualification = fresh.Qualification;
            if (actual!.SetEquals(reservation.Participants)) break;
            reservation.AbortBeforeCommit();
            if (++qualificationAttempts < 4) continue;
            await Refuse("reserved-requalification", "participant-set-changed");
            return;
        }
        var target = qualification.Target;
        var targetProfile = qualification.TargetProfile;
        var profile = qualification.Profile;
        var main = qualification.MainWeapon;
        ScenePlayerOrdinaryAttackError? preflightError;
        try
        {
            preflightError = world.PreflightMapOrdinary(reservation, target, targetProfile.Attributes, profile);
        }
        catch (Exception error)
        {
            reservation.AbortBeforeCommit();
            Diagnostic("preflight", $"preflight-exception/{error.GetType().Name}", "faulted");
            throw;
        }
        if (preflightError is { } admissionError)
        {
            reservation.AbortBeforeCommit();
            await Refuse("preflight", admissionError.ToString());
            return;
        }
        SceneMapOrdinaryTrigger trigger;
        try { trigger = world.PrepareMapOrdinaryTrigger(reservation); }
        catch (IOException error)
        {
            reservation.AbortBeforeCommit();
            await Refuse("trigger-preparation", $"preparation-io/{error.Message}");
            return;
        }
        catch (Exception error)
        {
            reservation.AbortBeforeCommit();
            Diagnostic("trigger-preparation", $"preparation-exception/{error.GetType().Name}", "faulted");
            throw;
        }
        var roll = main is null ? 100 : Random.Shared.Next(100);
        void Install(MapAssetView assets)
        {
            world.CommitMapOrdinaryTrigger(trigger);
            // The prepared attack-trigger may kill the primary victim. This is
            // a successful effect-only action with no base attack or wear.
            if (trigger.KillsTarget(target.Actor.ActorId)) return;
            InstallProfile(actor, assets);
            if (actor.Retiring) return;
            var current = ProjectEquipment(actor, assets);
            var weapon = current.Capability;
            var empty = current.UnarmedCapability;
            var executable = profile! with { Attacker = weapon?.Attacker ?? empty?.Attacker ?? profile!.Attacker,
                SourceCache = weapon?.SourceCache ?? empty?.SourceCache ?? profile!.SourceCache };
            var error = world.TryBeginPlayerOrdinaryAttack(actor.Lease, target, targetProfile.Attributes, executable,
                () => new(true, current.Profile, Attacker: executable.Attacker, SourceCache: executable.SourceCache), out _,
                preparedTrigger: trigger);
            if (error is not null) throw new InvalidDataException($"Prepared Map ordinary action failed Finalize: {error}.");
        }
        if (trigger.KillsTarget(target.Actor.ActorId) || main is null || main.Weapon.Durability == 0 || roll >= actor.Seed.DurabilityDecrementPercent)
        {
            reservation.Install(() => { Install(actor.AssetView); return true; }); reservation.ConfirmCompletion();
        }
        else
        {
            var cost = FixedCost(new(operation, actor.Seed.Owner, actor.Admission.Actor, actor.AssetView.AssetRevision,
                MapAssetCostKind.WeaponWear, 0, 0, main.Weapon.InstanceId, main.Weapon.Durability, roll, 0,
                reservation.BeforeSource.CurrentHp, string.Empty) { TargetActorId = request.TargetActorId,
                    OwnerCostSequence = Interlocked.Increment(ref actor.CostSequence) });
            actions.TryAdd(operation, new(actor, reservation, cost, Install));
            var result = await StartCost(actor, cost).WaitAsync(cancellationToken);
            if (!result.Accepted)
            {
                AcceptRejectedCost(cost, result);
                Diagnostic("asset-cost", result.Diagnostic ?? "weapon-wear-cost-rejected");
                return;
            }
            RequireCostCompletion(cost, result);
            using var publication = (output as IMapPublicationContext)?.BindCommonCompletion(result.Completion!);
        }
        await actor.View!.RefreshAsync(output, cancellationToken);
    }

    private sealed class DeferredWear(MapRuntime owner, ActorEntry actor, uint target, uint mask, Func<uint> cast)
    {
        private Task<MapAssetCostResult>? pending;
        private MapAssetCostRequest? request;
        private int? roll;
        private InventorySnapshot? beforeInventory;
        internal ScenePlayerSkillResourceCommit Resolve(ScenePlayerImpactResourceInputs inputs)
        {
            if (inputs.Source != actor.Lease || inputs.CastId != cast() || inputs.Target.ActorId != target)
                throw new InvalidDataException("Impact resources changed their original cast phase or source.");
            var current = owner.ProjectEquipment(actor, activePercent: inputs.FuryAttackPercent, currentHp: inputs.CurrentHp);
            if (current.Capability is not { } weapon) return new(false, Detail: "Map first-impact weapon is unqualified.");
            roll ??= Random.Shared.Next(100);
            if (weapon.Weapon.Durability == 0 || roll >= actor.Seed.DurabilityDecrementPercent)
                return new(true, current.Profile, ClientMainWeaponCatalog.ComposeSkillAttacker(weapon), weapon.SourceCache);
            pending ??= RunAsync(weapon, inputs);
            if (!pending.IsCompleted) throw new SceneAssetDependencyPendingException();
            var result = pending.GetAwaiter().GetResult();
            if (!result.Accepted)
            {
                if (request is not null) owner.AcceptRejectedCost(request, result);
                return new(false, Detail: result.Diagnostic);
            }
            owner.RequireCostCompletion(request!, result);
            current = owner.ProjectEquipment(actor, activePercent: inputs.FuryAttackPercent, currentHp: inputs.CurrentHp);
            if (current.Capability is not { } installed) return new(false, Detail: "Map finalized impact weapon is unavailable.");
            return new(true, current.Profile, ClientMainWeaponCatalog.ComposeSkillAttacker(installed), installed.SourceCache,
                WeaponReceipt: current with { Before = beforeInventory!, DurabilityChanged = true });
        }
        private async Task<MapAssetCostResult> RunAsync(MainWeaponCombatCapability weapon, ScenePlayerImpactResourceInputs inputs)
        {
            await Task.Yield();
            var operation = Guid.NewGuid();
            var world = actor.Scene.Definition.World;
            var affected = inputs.Target.ActorId == actor.Lease.ActorId
                ? Array.Empty<CombatEffectEntity>() : new[] { inputs.Target };
            SceneMapActionReservation? reservation;
            while (true)
            {
                // Yielding alone does not prove the resource callback has left
                // its scope. Retry that real short reservation conflict, never
                // a dead/retired/replaced cast or target incarnation.
                if (!actor.Active || actor.Retiring || !world.IsPlayerSkillResourceActionCurrent(inputs.Source, inputs.CastId)
                    || !actor.AssetView.EquipmentView.Items.Contains(weapon.Weapon))
                    return new(operation, false, "Original impact source retired before cost admission.", null, null)
                        { RejectedBeforeAdmission = true };
                reservation = world.TryReserveMapAction(operation, actor.Lease, affected);
                if (reservation is not null) break;
                await Task.Delay(10).ConfigureAwait(false);
            }
            if (!reservation.Inspect(() => actor.Active && !actor.Retiring
                && world.IsPlayerSkillResourceActionCurrent(inputs.Source, inputs.CastId)
                && actor.AssetView.EquipmentView.Items.Contains(weapon.Weapon)))
            {
                reservation.AbortBeforeCommit();
                return new(operation, false, "Original impact source changed before cost admission.", null, null)
                    { RejectedBeforeAdmission = true };
            }
            beforeInventory = actor.AssetView.EquipmentView;
            request = FixedCost(new(operation, actor.Seed.Owner, actor.Admission.Actor, actor.AssetView.AssetRevision,
                MapAssetCostKind.WeaponWear, 0, 0, weapon.Weapon.InstanceId, weapon.Weapon.Durability, roll!.Value, mask,
                reservation.BeforeSource.CurrentHp, string.Empty) { CastId = cast(), TargetActorId = target,
                    OwnerCostSequence = Interlocked.Increment(ref actor.CostSequence) });
            owner.actions.TryAdd(operation, new(actor, reservation, request, view => owner.InstallProfile(actor, view)));
            return await owner.StartCost(actor, request).ConfigureAwait(false);
        }
    }
    private Task<MapAssetCostResult> StartCost(ActorEntry actor, MapAssetCostRequest request)
        => actor.Costs.GetOrAdd(request.OperationId, _ => assets.CommitCostAsync(request, CancellationToken.None));
    private static MapAssetCostRequest FixedCost(MapAssetCostRequest request)
        => request with { FixedRequestHash = ValueHash(request with { FixedRequestHash = string.Empty }) };
    private void RequireCostCompletion(MapAssetCostRequest request, MapAssetCostResult result)
    {
        if (result.OperationId != request.OperationId || !result.Accepted || result.Completion is null
            || result.Completion.Finalize.Commit.Plan.Identity.OperationId != request.OperationId
            || result.Completion.Finalize.Commit.Plan.Identity.Owner != request.Owner
            || result.Completion.Finalize.Commit.Plan.Identity.Actor != request.Actor
            || !actions.TryGetValue(request.OperationId, out var action) || action.Cost != request
            || !action.Finalized || !action.Released || action.Completion is null)
            throw new InvalidDataException("Map asset acknowledgement is not its exact joint completion.");
        MapCommonReleaseRequest.RequireSameCompletion(action.Completion, result.Completion);
    }
    private async Task PickUpAsync(ActorEntry actor, uint treasureActor, IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        if (!actor.VisibleGround.Contains(treasureActor) || !world.TryReadPlayerState(actor.Lease, out var player, out _) || !player.IsAlive)
        { await output.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), cancellationToken); return; }
        var operation = Guid.NewGuid();
        var claim = ground.PrepareClaim(operation, actor.Admission.Actor, actor.Seed.Owner, player.Position,
            treasureActor, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (claim is null) { await output.SendAsync(RequestFailurePackets.Failure(GroundTreasurePackets.PickUpMessage), cancellationToken); return; }
        var reservation = world.TryReserveMapAction(operation, actor.Lease, []);
        if (reservation is null) { ground.ReleaseClaim(operation, false); return; }
        var cost = FixedCost(new(operation, actor.Seed.Owner, actor.Admission.Actor, actor.AssetView.AssetRevision,
            MapAssetCostKind.PickUp, claim.Value.Treasure.Item.TemplateId, claim.Value.Treasure.Item.Quantity,
            0, 0, 0, 0, player.CurrentHp, string.Empty)
        { Treasure = claim.Value.Treasure, GroundIncarnation = claim.Value.Incarnation,
            OwnerCostSequence = Interlocked.Increment(ref actor.CostSequence) });
        actions.TryAdd(operation, new(actor, reservation, cost, view => InstallProfile(actor, view)));
        var result = await StartCost(actor, cost).WaitAsync(cancellationToken);
        if (!result.Accepted) { AcceptRejectedCost(cost, result); return; }
        RequireCostCompletion(cost, result);
        using var publication = (output as IMapPublicationContext)?.BindCommonCompletion(result.Completion!);
        await SynchronizeGroundAsync(actor, output, cancellationToken);
    }

    private async Task ReviveAsync(ActorEntry actor, uint mode, IGameConnection output, CancellationToken cancellationToken)
    {
        var world = actor.Scene.Definition.World;
        if (mode != PlayerRevivePackets.NearbyMode || gameplay is null || !world.TryReadPlayerState(actor.Lease, out var player, out _)
            || player.IsAlive || player.Death is null)
        { await output.SendAsync(RequestFailurePackets.Failure(PlayerRevivePackets.RequestMessage), cancellationToken); return; }
        var point = gameplay.Revive.Resolve(actor.AssetView.Profile, actor.Seed.MapClientId, world.Key);
        var operation = Guid.NewGuid();
        var reservation = world.TryReserveMapAction(operation, actor.Lease, [], requiresAlive: false);
        if (reservation is null) { await output.SendAsync(RequestFailurePackets.Failure(PlayerRevivePackets.RequestMessage), cancellationToken); return; }
        var dead = reservation.BeforeSource;
        if (dead.IsAlive || dead.Death != player.Death)
        { reservation.AbortBeforeCommit(); return; }
        var request = FixedCost(new(operation, actor.Seed.Owner, actor.Admission.Actor, actor.AssetView.AssetRevision,
            MapAssetCostKind.Revive, 0, 0, 0, 0, 0, 0, 0, string.Empty)
        { OwnerCostSequence = Interlocked.Increment(ref actor.CostSequence), RevivePoint = point, Death = dead.Death,
            ObservedMaxHp = dead.CommittedMaxHp ?? dead.MaxHp, ObservedLevel = dead.Level, CapturedUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        actions.TryAdd(operation, new(actor, reservation, request, view =>
        {
            if (!world.TryRevivePlayer(actor.Lease, point.Position, current =>
                current.Death == dead.Death && !current.IsAlive
                    ? new ScenePersistedHealth<bool>(true, 1, current.MaxHp, view.Profile with { CurrentHp = 1, MaxHp = current.MaxHp })
                    : throw new InvalidDataException("Map revive fixed dead incarnation changed."), out _))
                throw new InvalidDataException("Map prepared nearby revive could not install its fixed native result.");
            actor.Jumps = new();
        }));
        var result = await StartCost(actor, request).WaitAsync(cancellationToken);
        if (!result.Accepted) { AcceptRejectedCost(request, result); return; }
        RequireCostCompletion(request, result);
        using var publication = (output as IMapPublicationContext)?.BindCommonCompletion(result.Completion!);
        await actor.View!.RefreshAsync(output, cancellationToken);
    }
}
