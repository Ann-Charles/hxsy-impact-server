namespace Impact.Server.Domain;

// Scene-issued immutable proof. No actor id, pet owner or lifetime is inferred
// from the foreign1081 caster; all values come from the actual born instance.
internal sealed record CandidateEffectAreaSource(
    [property: System.Text.Json.Serialization.JsonIgnore] CandidateCombatEffectRuntime Runtime, CombatEffectEntity Caster,
    CombatEffectEntity Bearer, Guid ParentInstance, uint ParentEffect, int SourceSlot, uint ChildEffect);
internal sealed record CandidateOwnedTrapRetirement(CombatEffectEntity Trap, ScenePlayerLease Owner,
    [property: System.Text.Json.Serialization.JsonIgnore] CandidateCombatEffectRuntime Runtime,
    uint SourceEffect, CombatEffectEntity LifetimeOwner, Guid? SourceInstance,
    CandidateOwnedSummonBirthSource BirthSource, CandidateEffectAreaSource AreaSource);

public sealed partial class SharedSceneInstance
{
    internal CandidateOwnedTrapRetirement? ReadOwnedTrapRetirement(CandidateCombatEffectRuntime runtime,
        CombatEffectEntity trap, CandidateEffectAreaSource area, out string? diagnostic)
    {
        lock (gate)
        {
            diagnostic = null;
            if (!TryControlOwner(trap, out var entry))
                return RejectOwnedTrapRetirement(out diagnostic, "phase=trap-incarnation-unavailable");
            if (!entry!.Actor.IsAlive || MapActorRetiring(entry) || ActorReserved(entry))
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=trap-live-or-reservation; alive={entry.Actor.IsAlive}; retiring={MapActorRetiring(entry)}; foreignReserved={ActorReserved(entry)}");
            if (entry.Actor.Kind != SceneActorKind.Biology || entry.FixedEmitter is not null
                || !effectSummonPlacements.Contains(entry.Actor.PlacementId))
                return RejectOwnedTrapRetirement(out diagnostic, "phase=owned-placement-kind-unavailable");
            // CombatClassification is deliberately absent for interaction4
            // controllers. Read the actual definition pinned at their birth;
            // it is not an ordinary interaction5 hostile-monster classifier.
            if (!effectSummonDefinitions.TryGetValue(entry.Actor.PlacementId, out var definition)
                || definition.ClientId != entry.Actor.BiologyId || definition.RawFields.Count != 71
                || definition.TemplateCategory != 6 || definition.TemplateInteractionType != 4)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=current-born-template; biology={entry.Actor.BiologyId}; category={definition?.TemplateCategory}; interaction={definition?.TemplateInteractionType}");
            if (entry.Summon is not { BirthType: 8, Stationary: true, PassiveFollower: false } summon)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=owned-trap-controller; birthType={entry.Summon?.BirthType}; stationary={entry.Summon?.Stationary}; follower={entry.Summon?.PassiveFollower}; sourceInstance={entry.Summon?.SourceInstanceId:N}");
            if (summon.Runtime != runtime || combatEffectOwners.GetValueOrDefault(trap) != runtime)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=runtime-binding; lifetimeRuntimeMatch={summon.Runtime == runtime}; birthRuntimeMatch={combatEffectOwners.GetValueOrDefault(trap) == runtime}");
            if (summon.EffectId == 0 || !OwnedSummonSourceAlive(summon)
                || entry.SummonExpiresAt is { } deadline && elapsed >= deadline)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=source-lifetime; source={summon.EffectId}; instance={summon.SourceInstanceId:N}; until={entry.SummonExpiresAt}; now={elapsed}");
            if (!TryPlayer(summon.Owner, out var owner) || !owner.Actor.IsAlive || MapActorRetiring(owner))
                return RejectOwnedTrapRetirement(out diagnostic, "phase=exact-player-owner-unavailable");
            // Birth provenance and lifetime ownership are different proofs.
            // Positioned independent1080 can execute as DirectOnce and never
            // creates a parent enchant. Its actual invocation remains pinned
            // by the opaque runtime-issued receipt and the scene's born entry.
            if (summon.BirthSource is not { } birthSource || summon.BirthCommand is not { } birthCommand
                || !runtime.ValidateOwnedSummonBirthSource(birthSource, birthCommand, birthSource.Caster, birthSource.Target)
                || birthCommand.OwnedOwner != new CombatEffectEntity(summon.Owner.ActorId, summon.Owner.Token)
                || birthCommand.SourceEffectId != summon.EffectId || birthCommand.Definition.ClientId != definition.ClientId
                || birthCommand.OwnedType != summon.BirthType || birthCommand.TemplateGroup != summon.TemplateGroup
                || birthCommand.LifetimeOwner != summon.LifetimeOwner || birthCommand.SourceInstanceId != summon.SourceInstanceId
                || birthCommand.IndependentLifetime != summon.IndependentLifetime)
                return RejectOwnedTrapRetirement(out diagnostic, "phase=exact-born-invocation-unavailable");
            if (area.Runtime != runtime || area.Caster != trap || area.Bearer != trap)
                return RejectOwnedTrapRetirement(out diagnostic, "phase=exact-area-runtime-or-incarnation-unavailable");
            if (summon.IndependentLifetime)
            {
                if (summon.SourceInstanceId is not null || birthCommand.LifetimeTenths <= 0
                    || entry.SummonExpiresAt != summon.BornAt + TimeSpan.FromMilliseconds(birthCommand.LifetimeTenths * 100L))
                    return RejectOwnedTrapRetirement(out diagnostic, "phase=exact-independent-born-lifetime-unavailable");
            }
            else if (summon.SourceInstanceId is not { } instance || instance == Guid.Empty
                || birthSource.ParentInstance != instance
                || !runtime.Snapshot(summon.LifetimeOwner).Any(effect => effect.InstanceId == instance
                    && effect.Definition.EffectId == summon.EffectId))
                return RejectOwnedTrapRetirement(out diagnostic, "phase=exact-bound-lifetime-instance-unavailable");
            // A direct child has no invented instance. Its queue retains the
            // exact original birth-effect instance that actually selected it.
            var birth = runtime.Snapshot(trap).FirstOrDefault(effect => effect.InstanceId == area.ParentInstance
                && effect.Definition.EffectId == area.ParentEffect && effect.Caster == trap
                && (effect.ExpiresAt is null || effect.ExpiresAt > elapsed));
            if (birth is null)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=exact-birth-instance; effect={area.ParentEffect}; instance={area.ParentInstance:N}; child={area.ChildEffect}");
            if (!summon.Profile.CandidateBirthEffects.Contains(area.ParentEffect))
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=template-birth-reference; effect={area.ParentEffect}");
            var lookup = summon.Profile.Effects?.Programs(area.ParentEffect);
            if (lookup?.Program is not { Gaps.Count: 0 } program
                || program.Definition.SourceSha256 != birth.Definition.SourceSha256)
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=current-birth-program; effect={area.ParentEffect}; reason={lookup?.Reason ?? string.Join(';', lookup?.Program?.Gaps ?? [])}");
            if (!program.PeriodicCommands.OfType<CandidateEffectTargetChildCommand>().Any(child =>
                    child.SourceSlot == area.SourceSlot && child.ChildId == area.ChildEffect
                    && child is { TargetMode: 4, Friendship: 0, Radius: > 0, DurationTenths: -1 }))
                return RejectOwnedTrapRetirement(out diagnostic, $"phase=exact-periodic-child; effect={area.ParentEffect}; slot={area.SourceSlot}; child={area.ChildEffect}");
            return new(trap, summon.Owner, runtime, summon.EffectId, summon.LifetimeOwner, summon.SourceInstanceId, birthSource, area);
        }
    }

    private static CandidateOwnedTrapRetirement? RejectOwnedTrapRetirement(out string? diagnostic, string reason)
    { diagnostic = reason; return null; }

    private bool ValidateOwnedTrapRetirement(CandidateOwnedTrapRetirement proof,
        CandidateCombatEffectRuntime? runtime, CombatEffectEntity trap)
        => proof.Trap == trap && proof.Runtime == runtime
            && ReadOwnedTrapRetirement(proof.Runtime, trap, proof.AreaSource, out _) == proof;
}
