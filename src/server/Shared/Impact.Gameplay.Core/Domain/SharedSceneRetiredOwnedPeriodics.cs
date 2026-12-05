namespace Impact.Server.Domain;

// A scene-issued capability for one already admitted finite recipient, not a
// replacement actor or permission to execute an arbitrary dead caster's graph.
internal sealed record CandidateRetiredOwnedPeriodicSource(
    [property: System.Text.Json.Serialization.JsonIgnore] CandidateCombatEffectRuntime Runtime,
    CombatEffectEntity Source, CombatEffectEntity Target, CandidateCombatEffectInstance Instance, Guid ClockGeneration,
    ScenePlayerLease Owner, uint NativeSourceKey, DateTimeOffset CapturedAt,
    [property: System.Text.Json.Serialization.JsonIgnore] PlayerBattleAttributeSnapshot Attributes);

public sealed partial class SharedSceneInstance
{
    private sealed record RetiredOwnedPeriodicCapture(CandidateRetiredOwnedPeriodicSource Proof, Entry Source);
    private readonly Dictionary<(CandidateCombatEffectRuntime Runtime, CombatEffectEntity Target, Guid Instance),
        RetiredOwnedPeriodicCapture> retiredOwnedPeriodics = new();

    private static bool ResidualOwnedHealthProgram(CandidateCombatEffectProgram program)
        => program is { Gaps.Count: 0, Definition.Kind: 2, Definition.IsEventProjection: false,
            Conditions.Count: 0, ActorConditions.Count: 0, PeriodicCommands.Count: 0, End.Count: 0 }
            && program.EventProgram is null && program.PeriodicHealth.Count > 0
            && program.PeriodicHealth.All(command => command.MinimumRate < 0 && command.MaximumRate <= 0
                && command.MinimumAttackRate <= 0 && command.MaximumAttackRate <= 0
                && !command.UsesTargetMaxHp && command.CasterRecoveryRate is null);

    private IReadOnlyList<RetiredOwnedPeriodicCapture> PrepareRetiredOwnedPeriodics(
        CandidateEffectBatchProposal proposal, CandidateOwnedTrapRetirement retirement, Entry source)
    {
        if (proposal.Runtime != retirement.Runtime || !source.Actor.IsAlive
            || !ValidateOwnedTrapRetirement(retirement, proposal.Runtime, retirement.Trap))
            throw new InvalidDataException("retired-owned-periodic-original-retirement-unavailable");
        var captures = new List<RetiredOwnedPeriodicCapture>();
        foreach (var transition in proposal.Result.Transitions.Where(value => value.Change.Kind is
                     CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed)
                     .GroupBy(value => (value.Owner, value.Change.Before.InstanceId)).Select(group => group.Last()))
        {
            var instance = transition.Change.After ?? transition.Change.Before;
            if (instance.Caster != retirement.Trap || transition.Owner == retirement.Trap
                || instance.ExpiresAt is not { } until || until <= elapsed || until == TimeSpan.MaxValue) continue;
            var program = instance.Definition.RuntimeProgram
                ?? source.Summon!.Profile.Effects?.Programs(instance.Definition.EffectId).Program;
            // Once/Start already belongs to the original admitted proposal.
            // Only this complete negative periodic phase receives a snapshot;
            // conditions, End and repeated child commands need live sources.
            if (program is null)
                throw new InvalidDataException("retired-owned-periodic-recipient-program-unavailable");
            if (program.PeriodicHealth.Count == 0) continue;
            if (!ResidualOwnedHealthProgram(program))
                throw new InvalidDataException($"retired-owned-periodic-phase-unqualified/effect{instance.Definition.EffectId}");
            if (proposal.PreparedClockGeneration?.Invoke(transition.Owner, instance.InstanceId) is not { } generation
                || generation == Guid.Empty)
                throw new InvalidDataException("retired-owned-periodic-prepared-clock-generation-unavailable");
            if (!TryControlOwner(transition.Owner, out var target) || !target!.Actor.IsAlive
                || target.Actor.Kind != SceneActorKind.Biology || !target.Actor.IsOffensiveTarget)
                throw new InvalidDataException("retired-owned-periodic-exact-hostile-recipient-unavailable");
            var frame = proposal.ProposedAttributeSources.TryGetValue(retirement.Trap, out var states)
                ? PreviewCombatAttributes(retirement.Trap, states)
                : source.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? source.Actor.Attributes;
            if (frame is not { CanCalculateCombat: true, Core.Biology: not null }
                || frame.ActorId != retirement.Trap.ActorId || !frame.IsValidAt(epochUtc + elapsed))
                throw new InvalidDataException("retired-owned-periodic-source-frame-unavailable");
            if (!BiologyCombatEffectsQualified(source, out var reason))
                throw new InvalidDataException("retired-owned-periodic-source-state-unavailable: " + reason);
            var nativeSource = spellBuffSourceKeys.GetValueOrDefault(retirement.Trap);
            if (nativeSource == 0) throw new InvalidDataException("retired-owned-periodic-native-source-key-unavailable");
            captures.Add(new(new(proposal.Runtime, retirement.Trap, transition.Owner, instance, generation,
                retirement.Owner, nativeSource, epochUtc + elapsed, frame), source));
        }
        if (captures.Count > 64 || retiredOwnedPeriodics.Count + captures.Count > 4096)
            throw new InvalidDataException("retired-owned-periodic-capability-budget");
        return captures;
    }

