using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private void RegisterInitializingActor(ActorEntry actor)
    {
        var seed = actor.Seed;
        var profile = actor.AssetView.Profile;
        PlayerCombatCacheSnapshot.TryCreate(profile, out var defense);
        PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense);
        var authority = ScenePlayerCombatAuthority.BufferedRuntimeAttributes(current => ObserveItemCastState(actor, current), () => { },
            () => actor.AssetView.Profile.EquipmentAttributeBaseline is not null
                || profile.Provenance == PlayerCombatCacheSnapshot.SupportedProfileProvenance);
        authority.MemoryOwnedCombatResources = true;
        actor.Scene.Definition.World.RegisterPlayer(seed.ActorId, seed.Owner.Key.CharacterId, seed.Position,
            seed.CurrentHp, profile.MaxHp, profile.Level, defense, authority, offense,
            movementSpeed: CandidatePlayerMovement.Speed(profile.DerivedField64 * .01f, 0), attributeProfile: profile,
            preparedLeaseToken: actor.Admission.Actor.LeaseToken, preparedIncarnation: actor.Admission.Actor.Incarnation,
            initializingMapActor: true);
        actor.Scene.Definition.World.SetMapSceneEventProductionAllowance(actor.Lease,
            actor.AssetView.SceneEventProductionAllowance);
    }

    // This runs in the original common Prepare. The actor is an initializing
    // incarnation: AI, peer interest, scripts and clocks cannot consume it.
    // No new effect is installed or presented before the common decision.
    private void PrepareEntryPlayerEffects(ActorEntry actor)
    {
        if (actor.EntryEffectPlan is not { Source.EffectIds.Count: > 0 } plan || actor.EntryEffectCut is not null) return;
        if (actor.AdmissionPlayerPrepared)
            throw new InvalidDataException("Map entry effect preparation must settle its original failed root before retry.");
        var world = actor.Scene.Definition.World;
        var overlaps = plan.EffectFlags.Select(value => value.EffectId)
            .Intersect(actor.Seed.PersistentSceneBuffs.Select(value => value.EffectId)).ToArray();
        if (overlaps.Length != 0)
            throw new InvalidDataException($"map-entry-effects/map{plan.Source.MapClientId}: durable source overlap/{string.Join(',', overlaps)}");
        try { RegisterInitializingActor(actor); actor.AdmissionPlayerPrepared = true; }
        catch
        {
            // Registration can fail after inserting its exact initializing
            // incarnation (for example a bad permanent attribute plan). Keep
            // that real ownership visible to the unique negative Abort path.
            actor.AdmissionPlayerPrepared = world.TryReadPlayerState(actor.Lease, out _, out _);
            throw;
        }
        InitializeActorGameplay(actor, restorePersistentBuffs: false);
        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, gameplay!.TargetSkills,
            out var runtime, out var keys)) throw new InvalidDataException("Map entry effect runtime/participants unavailable.");
        var reservation = world.TryReserveMapAction(actor.Operation, actor.Lease, [], requiresAlive: false)
            ?? throw new IOException("Map entry effect owner has an actual conflicting source.");
        actor.EntryEffectReservation = reservation;
        actor.EntryEffectCut = reservation.Inspect(() =>
        {
            var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
            var applications = new List<CandidateCombatEffectApplication>();
            foreach (var restored in actor.Seed.PersistentSceneBuffs)
            {
                var duration = restored.DurationTenths < 0 ? restored.DurationTenths : actor.Seed.CapturedUtcMs > 0
                    ? checked((int)Math.Max(0, (actor.Seed.CapturedUtcMs + restored.DurationTenths * 100L
                        - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 100L)) : restored.DurationTenths;
                if (duration == 0) continue;
                applications.Add(new(restored.EffectId, self, self, restored.Level, restored.Stack, duration)
                    { RestoreWithoutOnce = restored.RestoreWithoutOnce, PersistSelfEffect = true });
            }
            var restoredIds = applications.Select(value => value.EffectId).Distinct().ToArray();
            // Explicit local entry policy: self source at the actual player
            // level, one stack, map lifetime. Original42 supplies no mode.
            applications.AddRange(plan.Source.EffectIds.Select(id => new CandidateCombatEffectApplication(id,
                self, self, actor.AssetView.Profile.Level, 1, -2)));
            foreach (var id in restoredIds)
                world.PrepareMapScriptEffectEvents(reservation, id, ignoreOtherMapEvents: true);
            foreach (var id in plan.Source.EffectIds.Distinct())
                world.PrepareMapScriptEffectEvents(reservation, id);
            var proposal = runtime!.PrepareBatch(applications, world.ReadSceneElapsed());
            if (!proposal.CanCommit || !proposal.Result.Accepted)
                throw new InvalidDataException($"map-entry-effects/map{plan.Source.MapClientId}: {proposal.Result.Reason ?? "complete batch unavailable"}");
            var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
                transition => keys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Current Node original43 player map source; explicit local candidate; common admission");
            world.RetainMapCombatEffectProduction(reservation, proposal);
            return world.PrepareMapEffectBatch(reservation, proposal, bindings, sceneEventsPersisted: false);
        });
        log($"Map node player-effects prepared: map={plan.Source.MapClientId}; source=original43/{plan.Source.SourceSha256}; "
            + $"roots={string.Join(',', plan.Source.EffectIds)}; policy={SceneMapPlayerEffectSource.Policy}; "
            + "rawFlagsRetainedWithoutNewSemantics=" + string.Join(',', plan.EffectFlags.Select(value => $"{value.EffectId}:0x{value.RawFlags:X}")));
    }

    private static void InstallEntryPlayerEffects(ActorEntry actor)
    {
        if (actor.EntryEffectCut is not { } cut || actor.EntryEffectsInstalled) return;
        var reservation = actor.EntryEffectReservation ?? throw new InvalidDataException("Map entry effect lost its original reservation.");
        reservation.Install(() => { actor.Scene.Definition.World.InstallMapEffectBatch(cut); return true; });
        actor.EntryEffectsInstalled = true;
    }

    private static void ReleaseEntryPlayerEffects(ActorEntry actor)
    {
        if (actor.EntryEffectsReleased) return;
        if (!actor.EntryEffectsInstalled || actor.EntryEffectReservation is null)
            throw new InvalidDataException("Map entry effect release lacks its actual installed preparation.");
        actor.EntryEffectReservation.ConfirmCompletion();
        actor.EntryEffectsReleased = true;
    }

    private static void AbortEntryPlayerEffects(ActorEntry actor)
    {
        if (actor.EntryEffectsInstalled)
            throw new InvalidDataException("An installed Map entry effect is owned by its Commit and cannot become Abort.");
        if (!actor.AdmissionPlayerPrepared) return;
        actor.EntryEffectReservation?.AbortBeforeCommit();
        if (!actor.Scene.Definition.World.AbortInitializingMapPlayer(actor.Lease))
            throw new InvalidDataException("Map entry effect Abort could not retire its exact initializing actor.");
        actor.AdmissionPlayerPrepared = false;
    }
}
