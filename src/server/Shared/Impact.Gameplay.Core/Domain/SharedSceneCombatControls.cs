using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed record SceneCombatEffectFault(long Sequence, TimeSpan At, string Reason)
{
    public IReadOnlyList<CombatEffectEntity> Owners { get; init; } = Array.Empty<CombatEffectEntity>();
}

public sealed partial class SharedSceneInstance
{
    private readonly HashSet<CandidateCombatEffectRuntime> combatEffectRuntimes = new();
    private readonly Dictionary<CombatEffectEntity, CandidateCombatEffectRuntime> combatEffectOwners = new();
    private readonly Dictionary<SceneCombatEffectRuntimeKey, CandidateCombatEffectRuntime> selectedCombatEffectRuntimes = new();
    private readonly Queue<SceneCombatEffectFault> combatEffectFaults = new();
    private long combatEffectFaultSequence;
    private sealed record PendingPeriodicClock(CandidateEffectBatchProposal Frozen,
        CandidateEffectCommitReservation Reservation);
    private readonly Dictionary<(CandidateCombatEffectRuntime Runtime, CombatEffectEntity Owner), PendingPeriodicClock> pendingPeriodicClocks = new();
    private readonly Dictionary<(CandidateCombatEffectRuntime Runtime, CombatEffectEntity Owner), string> clockAdmissionDiagnostics = new();