    private void InstallRetiredOwnedPeriodics(IReadOnlyList<RetiredOwnedPeriodicCapture> captures)
    {
        // Called only after the original complete effect/HP proposal commits,
        // immediately before its original owned-summon retirement outlet.
        foreach (var captured in captures)
        {
            var proof = captured.Proof;
            retiredOwnedPeriodics[(proof.Runtime, proof.Target, proof.Instance.InstanceId)] = captured;
        }
    }

    private static bool SameResidualRecipient(CandidateCombatEffectInstance current,
        CandidateCombatEffectInstance captured)
        // Ordinary late dispatch legitimately moves ExpiresAt. The separately
        // checked exact Clock.Set generation, not that moving projection,
        // distinguishes settlement from refresh, removal and GUID reuse.
        => current.InstanceId == captured.InstanceId && current.Caster == captured.Caster
            && current.AppliedAt == captured.AppliedAt && current.ExpiresAt is { } expiry
            && expiry > current.AppliedAt && expiry != TimeSpan.MaxValue
            && current.Level == captured.Level && current.Stack == captured.Stack
            && current.Definition.EffectId == captured.Definition.EffectId
            && current.Definition.SourceSha256 == captured.Definition.SourceSha256
            && current.Definition.RawFields.SequenceEqual(captured.Definition.RawFields);

    private bool RetiredOwnedPeriodicCurrent(RetiredOwnedPeriodicCapture captured, TimeSpan now)
    {
        var proof = captured.Proof;
        // The original clock may settle its one final partial period late.
        // Exact instance removal/refresh below ends the capability; wall time
        // alone must not drop that already due final dispatch or add catch-up.
        if (proof.Instance.ExpiresAt is null || captured.Source.Actor.IsAlive
            || proof.Runtime.ReadEffectClockGeneration(proof.Target, proof.Instance.InstanceId) != proof.ClockGeneration
            || spellBuffSourceKeys.GetValueOrDefault(proof.Source) != proof.NativeSourceKey
            || Entity(captured.Source) != proof.Source
            || !biologyDeaths.TryGetValue(proof.Source.ActorId, out var death)
            || death.Incarnation != proof.Source.Incarnation || !death.IsToolRemoval
            || actors.TryGetValue(proof.Source.ActorId, out var live) && !ReferenceEquals(live, captured.Source)
            || !TryPlayer(proof.Owner, out var owner) || !owner.Actor.IsAlive || MapActorRetiring(owner)
            || !TryControlOwner(proof.Target, out var target) || !target!.Actor.IsAlive || MapActorRetiring(target)
            || combatEffectOwners.GetValueOrDefault(proof.Target) != proof.Runtime
            || !proof.Runtime.ContainsOwner(proof.Target)) return false;
        return proof.Runtime.Snapshot(proof.Target).Any(instance => SameResidualRecipient(instance, proof.Instance));
    }

    internal CandidateRetiredOwnedPeriodicSource? ReadRetiredOwnedPeriodicSource(CandidateCombatEffectRuntime runtime,
        CombatEffectEntity target, CandidateCombatEffectInstance instance, Guid? clockGeneration, TimeSpan now)
    {
        if (!retiredOwnedPeriodics.TryGetValue((runtime, target, instance.InstanceId), out var captured)
            || clockGeneration != captured.Proof.ClockGeneration
            || !SameResidualRecipient(instance, captured.Proof.Instance)
            || !RetiredOwnedPeriodicCurrent(captured, now)) return null;
        return captured.Proof;
    }

    private bool TryReadPeriodicHealthSource(CandidateEffectWorldAction action,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Entry? source,
        out CandidateRetiredOwnedPeriodicSource? retired)
    {
        retired = (action.Command as CandidateEffectPeriodicHealthAction)?.RetiredOwnedSource;
        if (retired is null) return TryControlOwner(action.Caster, out source) && source is not null;
        source = null;
        if (retired.Source != action.Caster || retired.Target != action.Target
            || action.Command is not CandidateEffectPeriodicHealthAction health
            || health.EffectId != retired.Instance.Definition.EffectId
            || !retiredOwnedPeriodics.TryGetValue((retired.Runtime, retired.Target, retired.Instance.InstanceId), out var captured)
            || !ReferenceEquals(captured.Proof, retired) || !RetiredOwnedPeriodicCurrent(captured, elapsed)) return false;
        source = captured.Source;
        return true;
    }

    private void PruneRetiredOwnedPeriodics(CombatEffectEntity? departed = null)
    {
        foreach (var (key, captured) in retiredOwnedPeriodics.ToArray())
            if (departed is { } owner && (captured.Proof.Target == owner
                    || new CombatEffectEntity(captured.Proof.Owner.ActorId, captured.Proof.Owner.Token) == owner)
                || !RetiredOwnedPeriodicCurrent(captured, elapsed)) retiredOwnedPeriodics.Remove(key);
    }

    public bool HasRetiredOwnedPeriodicSource(CombatEffectEntity source, ScenePlayerLease owner)
    {
        lock (gate) return retiredOwnedPeriodics.Values.Any(captured => captured.Proof.Source == source
            && captured.Proof.Owner == owner && RetiredOwnedPeriodicCurrent(captured, elapsed));
    }

    public bool OwnsCommittedRetiredPeriodicSource(ScenePlayerEffectDamageEvent item, ScenePlayerLease observer)
    {
        lock (gate)
            return item.RetiredOwnedSource is { } proof && proof.Owner == observer && item.SummonOwner == observer
                && item.Source == new ScenePlayerLease(proof.Source.ActorId, proof.Source.Incarnation)
                && spellBuffSourceKeys.GetValueOrDefault(proof.Source) == proof.NativeSourceKey
                && playerEffectDamageEvents.Any(value => ReferenceEquals(value, item));
    }
}