    private void RecordClockAdmissionDiagnostic(CandidateCombatEffectRuntime runtime, CombatEffectEntity owner, string reason)
    {
        var key = (runtime, owner);
        if (clockAdmissionDiagnostics.GetValueOrDefault(key) == reason) return;
        clockAdmissionDiagnostics[key] = reason;
        var detail = $"effect-clock-admission: owner=0x{owner.ActorId:X8}/{owner.Incarnation:N}; reason={reason}; "
            + runtime.DescribeClockOwner(owner, elapsed);
        combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, detail) { Owners = [owner] });
        while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
        Console.WriteLine($"[{DateTimeOffset.Now:O}] {detail}");
    }

    private bool HoldPeriodicClock(CandidateCombatEffectRuntime runtime, CombatEffectEntity owner,
        CandidateEffectBatchProposal proposal)
    {
        var key = (runtime, owner);
        if (pendingPeriodicClocks.ContainsKey(key)) return true;
        var reservation = proposal.ReserveStorage?.Invoke();
        if (reservation is null) return false;
        pendingPeriodicClocks.Add(key, new(proposal, reservation));
        return true;
    }

    private void ReleasePeriodicClock(CandidateCombatEffectRuntime runtime, CombatEffectEntity owner)
    {
        if (pendingPeriodicClocks.Remove((runtime, owner), out var pending)) pending.Reservation.Dispose();
    }

    // Ordered spell effects use the same scene RNG as combat, preserving
    // damage/root/child draw order across participants and successive casts.
    public bool TrySelectCombatEffectRuntime(SceneCombatEffectRuntimeKey key,
        Func<ICandidateOrdinaryMeleeRandom, CandidateCombatEffectRuntime> create,
        out CandidateCombatEffectRuntime? runtime, bool advanceActors = true)
    {
        ArgumentNullException.ThrowIfNull(create);
        return TrySelectCombatEffectRuntime(key, () => create(combatRandom), out runtime, advanceActors);
    }

    // Selection belongs to the scene, not a Session or cast. Bind even an empty
    // runtime before returning it so callers cannot mutate it outside scene
    // publication. Retain selection after its last incarnation leaves; later
    // participants start with their scene baseline in this same policy owner.
    public bool TrySelectCombatEffectRuntime(SceneCombatEffectRuntimeKey key,
        Func<CandidateCombatEffectRuntime> create, out CandidateCombatEffectRuntime? runtime, bool advanceActors = true)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(create);
        runtime = null;
        if (!key.IsValid) return false;
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (advanceActors) UpdateActors();
            if (selectedCombatEffectRuntimes.TryGetValue(key, out runtime)) return true;
            CandidateCombatEffectRuntime candidate;
            // A factory cannot register participants or reenter scene state.
            healthTransactionInProgress = true;
            try { candidate = create(); }
            finally { healthTransactionInProgress = false; }
            if (candidate is null || candidate.IsSceneBound || candidate.RegisteredOwners.Count != 0
                || selectedCombatEffectRuntimes.Values.Contains(candidate)) return false;
            var proposal = candidate.PrepareOwnerRegistrations([]);
            if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal)
                || !TryCommitCombatEffects(proposal, () => { })) return false;
            ApplyCommittedCombatEffectControls(proposal);
            selectedCombatEffectRuntimes.Add(key, candidate);
            runtime = candidate;
            return true;
        }
    }

    public IReadOnlyList<SceneCombatEffectFault> ReadCombatEffectFaults(long afterSequence = 0)
    {
        lock (gate) return combatEffectFaults.Where(f => f.Sequence > afterSequence).ToArray();
    }

    public bool TryReadCombatControls(CombatEffectEntity owner, out CandidateEffectControlSnapshot? controls)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots) UpdateActors();
            controls = null;
            if (!TryControlOwner(owner, out var entry)) return false;
            controls = entry!.CombatControls;
            return true;
        }
    }

    public bool TryReadCombatEnchantState(CombatEffectEntity owner, out SceneKnownEnchantState? state)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots) UpdateActors();
            state = null;
            if (!TryControlOwner(owner, out var entry)) return false;
            state = entry!.KnownEnchants;
            return true;
        }
    }

    // Read-only capture is allowed inside a health persistence callback: its
    // enclosing gate has already advanced expiry. Never reenter UpdateActors.
    public SceneKnownEnchantState CaptureCommittedPlayerEnchants(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (OwnsPlayerResourceCallback(lease) && playerResourceScopes.TryGetValue(lease, out var scope)
                && scope.Enchants is { } captured) return captured;
            // Pure owner scopes already advanced the scene before capturing
            // their actor/facts. A read inside the proposal must stay on that
            // baseline rather than recursively processing clocks and effects.
            if (!scheduledSnapshots && !healthTransactionInProgress && !SceneMemoryProfileCommit.IsActive) UpdateActors();
            if (!TryPlayer(lease, out var player)) throw new InvalidDataException("Buff observation lease expired.");
            return player.KnownEnchants.Freeze();
        }
    }
    public double ReadMapQuestExperienceBonus(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player)) throw new InvalidDataException("Quest reward lease expired.");
            return player.AttributeFactory?.ReadSnapshot(epochUtc + elapsed).Channels
                .GetValueOrDefault("reward.quest-experience-rate")?.Value ?? 0;
        }
    }

    public SceneKnownEnchantState ReadMapCommittedEnchants(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player)) throw new InvalidDataException("Map enchant lease is no longer active.");
            return player.KnownEnchants.Freeze();
        }
    }

    // All participants of successive casts share the runtime already bound to
    // this scene. New targets copy the scene baseline, never a guessed empty
    // owner, and join only after the whole registration proposal is validated.
    public bool TryEnsureCombatEffectOwners(CandidateCombatEffectRuntime runtime, IEnumerable<CombatEffectEntity> requestedOwners,
        bool advanceActors = true)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(requestedOwners);
        var requested = requestedOwners.Distinct().ToArray();
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (advanceActors) UpdateActors();
            if (!runtime.CanPublishToScene(this)) return false;
            var additions = new List<CandidateEffectOwnerRegistration>();
            foreach (var owner in requested)
            {
                if (!TryControlOwner(owner, out var entry)
                    || combatEffectOwners.TryGetValue(owner, out var bound) && bound != runtime) return false;
                if (!runtime.ContainsOwner(owner)) additions.Add(new(owner, entry!.KnownEnchants, entry.CombatControls));
            }
            if (additions.Count == 0 && combatEffectRuntimes.Contains(runtime))
            {
                // This is a qualification read, not a graph mutation. Prove
                // each actual requested incarnation/binding and both cached
                // committed states without forking every other scene owner.
                foreach (var owner in requested)
                {
                    if (!TryControlOwner(owner, out var entry)
                        || !combatEffectOwners.TryGetValue(owner, out var bound) || bound != runtime) return false;
                    var known = runtime.KnownState(owner);
                    var controls = runtime.ControlState(owner);
                    if (entry!.KnownEnchants.IsComplete != known.IsComplete
                        || entry.KnownEnchants.Stacks.Count != known.Stacks.Count
                        || known.Stacks.Any(pair => !entry.KnownEnchants.Stacks.TryGetValue(pair.Key, out var value) || value != pair.Value)
                        || entry.CombatControls.IsComplete != controls.IsComplete
                        || entry.CombatControls.Counts.Count != controls.Counts.Count
                        || controls.Counts.Any(pair => !entry.CombatControls.Counts.TryGetValue(pair.Key, out var value) || value != pair.Value)) return false;
                }
                return true;
            }
            var proposal = runtime.PrepareOwnerRegistrations(additions);
            return TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false);
        }
    }

    // Standalone grants and clock expiry use the same authoritative publication
    // path as spell cuts. This accepts an already qualified detached graph;
    // no HP, resources or arbitrary live runtime mutation occurs here.
    public bool TryCommitCombatEffectState(CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffBinding>? buffBindings = null, Action? persist = null)
        => TryCommitCombatEffectStateCore(proposal, buffBindings, persist, false);

    // The role freezes/capacity-checks its lasting effect state, then invokes
    // commitScene(acceptAssets). All affected factories precompile before that
    // one asset acceptance; no SQL or scene-gate release occurs in this path.
    public bool TryCommitMemoryCombatEffectState(ScenePlayerLease lease, CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffBinding>? buffBindings, Action<Action<Action>> acceptOwner)
    {
        ArgumentNullException.ThrowIfNull(acceptOwner);
        return TryCommitCombatEffectStateCore(proposal, buffBindings, null, false,
            memoryOwner: lease, acceptMemory: acceptOwner);
    }

    // The item owner persists exactly the emitted Once invocations together
    // with consumption. Periodic ticks use the ordinary scene producer queue.
    public bool TryCommitItemEffectState(ScenePlayerLease lease, CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffBinding> bindings, Action<SharedSceneActor, IReadOnlyList<ItemSceneEventReference>> persist)
    {
        var self = new CombatEffectEntity(lease.ActorId, lease.Token);
        if (proposal.Result.WorldActions.Any(a => a.Command is CandidateEffectSceneEventCommand && (a.Caster != self || a.Target != self))
            || proposal.Result.Transitions.Any(t => t.Owner != self)) return false;
        var roots = proposal.Result.WorldActions.Where(a => a.Command is CandidateEffectSceneEventCommand)
            .Select(a => (CandidateEffectSceneEventCommand)a.Command).Select(c => new ItemSceneEventReference(c.MapId, c.EventId)).ToArray();
        return TryCommitDurableCombatEffects(proposal, bindings, () => { }, true, lease,
            actor => () => persist(actor, roots));
    }

    private bool TryCommitCombatEffectStateCore(CandidateEffectBatchProposal proposal,
        IReadOnlyList<CurrentEffectBuffBinding>? buffBindings, Action? persist, bool sceneEventsPersisted,
        bool advanceActors = true, ScenePlayerLease? memoryOwner = null, Action<Action<Action>>? acceptMemory = null,
        bool memoryItem = false)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (persist is not null) return TryCommitDurableCombatEffects(proposal, buffBindings, persist, sceneEventsPersisted);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (advanceActors) UpdateActors();
            Entry? memoryPlayer = null;
            if (memoryOwner is { } lease && (PlayerResourcesPending(lease) || !TryPlayer(lease, out memoryPlayer)
                || memoryItem && (!memoryPlayer.Actor.IsAlive || !memoryPlayer.CombatControls.IsComplete
                    || memoryPlayer.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0))) return false;
            if (!proposal.CanCommit)
                return RejectCombatEffectCommit(proposal, false, "self-effect-proposal-not-current", proposal.ProposedKnownStates.Keys.ToArray());
            if (!ValidateCombatEffectControlProposal(proposal, out var controlDiagnostic))
                return RejectCombatEffectCommit(proposal, false, "self-effect-control-owner-state-mismatch: " + controlDiagnostic,
                    proposal.ProposedKnownStates.Keys.ToArray());
            foreach (var transition in proposal.Result.Transitions)
                if (!TryControlOwner(transition.Owner, out _))
                    return RejectCombatEffectCommit(proposal, false, "self-effect-transition-owner-unavailable", transition.Owner);
            IReadOnlyList<CurrentEffectBuffNotification> notifications;
            try
            {
                var supplied = buffBindings is null ? null : CombatEffectBuffNotifications.Prepare(proposal.Result, elapsed, buffBindings);
                notifications = PrepareCombatBuffPublication(proposal, supplied);
            }
            catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
            { return RejectCombatEffectCommit(proposal, false, "self-effect-buff-publication-rejected: " + error.Message,
                proposal.Result.Transitions.Select(t => t.Owner).Distinct().ToArray()); }
            if (acceptMemory is null)
            {
                if (!TryCommitCombatEffects(proposal, () => { }, sceneEventsPersisted, mayCommitHealth: false)) return false;
            }
            else
            {
                if (memoryOwner is not { } ownerLease || memoryPlayer is null)
                    throw new InvalidOperationException("A memory effect proposal requires its actual scene player.");
                // Reuse the scoped graph reservation/rebase kernel. The source
                // graph has a global revision, so merely releasing the gate
                // would make unrelated owners invalidate this fixed proposal.
                _ = PreparePeriodicHealth(proposal, mayCommitHealth: false);
                using var reservation = proposal.ReserveStorage?.Invoke();
                if (reservation is null) return false;
                if (reservation.Participants.Any(entity => playerResourceScopes.ContainsKey(new(entity.ActorId, entity.Incarnation))
                    || pendingDurablePublications.ContainsKey(new(entity.ActorId, entity.Incarnation)))) return false;
                var affected = reservation.Participants.Select(owner =>
                    TryControlOwner(owner, out var current) ? current : null).OfType<Entry>().Distinct().ToArray();
                CandidateEffectBatchProposal? rebased = null;
                using var authority = PrepareMemoryCommit(ownerLease, memoryPlayer, "effect-state", attributes: true,
                    requiresAlive: memoryItem, itemControl: memoryItem, acceptAssets =>
                {
                    var current = rebased ?? throw new InvalidOperationException("The fixed effect participants were not rebased.");
                    if (!TryRebasePeriodicHealthPreparation(proposal, current))
                        throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.StaleDependency,
                            "scene-memory-effect-health-rebase-rejected");
                    var supplied = buffBindings is null ? null : CombatEffectBuffNotifications.Prepare(current.Result, elapsed, buffBindings);
                    var currentNotifications = PrepareCombatBuffPublication(current, supplied);
                    if (!TryCommitCombatEffects(current, acceptAssets, sceneEventsPersisted, mayCommitHealth: false))
                        throw new SceneMemoryCommitRejectedException(SceneMemoryCommitRejection.StaleDependency,
                            "scene-memory-effect-preflight-rejected");
                    foreach (var owner in current.ProposedKnownStates.Keys)
                        if (TryControlOwner(owner, out var entry) && current.CommittedKnownStates!.TryGetValue(owner, out var known))
                            entry!.KnownEnchants = known;
                    ApplyCommittedCombatEffectControls(current);
                    ApplyCommittedCombatBuffs(currentNotifications);
                }, validate: () =>
                {
                    rebased = reservation.Rebase();
                    return rebased is not null && rebased.CanCommit && ValidateCombatEffectControlProposal(rebased);
                }, affected: affected);
                try
                {
                    RunPlayerResourceCommit(ownerLease, memoryPlayer, () =>
                    {
                        using var memory = SceneMemoryProfileCommit.EnterOperation();
                        acceptMemory(authority.CommitAssetProposal);
                        return true;
                    }, ownsEffectReservation: true);
                }
                catch (SceneMemoryCommitRejectedException) when (!authority.AcceptanceStarted) { return false; }
                if (authority.State != SceneMemoryCommitState.Committed)
                    throw new InvalidOperationException("The memory effect owner did not commit its proposal.");
                return true;
            }
            foreach (var owner in proposal.ProposedKnownStates.Keys)
                if (TryControlOwner(owner, out var entry) && proposal.CommittedKnownStates!.TryGetValue(owner, out var known))
                    entry!.KnownEnchants = known;
            ApplyCommittedCombatEffectControls(proposal);
            ApplyCommittedCombatBuffs(notifications);
            return true;
        }
    }

    private bool TryControlOwner(CombatEffectEntity owner, out Entry? entry)
        => actors.TryGetValue(owner.ActorId, out entry) && (entry.Token ?? entry.Incarnation) == owner.Incarnation;

    private bool ValidateCombatEffectControlProposal(CandidateEffectBatchProposal proposal)
        => ValidateCombatEffectControlProposal(proposal, out _);

    private static bool RejectControlProposal(out string? diagnostic, string reason)
    { diagnostic = reason; return false; }

    private bool ValidateCombatEffectControlProposal(CandidateEffectBatchProposal proposal, out string? diagnostic)
    {
        diagnostic = null;
        static string Identity(CombatEffectEntity owner) => $"0x{owner.ActorId:X8}/{owner.Incarnation:N}";
        if (!proposal.Runtime.CanPublishToScene(this))
            return RejectControlProposal(out diagnostic, "phase=scene-binding");
        foreach (var owner in proposal.ProposedKnownStates.Keys)
            if (!TryControlOwner(owner, out _) || combatEffectOwners.TryGetValue(owner, out var bound) && bound != proposal.Runtime)
                return RejectControlProposal(out diagnostic, $"phase=owner-binding; owner={Identity(owner)}");
        foreach (var (owner, baseline) in proposal.BaseKnownStates)
        {
            if (!TryControlOwner(owner, out var entry) || entry!.KnownEnchants.IsComplete != baseline.IsComplete
                || entry.KnownEnchants.Stacks.Count != baseline.Stacks.Count
                || baseline.Stacks.Any(pair => !entry.KnownEnchants.Stacks.TryGetValue(pair.Key, out var count) || count != pair.Value))
            {
                var actual = entry?.KnownEnchants;
                var different = baseline.Stacks.Keys.Concat(actual?.Stacks.Keys ?? []).Distinct()
                    .FirstOrDefault(id => !baseline.Stacks.TryGetValue(id, out var expected)
                        || actual is null || !actual.Stacks.TryGetValue(id, out var found) || found != expected);
                return RejectControlProposal(out diagnostic, $"phase=known-baseline; owner={Identity(owner)}; "
                    + $"complete={actual?.IsComplete}/{baseline.IsComplete}; stacks={actual?.Stacks.Count}/{baseline.Stacks.Count}; "
                    + $"effect={different}; actual={actual?.Stacks.GetValueOrDefault(different)}; expected={baseline.Stacks.GetValueOrDefault(different)}");
            }
        }
        foreach (var owner in proposal.ExternalStateOwners)
            if (!proposal.BaseControlStates.TryGetValue(owner, out var baseline)
                || !TryControlOwner(owner, out var entry)
                || Enum.GetValues<CandidateEffectControl>().Any(control => baseline.Counts.GetValueOrDefault(control)
                    != entry!.CombatControls.Counts.GetValueOrDefault(control)))
                return RejectControlProposal(out diagnostic, $"phase=external-control-baseline; owner={Identity(owner)}");
        foreach (var group in proposal.Result.ControlChanges.GroupBy(c => (c.Owner, c.Control)))
        {
            var externalUpdate = proposal.ExternalStateOwners.Contains(group.Key.Owner);
            if (!TryControlOwner(group.Key.Owner, out var entry)
                || !externalUpdate && !entry!.CombatControls.IsComplete
                || entry!.CombatControls.Counts.GetValueOrDefault(group.Key.Control) != group.First().Before
                || !proposal.ProposedControlStates.TryGetValue(group.Key.Owner, out var state) || !externalUpdate && !state.IsComplete
                || state.Counts.GetValueOrDefault(group.Key.Control) != group.Last().After)
                return RejectControlProposal(out diagnostic, $"phase=control-transition; owner={Identity(group.Key.Owner)}; "
                    + $"control={group.Key.Control}; actual={entry?.CombatControls.Counts.GetValueOrDefault(group.Key.Control)}; "
                    + $"before={group.First().Before}; after={group.Last().After}");
        }
        foreach (var (owner, proposed) in proposal.ProposedControlStates.Where(p => p.Value.IsComplete))
        {
            if (proposal.ExternalStateOwners.Contains(owner)) continue;
            if (!actors[owner.ActorId].CombatControls.IsComplete)
                return RejectControlProposal(out diagnostic, $"phase=control-completeness; owner={Identity(owner)}");
            var expected = actors[owner.ActorId].CombatControls.Counts.ToDictionary();
            foreach (var change in proposal.Result.ControlChanges.Where(c => c.Owner == owner)) expected[change.Control] = change.After;
            foreach (var control in Enum.GetValues<CandidateEffectControl>())
                if (expected.GetValueOrDefault(control) != proposed.Counts.GetValueOrDefault(control))
                    return RejectControlProposal(out diagnostic, $"phase=control-final; owner={Identity(owner)}; control={control}; "
                        + $"actual={actors[owner.ActorId].CombatControls.Counts.GetValueOrDefault(control)}; "
                        + $"expected={expected.GetValueOrDefault(control)}; proposed={proposed.Counts.GetValueOrDefault(control)}");
        }
        return true;
    }

    private void ApplyCommittedCombatEffectControls(CandidateEffectBatchProposal proposal)
    {
        combatEffectRuntimes.Add(proposal.Runtime);
        MarkSkillSourcesChanged(proposal);
        // Recovery is local to a changed owner. A successful unrelated Buff
        // must not repeatedly retry another owner's unqualified command.
        foreach (var owner in proposal.Result.Transitions.Select(t => t.Owner)
                     .Concat(proposal.ExternalStateOwners)
                     .Concat(proposal.Result.Outcomes.Where(o => o.Accepted && !o.Suppressed).Select(o => o.Application.Target)).Distinct())
            proposal.Runtime.SetClockFaultForScene(this, owner, false);
        foreach (var owner in proposal.Runtime.RegisteredOwners) combatEffectOwners[owner] = proposal.Runtime;
        foreach (var owner in proposal.Result.Transitions.Select(change => change.Owner).Distinct())
            SynchronizeMountState(owner, proposal.Runtime);
        foreach (var owner in proposal.Result.ControlChanges.Select(c => c.Owner).Concat(proposal.ExternalStateOwners).Distinct())
        {
            // All identities and prior counts were checked before HP/effects
            // publication under this same scene gate.
            var entry = actors[owner.ActorId];
            entry.CombatControls = proposal.CommittedControlStates![owner];
            ApplyCommittedMovementControl(owner, entry.CombatControls,
                proposal.Result.ControlChanges.Any(c => c.Owner == owner && c.Control == CandidateEffectControl.NoMove
                    && c.After > c.Before));
            if (entry.Token is not { } token) continue;
            var source = new ScenePlayerLease(owner.ActorId, token);
            if (playerTargetSkills.TryGetValue(source, out var pending)
                // A completing self root may deliberately install NoMagic or
                // NoKungfu for its effect lifetime. Its own atomic cut has
                // completed; incoming controls still interrupt other casts.
                && !ReferenceEquals(pending, activePlayerSelfSkillCut)
                && proposal.Result.ControlChanges.Any(c => c.Owner == owner && c.After > c.Before
                    && c.Control is CandidateEffectControl.NoMagic or CandidateEffectControl.NoKungfu)
                && PlayerSkillControlBlocked(entry, pending.Plan.Profile, out var interruptionReason))
            {
                RecordPlayerSkillFault(pending.Plan, interruptionReason!);
                CancelPlayerTargetSkill(source);
            }
            // NoAttack's native Start increments/notifies; it does not itself
            // interrupt an already scheduled ordinary attack. New requests
            // still consume the native interval reservation before rejection.
        }
    }

    // Called once after the scene's elapsed clock advances. Expiry continues
    // after casts finish and when Snapshot is the only active scene caller.
    // Only due clocks prepare a graph: an empty tick must not invalidate an
    // externally prepared proposal by needlessly incrementing its revision.
    private void RemoveDepartedCombatEffectOwner(CandidateCombatEffectRuntime runtime, CombatEffectEntity owner)
    {
        PruneRetiredOwnedPeriodics(owner);
        clockAdmissionDiagnostics.Remove((runtime, owner));
        runtime.RemoveOwnerForScene(this, owner);
        combatEffectOwners.Remove(owner);
        mapSceneEventClockDemands.Remove(owner);
        foreach (var key in combatBuffBindings.Keys.Where(key => key.Owner == owner).ToArray()) combatBuffBindings.Remove(key);
        ReleasePeriodicClock(runtime, owner);
        foreach (var pending in pendingPeriodicClocks.Where(pair => pair.Key.Runtime == runtime
            && pair.Value.Reservation.Participants.Contains(owner)).ToArray())
            ReleasePeriodicClock(runtime, pending.Key.Owner);
        equipmentEffectRuntimes.Remove(owner);
        foreach (var key in equipmentEventCooldowns.Keys.Where(key => key.Owner == owner).ToArray()) equipmentEventCooldowns.Remove(key);
    }

    private void RemoveDepartedCombatEffectOwner(CombatEffectEntity owner)
    {
        if (combatEffectOwners.TryGetValue(owner, out var runtime)) RemoveDepartedCombatEffectOwner(runtime, owner);
    }

    private void AdvanceCombatEffectRuntimes()
    {
        PruneRetiredOwnedPeriodics();
        foreach (var runtime in combatEffectRuntimes.ToArray())
        {
            foreach (var owner in runtime.RegisteredOwners.Where(owner => !TryControlOwner(owner, out _)))
                RemoveDepartedCombatEffectOwner(runtime, owner);
            // A retained HP proposal can include a caster whose own clock was
            // not reserved. Discard that stale transaction and release all its
            // participants; the recipient will prepare its due tick again using
            // the departed-source policy instead of faulting its entire clock.
            foreach (var pending in pendingPeriodicClocks.Where(pair => pair.Key.Runtime == runtime
                         && pair.Value.Reservation.Participants.Any(owner => !TryControlOwner(owner, out _))).ToArray())
                ReleasePeriodicClock(runtime, pending.Key.Owner);
            if (runtime.RegisteredOwners.Count == 0)
            {
                combatEffectRuntimes.Remove(runtime);
                ordinarySpellMetadataRuntimes.Remove(runtime);
                foreach (var key in pendingPeriodicClocks.Keys.Where(key => key.Runtime == runtime).ToArray())
                    ReleasePeriodicClock(runtime, key.Owner);
                continue;
            }
            var dueOwners = pendingPeriodicClocks.Keys.Where(key => key.Runtime == runtime).Select(key => key.Owner)
                .Concat(runtime.DueClockOwners(elapsed)).Distinct().ToArray();
            foreach (var clockOwner in dueOwners)
            {
                if (MapSceneEventClockBackpressured(clockOwner))
                {
                    ReleasePeriodicClock(runtime, clockOwner);
                    continue;
                }
                if (!TryControlOwner(clockOwner, out _) || runtime.IsClockFaulted(clockOwner)) continue;
                var retained = pendingPeriodicClocks.GetValueOrDefault((runtime, clockOwner));
                CandidateEffectBatchProposal? proposal;
                string? preparationError = null;
                try
                {
                    // Periodic area graphs may meet actors born after the
                    // original cast. Discover them before forking a new clock
                    // proposal; a retained reservation keeps its frozen CAS.
                    if (retained is null && ordinarySpellMetadataRuntimes.Contains(runtime)
                        && runtime.ClockRequiresParticipantDiscovery(clockOwner, elapsed)
                        && !TryPrepareSpellParticipants(clockOwner, runtime, out _, advanceActors: false))
                    {
                        RecordClockAdmissionDiagnostic(runtime, clockOwner,
                            "participants-deferred: " + (lastSpellParticipantFailure ?? "unclassified-participant-failure"));
                        continue;
                    }
                    proposal = retained is null ? runtime.PrepareClockAdvance(clockOwner, elapsed) : retained.Reservation.Rebase();
                    if (proposal is not null && retained is not null
                        && !TryRebasePeriodicHealthPreparation(retained.Frozen, proposal)) proposal = null;
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error)) { continue; }
                catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
                { proposal = null; preparationError = error.Message; }
                if (proposal is null)
                {
                    ReleasePeriodicClock(runtime, clockOwner);
                    runtime.SetClockFaultForScene(this, clockOwner, true);
                    RecordClockAdmissionDiagnostic(runtime, clockOwner, preparationError ?? "effect-clock-reserved-baseline-changed");
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                        preparationError ?? "effect-clock-reserved-baseline-changed")
                        { Owners = [clockOwner] });
                    while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
                    continue;
                }
                IReadOnlyList<CurrentEffectBuffNotification> notifications = Array.Empty<CurrentEffectBuffNotification>();
                string? notificationError = null;
                try { if (proposal.Result.Accepted) notifications = PrepareCombatBuffPublication(proposal); }
                catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
                { notificationError = "effect-tick-buff-metadata-unavailable: " + error.GetType().Name + ": " + error.Message; }
                if (proposal.IsReservationBlocked) continue; // Same-owner effect intent waits; unrelated clocks keep advancing.
                bool committed = false;
                damageTransferAdmissionDeferred = false;
                bool deferred = false;
                bool productionDeferred = false;
                if (notificationError is null && proposal.CanCommit && ValidateCombatEffectControlProposal(proposal))
                {
                    try
                    {
                        committed = TryCommitCombatEffects(proposal, () => { }, mayCommitHealth: false);
                        deferred = rewardAdmissionDeferred;
                        productionDeferred = mapSceneEventAdmissionDeferred;
                    }
                    catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
                    {
                        // Retain only this proposal's participants, clock and
                        // captured HP/RNG. Unrelated owners can keep advancing;
                        // retry rebases onto their latest committed graph.
                        if (HoldPeriodicClock(runtime, clockOwner, proposal)) continue;
                        notificationError = "effect-clock-retry-reservation-unavailable";
                    }
                    catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is ArgumentException or InvalidDataException)
                    { notificationError = "effect-tick-health-persistence-rejected: " + error.Message; }
                }
                if (!committed && productionDeferred)
                {
                    // This cut has not been accepted. Do not retain the effect
                    // owner that its own production-prefix consumer needs.
                    RetainMapSceneEventClockDemand(clockOwner);
                    ReleasePeriodicClock(runtime, clockOwner);
                    continue;
                }
                if (!committed && damageTransferAdmissionDeferred)
                {
                    RecordClockAdmissionDiagnostic(runtime, clockOwner, "damage-transfer-participant-reservation-deferred");
                    ReleasePeriodicClock(runtime, clockOwner);
                    continue; // No damage RNG or HP/counter mutation preceded participant qualification.
                }
                if (!committed && deferred && HoldPeriodicClock(runtime, clockOwner, proposal)) continue;
                if (!committed)
                {
                    var reason = notificationError ?? proposal.Result.Reason ?? "effect-tick-owner-state-mismatch";
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, reason) { Owners = [clockOwner] });
                    while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
                    ReleasePeriodicClock(runtime, clockOwner);
                    runtime.SetClockFaultForScene(this, clockOwner, true);
                    RecordClockAdmissionDiagnostic(runtime, clockOwner, reason);
                    continue;
                }
                ReleasePeriodicClock(runtime, clockOwner);
                clockAdmissionDiagnostics.Remove((runtime, clockOwner));
                foreach (var owner in proposal.ProposedKnownStates.Keys)
                    if (TryControlOwner(owner, out var entry) && proposal.CommittedKnownStates!.TryGetValue(owner, out var known))
                        entry!.KnownEnchants = known;
                ApplyCommittedCombatEffectControls(proposal);
                ApplyCommittedCombatBuffs(notifications);
                TraceDeferredEventEndsCommitted(proposal);
            }
        }
    }

    private bool PlayerSkillControlBlocked(Entry player, ScenePlayerTargetSkillProfile profile)
        => PlayerSkillControlBlocked(player, profile, out _);

    private bool PlayerSkillControlBlocked(Entry player, ScenePlayerTargetSkillProfile profile, out string? reason)
    {
        reason = null;
        if (player.Token is { } token && combatEffectOwners.TryGetValue(new(player.Actor.ActorId, token), out var runtime)
            && runtime.IsSkillBlocked(new(player.Actor.ActorId, token), profile.Definition.SkillId, profile.Definition.SpellGroup))
        { reason = "skill-disabled-by-current-effect-source"; return true; }
        if (elapsed < player.NativeFloatUntil)
        { reason = "skill-interrupted-by-control-effect"; return true; }
        if (!player.CombatControls.TryGet(CandidateEffectControl.NoMagic, out var magic)
            || !player.CombatControls.TryGet(CandidateEffectControl.NoKungfu, out var kungfu))
        { reason = "skill-control-state-unqualified"; return true; }
        if (magic == 0 && kungfu == 0) return false;
        if (profile.ControlQualification is not { } qualification || string.IsNullOrWhiteSpace(qualification.Provenance)
            || !Enum.IsDefined(qualification.Kind))
        { reason = "skill-control-classification-unqualified"; return true; }
        var blocked = qualification.Kind == CandidateSpellControlKind.Magic ? magic > 0 : kungfu > 0;
        if (blocked) reason = "skill-interrupted-by-control-effect";
        return blocked;
    }
}
