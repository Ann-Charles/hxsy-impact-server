namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly HashSet<CombatEffectEntity> deadBuffOwners = new();

    // Resource transactions can rebuild equipment while temporary HP sources
    // remain active. Preview the complete new plan before their durable commit.
    public uint ProjectPlayerCurrentHp(ScenePlayerLease lease, CharacterInitialProfile proposed)
    {
        lock (gate)
        {
            if ((!healthTransactionInProgress && !OwnsPlayerResourceCallback(lease)) || !TryPlayer(lease, out var player))
                throw new InvalidDataException("attribute-health-projection-requires-own-transaction");
            var maximum = proposed.AttributeBuildPlan is { } plan && player.OwnsAttributeCore
                ? plan.Preview(player.AttributeFactory!, epochUtc + elapsed).Core?.MaxHp
                    ?? throw new InvalidDataException("attribute-health-projection-core-unavailable")
                : proposed.MaxHp;
            return Math.Min(player.Actor.CurrentHp, maximum);
        }
    }

    // Pure transaction preflight. Allowed while the owning health transaction
    // holds the scene gate; it changes no ledger, actor or transport state.
    public bool ValidatePlayerAttributeProfile(ScenePlayerLease lease, CharacterInitialProfile proposed)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player)) return false;
            if (player.AttributeBuildPlan is not null && player.OwnsAttributeCore
                && proposed.Level != player.Actor.Level && proposed.AttributeBuildPlan is null)
                throw new InvalidDataException("attribute-level-transition-build-plan-unavailable");
            if (proposed.AttributeBuildPlan is { } plan && player.OwnsAttributeCore)
                _ = plan.Preview(player.AttributeFactory!, epochUtc + elapsed);
            return true;
        }
    }

    private void InitializeBuffAttributes(Entry player)
    {
        var core = PlayerCombatAttributeCore.FromCaches(player.Actor.Level, player.Actor.MaxHp,
            player.Actor.OffensiveCache, player.Actor.CombatCache);
        var factory = new PlayerAttributeFactory(player.Actor.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(_ => core);
        player.AttributeFactory = factory;
        player.OwnsAttributeCore = true;
        player.BuffAttributes = new(new(player.Actor.ActorId, player.Token!.Value), factory);
        var frame = factory.ReadSnapshot(epochUtc + elapsed);
        player.FactoryFrame = frame;
        player.Actor = player.Actor with { Attributes = frame };
    }

    private void RefreshOwnedAttributeCore(Entry player, PlayerCombatAttributeCore core)
    {
        if (!player.OwnsAttributeCore || player.AttributeBuildPlan is not null || player.AttributeFactory is not { } factory) return;
        factory.CompileCombatCore(_ => core);
    }

    // All player Buff producers submit complete states under the scene gate.
    // External callers must carry the current lease and their own monotonic
    // producer revision. UI/network success is never an attribute prerequisite.
    public bool ApplyPlayerBuffAttributeSnapshot(ScenePlayerLease lease, BuffAttributeProducer producer,
        long sourceRevision, IEnumerable<PlayerAttributeSourceUpdate> updates)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            player.BuffAttributes!.ApplySnapshot(new(lease.ActorId, lease.Token), producer, sourceRevision, updates);
            PublishBuffAttributeSnapshot(player);
            return true;
        }
    }

    public AttributeSource? PlayerBuffAttributeSource(ScenePlayerLease lease, BuffAttributeProducer producer, string instance)
    {
        lock (gate) return TryPlayer(lease, out var player) ? player.BuffAttributes!.Source(producer, instance) : null;
    }

    private IReadOnlyList<PlayerAttributeSourceUpdate> ProjectCombatBuffAttributes(Entry player,
        IReadOnlyList<CombatBuffAttributeState> states, bool staged = false)
    {
        var factory = player.AttributeFactory!;
        return Array.AsReadOnly(states.Select(state =>
        {
            var source = player.BuffAttributes!.Source(BuffAttributeProducer.Combat, state.Instance.InstanceId.ToString("N"));
            // Detached execution owns exactly these instances until its
            // Cleanup removes them. A final periodic command runs before that
            // removal, so wall-clock filtering cannot erase its inputs early.
            var expiry = !staged && state.Instance.ExpiresAt is { } at ? epochUtc + at : (DateTimeOffset?)null;
            var rows = state.Elements.Select(e => factory.Create(source, e.Slot,
                BuffAttributeProjection.ElementId(e.Field, e.Element), e.Value, CombatModifierAttributeChannels.Add,
                expiry, state.Instance.Definition.EffectId)).ToList();
            rows.AddRange(state.SpellGroups.Select(g => factory.Create(source, g.Slot,
                CombatModifierAttributeChannels.SpellGroupId(g.Group), g.Value, CombatModifierAttributeChannels.Add,
                expiry, state.Instance.Definition.EffectId) with { MacroKind = 2217 }));
            if (state.Override is { } attribute)
                rows.Add(factory.Create(source, attribute.Slot, "buff.attribute-override", attribute.Code,
                    BuffAttributeProjection.Latest, expiry, state.Instance.Definition.EffectId));
            if (state.BasicAttributes.Count != 0)
            {
                if (player.Actor.Kind == SceneActorKind.Biology && state.BasicAttributes.Any(m => m.Kind == 2089))
                    throw new InvalidDataException("combat-buff-biology-attack-conversion-owner-unavailable");
                if (player.OwnsAttributeCore && player.AttributeBuildPlan is null
                    && state.BasicAttributes.Any(m => m.Kind is 2081 or 2082 or 2085 or 2088 or 2043 or 2091 or 2052 or 2094))
                    throw new InvalidDataException($"combat-buff-basic-input-plan-unavailable/effect{state.Instance.Definition.EffectId}");
                if (player.Actor.Kind == SceneActorKind.Player && state.BasicAttributes.Any(m => m.Kind == 2051) && player.Actor.BaseMovementSpeed is null)
                    throw new InvalidDataException("combat-buff-player-movement-baseline-unavailable");
                var definition = state.Instance.Definition with { Macros = state.BasicAttributes, EventMacroSlots = [] };
                var projection = PlayerAttributeMacroFactory.Project(definition, source, factory, expiry,
                    mainWeaponMask: player.Actor.Attributes?.Core?.PanelProfile?.ClassMask,
                    damageRateLimit: state.AttributeDamageRateLimit, levelAttributeBasis: state.LevelAttributeBasis,
                    againstTargetRateLimit: state.AttributeAgainstTargetRateLimit, biologyOwner: player.Actor.Kind == SceneActorKind.Biology);
                if (!projection.Complete) throw new InvalidDataException("combat-buff-basic-attribute-projection-unavailable");
                rows.AddRange(projection.Contributions.Select(c => c with
                    { Value = c.Rule.Merge != AttributeMerge.Add ? c.Value
                        : c.Definition.Unit is AttributeUnit.PercentagePoints or AttributeUnit.Scalar || c.Definition.NativeKey.HasValue
                            ? (float)(c.Value * state.Instance.Stack) : c.Value * state.Instance.Stack }));
            }
            return new PlayerAttributeSourceUpdate(source, rows.AsReadOnly());
        }).ToArray());
    }

    private static IReadOnlyList<PlayerAttributeSourceUpdate> ProjectFuryBuffAttributes(Entry player,
        uint? tier, float attackPercent, CandidateFuryReceivedRates? rates)
    {
        if (tier is null) return [];
        if (rates is null || rates.AttributeIndex != 0)
            throw new InvalidDataException("Fury Buff contribution attribute selector is unavailable.");
        var source = player.BuffAttributes!.Source(BuffAttributeProducer.Fury, tier.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var factory = player.AttributeFactory!;
        return [new(source,
        [factory.Create(source, 0, "basic.rate.attack", attackPercent, PlayerAttributeMacroFactory.EquipmentAdd, effectId: tier.Value),
            factory.Create(source, 1, "buff.fury.received-mask3", rates.Mask3Percent, BuffAttributeProjection.Add, effectId: tier.Value),
            factory.Create(source, 1, "buff.fury.received-mask8", rates.Mask8Percent, BuffAttributeProjection.Add, effectId: tier.Value)])];
    }

    // Nested factory preparations validate every affected player's entire batch
    // before the innermost HP/effect commit. Failure publishes no contribution
    // or producer watermark. The scene gate excludes all combat consumers.
    private bool TryCommitCombatEffects(CandidateEffectBatchProposal proposal, Action beforeEffects, bool sceneEventsPersisted = false,
        bool mayCommitHealth = true, uint? movementAnimationSelector = null, uint? playerSkillCastId = null,
        IReadOnlyList<(uint ActorId, uint Hp, uint? Killer)>? rewardHealth = null,
        CombatEffectEntity? compiledPlanOwner = null, PlayerAttributeBuildPlan? compiledPlan = null,
        uint? movementActionVisual = null, Action? beforeJointHealth = null)
    {
        rewardAdmissionDeferred = false;
        damageTransferAdmissionDeferred = false;
        mapSceneEventAdmissionDeferred = false;
        mapSceneEventAdmissionDemand.Clear();
        bool Reject(string reason, params CombatEffectEntity[] owners)
            => RejectCombatEffectCommit(proposal, mayCommitHealth, reason, owners);
        if (!proposal.CanCommit) return Reject("effect-proposal-not-current", proposal.ProposedKnownStates.Keys.ToArray());
        // HP preparation may consume a shield/protection and append child
        // effects. Project attributes and world actions from that final graph.
        try { _ = PreparePeriodicHealth(proposal, mayCommitHealth); }
        catch (DamageTransferDeferredException) { damageTransferAdmissionDeferred = true; return false; }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
        { proposal.AbortPreparation(); return Reject("periodic-health-rejected: " + error.Message); }
        var attributeSources = proposal.ProposedAttributeSources;
        if (compiledPlan is not null)
        {
            if (compiledPlanOwner is not { } planOwner || !proposal.ProposedKnownStates.ContainsKey(planOwner))
                throw new InvalidDataException("A complete attribute plan requires its exact original effect graph owner.");
            if (!attributeSources.ContainsKey(planOwner))
            {
                // A full equipment/profile plan is a real producer change even
                // when that owner's effect graph stays unchanged. Its source
                // view is still the original CAS-qualified live baseline.
                var expanded = attributeSources.ToDictionary();
                expanded.Add(planOwner, proposal.Runtime.AttributeSources(planOwner));
                attributeSources = expanded;
            }
        }
        foreach (var pair in attributeSources)
        {
            if (!TryControlOwner(pair.Key, out var owner)) return Reject("effect-attribute-owner-unavailable", pair.Key);
            if (owner!.Actor.Kind == SceneActorKind.Player) continue;
            // Incoming/element/group contributions do not invent a biology
            // core plan. Unsupported basic producers retain their diagnostic.
            EnsureBiologyAttributeFactory(owner, pair.Key);
            if (pair.Value.Any(s => s.BasicAttributes.Any(m => m.Kind != 2051))
                && owner.AttributeFactory!.ReadSnapshot(epochUtc + elapsed).Core?.Biology is null)
                return Reject("effect-biology-attribute-core-unavailable: macros="
                    + string.Join(',', pair.Value.SelectMany(s => s.BasicAttributes).Select(m => m.Kind).Distinct()), pair.Key);
        }
        var worldActions = proposal.Result.WorldActions.Where(a => a.Command is not (CandidateEffectPeriodicHealthAction or CandidateEffectDamageOnceCommand or CandidateEffectMultiStrokeHit or CandidateEffectResolvedHealthChange or CandidateEffectTransferredHealthChange)).ToArray();
        if (!TryPrepareWorldEffects(worldActions, out var worldEffects, sceneEventsPersisted, effectProposal: proposal))
            return Reject("effect-world-action-preparation-rejected: actions="
                + string.Join(',', worldActions.Select(a => $"{a.Command.GetType().Name}(0x{a.Caster.ActorId:X8}->0x{a.Target.ActorId:X8})")),
                worldActions.SelectMany(a => new[] { a.Caster, a.Target }).Distinct().ToArray());
        IDisposable? productionReservation = null;
        if (!sceneEventsPersisted && !TryReserveMapWorldEventSources(worldEffects, out productionReservation))
            return Reject("scene-event-production-admission-deferred", worldActions.Select(a => a.Caster).Distinct().ToArray());
        using var productionScope = productionReservation;
        IReadOnlyList<PreparedPeriodicHealth> periodic;
        try { periodic = PreparePeriodicHealth(proposal, mayCommitHealth); }
        catch (DamageTransferDeferredException) { damageTransferAdmissionDeferred = true; return false; }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
        {
            return Reject("periodic-health-rejected: " + error.Message,
                proposal.Result.WorldActions.Where(a => a.Command is CandidateEffectPeriodicHealthAction or CandidateEffectDamageOnceCommand or CandidateEffectMultiStrokeHit or CandidateEffectResolvedHealthChange or CandidateEffectTransferredHealthChange)
                    .SelectMany(a => new[] { a.Caster, a.Target }).Distinct().ToArray());
        }
        foreach (var value in periodic)
        {
            if (!TryReadPeriodicHealthSource(value.Action, out var source, out var retiredSource)
                || !TryControlOwner(value.Action.Target, out var target))
                return Reject("periodic-health-owner-unavailable", value.Action.Caster, value.Action.Target);
            if (value.SourceBaseline is null || !ReferenceEquals(retiredSource?.Attributes
                    ?? source!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? source!.Actor.Attributes, value.SourceBaseline))
                return Reject("periodic-health-source-snapshot-changed", value.Action.Caster, value.Action.Target);
            if (!ReferenceEquals(target!.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) ?? target.Actor.Attributes, value.TargetBaseline))
                return Reject("periodic-health-target-snapshot-changed", value.Action.Caster, value.Action.Target);
        }
        IReadOnlyList<JointHealthCut>? joint;
        try { joint = PrepareJointHealth(proposal, periodic, rewardHealth ?? []); }
        catch (DamageTransferDeferredException) { damageTransferAdmissionDeferred = true; return false; }
        CandidateEffectCommitReservation? jointStorage = null;
        if (joint is not null && !proposal.StorageReserved)
        {
            jointStorage = proposal.ReserveStorage?.Invoke();
            if (jointStorage is null) { damageTransferAdmissionDeferred = true; return false; }
            try
            {
                if (jointStorage.Rebase() is not { } bound || !proposal.BindStorageReservation(bound))
                {
                    jointStorage.Dispose(); damageTransferAdmissionDeferred = true; return false;
                }
            }
            catch { jointStorage.Dispose(); throw; }
        }
        using var jointStorageScope = jointStorage;
        var deathHealth = joint is null ? PreviewPeriodicRewardHealth(periodic, rewardHealth ?? [])
            : joint.Select(item => (item.Target.Actor.ActorId, item.Cut.Resolution.After,
                IncomingDamageKiller(item.Cut.Incoming))).ToArray();
        if (!TryReserveRewardDeaths(deathHealth, out var rewardReservation)) return false;
        using var rewardScope = rewardReservation;
        // Full runtime known/control validation remains above the commit;
        // source publication contains only actual changed producers. Keep
        // empty changed snapshots so the final removal clears their sink.
        var batches = attributeSources.Where(p => TryControlOwner(p.Key, out var entry)
            && entry!.BuffAttributes is not null).OrderBy(p => p.Key.ActorId).Select(p =>
                (Owner: p.Key, Player: actors[p.Key.ActorId], States: p.Value)).ToArray();
        if (compiledPlan is not null && (compiledPlanOwner is null || !batches.Any(b => b.Owner == compiledPlanOwner)))
            throw new InvalidDataException("Memory profile Buff removal must include its exact attribute owner.");
        bool ownerCommitStarted = false;
        CombatEffectEntity? preparingOwner = null;
        void Commit(int index)
        {
            if (index == batches.Length)
            {
                if (!proposal.TryCommitForScene(this, () =>
                {
                    ownerCommitStarted = true;
                    var periodicProfiles = joint is null ? PreparePeriodicHealthCommit(periodic, rewardHealth ?? [])
                        : new Dictionary<uint, CharacterInitialProfile>();
                    try
                    {
                        if (joint is not null) { beforeJointHealth?.Invoke(); CommitJointHealth(joint); }
                        beforeEffects();
                        CommitPeriodicHealth(periodic, periodicProfiles);
                    }
                    finally { jointHealthReceipts = null; }
                }))
                    throw new InvalidDataException("Buff effect proposal became stale before commit.");
                return;
            }
            var batch = batches[index];
            preparingOwner = batch.Owner;
            batch.Player.BuffAttributes!.ApplySnapshot(batch.Owner, BuffAttributeProducer.Combat,
                proposal.AttributeRevision, ProjectCombatBuffAttributes(batch.Player, batch.States), () => Commit(index + 1),
                batch.Owner == compiledPlanOwner ? compiledPlan : null);
        }
        try { Commit(0); }
        catch (Exception error) when (!ownerCommitStarted && error is ArgumentException or InvalidDataException or OverflowException)
        {
            return Reject("buff-attribute-batch-rejected: " + error.GetType().Name + ": " + error.Message,
                preparingOwner is { } failedOwner ? [failedOwner] : []);
        }
        foreach (var batch in batches)
            if (batch.Player.Actor.Kind == SceneActorKind.Player) PublishBuffAttributeSnapshot(batch.Player);
            else RefreshBiologyMovementSnapshot(batch.Player, epochUtc + elapsed);
        foreach (var (actorId, profile) in pendingPeriodicProfiles.ToArray())
        {
            var player = actors[actorId];
            ApplyCommittedProfile(player, profile, player.Actor.CurrentHp, player.Actor.MaxHp);
            PublishBuffAttributeSnapshot(player);
            pendingPeriodicProfiles.Remove(actorId);
        }
        CommitWorldEffects(worldEffects, sceneEventsPersisted, movementAnimationSelector, playerSkillCastId, movementActionVisual);
        foreach (var transfer in proposal.TransferredHealth)
            Console.WriteLine($"[{DateTimeOffset.Now:O}] damage transfer committed: effect={transfer.EffectId}, slot={transfer.SourceSlot}, "
                + $"instance={transfer.InstanceId:N}, protected=0x{transfer.Protected.ActorId:X8}/{transfer.Protected.Incarnation:N}, "
                + $"protector=0x{transfer.Protector.ActorId:X8}/{transfer.Protector.Incarnation:N}, "
                + $"attacker=0x{transfer.Incoming.Attacker.ActorId:X8}/{transfer.Incoming.Attacker.Incarnation:N}, "
                + $"input={transfer.InputDamage}, share={transfer.Share}, sourceBefore={transfer.Resolution.Before}, "
                + $"sourceAfter={transfer.Resolution.After}, protection={transfer.Resolution.ProtectionEffectId}, noChain=true");
        return true;
    }

    private bool RejectCombatEffectCommit(CandidateEffectBatchProposal proposal, bool mayCommitHealth,
        string reason, params CombatEffectEntity[] owners)
    {
        var detail = $"{reason}; proposedRevision={proposal.AttributeRevision}, runtimeRevision={proposal.Runtime.AttributeRevision}, "
            + $"canCommit={proposal.CanCommit}, reservationBlocked={proposal.IsReservationBlocked}, mayCommitHealth={mayCommitHealth}";
        var fault = new SceneCombatEffectFault(++combatEffectFaultSequence, elapsed, detail) { Owners = owners };
        combatEffectFaults.Enqueue(fault);
        while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
        Console.WriteLine($"[{DateTimeOffset.Now:O}] local combat effect commit rejected: sequence={fault.Sequence}, "
            + $"owners=[{string.Join(',', owners.Select(o => $"0x{o.ActorId:X8}/{o.Incarnation:N}"))}], reason={detail}");
        return false;
    }

    private void RefreshBiologyMovementSnapshot(Entry entry, DateTimeOffset now)
    {
        if (entry.Actor.Kind != SceneActorKind.Biology || entry.AttributeFactory is not { } factory) return;
        var frame = factory.ReadSnapshot(now);
        if (ReferenceEquals(frame, entry.FactoryFrame)) return;
        var rate = (float)(frame.Channels.GetValueOrDefault("movement.rate")?.Value ?? 0);
        var factor = CandidatePlayerMovement.Speed(1, rate,
            (float)(frame.Channels.GetValueOrDefault("movement.total-rate")?.Value ?? 0),
            frame.Channels.TryGetValue("movement.fixed-rate", out var fixedRate) ? (float)fixedRate.Value : null);
        var age = now - epochUtc - entry.BornAt;
        entry.Ai?.SetMovementFactor(age, factor);
        entry.Patrol?.SetMovementFactor(age, factor);
        entry.FactoryFrame = frame;
        var maxHp = frame.Core?.Biology?.MaxHp ?? entry.Actor.MaxHp;
        var currentHp = Math.Min(entry.Actor.CurrentHp, maxHp);
        if (maxHp != entry.Actor.MaxHp)
        {
            healthLimitChanges.Enqueue(new(++healthLimitSequence, elapsed, new(entry.Actor.ActorId, entry.Incarnation),
                entry.Actor.CurrentHp, currentHp, entry.Actor.MaxHp, maxHp,
                currentHp < entry.Actor.CurrentHp ? SceneHealthLimitChangeKind.MaximumClamped : SceneHealthLimitChangeKind.MaximumChanged));
            while (healthLimitChanges.Count > CombatJournalLimit) healthLimitChanges.Dequeue();
            if (currentHp < entry.Actor.CurrentHp)
                Console.WriteLine($"[{DateTimeOffset.Now:O}] biology health limit clamped: actor={entry.Actor.ActorId}, "
                    + $"incarnation={entry.Incarnation:N}, current={entry.Actor.CurrentHp}->{currentHp}, "
                    + $"maximum={entry.Actor.MaxHp}->{maxHp}, attributeRevision={frame.Revision}, sequence={healthLimitSequence}");
        }
        entry.Actor = entry.Actor with { Attributes = frame, MaxHp = maxHp, CurrentHp = currentHp };
        version++;
    }

    private void EnsureBiologyAttributeFactory(Entry entry, CombatEffectEntity owner)
    {
        if (entry.AttributeFactory is not null) return;
        entry.AttributeFactory = new(entry.Actor.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        entry.BuffAttributes = new(owner, entry.AttributeFactory);
        if (entry.Placement?.TargetCombatProfile is { TemplateAttributes: { } baseline } combat
            && baseline.Source.BiologyClientId == entry.Actor.BiologyId && baseline.Level == entry.Actor.Level)
        {
            var maxHp = entry.Actor.MaxHp;
            entry.AttributeFactory.CompileCombatCore(totals => PlayerCombatAttributeCore.FromBiology(baseline.Level,
                BiologyCombatAttributeCore.Compile(baseline, combat.Attributes.FinalDodge, maxHp, totals)));
        }
        RefreshBiologyMovementSnapshot(entry, epochUtc + elapsed);
    }

    public PlayerBattleAttributeSnapshot? ReadCombatAttributes(CombatEffectEntity owner)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots) UpdateActors();
            if (!TryControlOwner(owner, out var entry)) return null;
            if (entry!.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(entry, owner);
            return entry.AttributeFactory?.ReadSnapshot(epochUtc + elapsed);
        }
    }

    internal PlayerBattleAttributeSnapshot? PreviewCombatAttributes(CombatEffectEntity owner,
        IReadOnlyList<CombatBuffAttributeState> states)
    {
        if (!TryControlOwner(owner, out var entry)) return null;
        if (entry!.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(entry, owner);
        return entry.BuffAttributes!.PreviewSnapshot(BuffAttributeProducer.Combat,
            ProjectCombatBuffAttributes(entry, states, staged: true), epochUtc + elapsed);
    }

    private void AdvanceBiologyMovementExpiry(DateTimeOffset now)
    {
        foreach (var entry in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology && e.AttributeFactory is not null).ToArray())
            while (entry.FactoryFrame?.ValidUntil is { } until && until <= now)
            {
                var age = until - epochUtc - entry.BornAt;
                if (entry.Ai is { } ai) ai.Advance(age, entry.Actor.IsAlive, SelectEnemy(entry, ai.State.TargetIdentity));
                else if (entry.Actor.IsAlive) entry.Patrol?.Advance(age);
                RefreshBiologyMovementSnapshot(entry, until);
            }
    }

    private void PublishBuffAttributeSnapshot(Entry player)
    {
        var previousRevision = player.Actor.OffensiveCacheRevision;
        RefreshPlayerAttributeSnapshot(player);
        if (player.Token is not { } token) return;
        var lease = new ScenePlayerLease(player.Actor.ActorId, token);
        // Already resolved cuts retain their captured total across Buff changes.
        // Equipment/core mutations still use their independent cache revision.
        if (playerOrdinaryAttacks.TryGetValue(lease, out var ordinary)
            && ordinary.Plan.SourceOffensiveCacheRevision == previousRevision)
            ordinary.Plan.SourceOffensiveCacheRevision = player.Actor.OffensiveCacheRevision;
        if (playerTargetSkills.TryGetValue(lease, out var skill)
            && skill.Plan.SourceOffensiveRevision == previousRevision
            && skill.Plan.Profile.SourceCache == player.Actor.OffensiveCache)
            skill.Plan = skill.Plan with { SourceOffensiveRevision = player.Actor.OffensiveCacheRevision };
    }

    // Explicit repair compares the sink's real Buff sources with all current
    // accepted producer snapshots. No per-attack macro scan is introduced.
    public bool ReconcilePlayerBuffAttributes(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            UpdateActors();
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            if (combatEffectOwners.TryGetValue(owner, out var runtime))
                player.BuffAttributes!.ApplySnapshot(owner, BuffAttributeProducer.Combat, runtime.AttributeRevision,
                    ProjectCombatBuffAttributes(player, runtime.AttributeSources(owner)));
            player.BuffAttributes!.Reconcile();
            RefreshPlayerAttributeSnapshot(player);
            return true;
        }
    }

    private void ClearDeadCombatBuffAttributes()
    {
        foreach (var owner in deadBuffOwners.ToArray())
        {
            if (!TryControlOwner(owner, out var entry) || entry!.Actor.IsAlive) { deadBuffOwners.Remove(owner); continue; }
            if (playerFury.TryGetValue(new(owner.ActorId, owner.Incarnation), out var fury)
                && (fury.CommittedTier is not null || fury.PendingUpdate is not null))
            {
                if (fury.Faulted) continue;
                // A pending tier add may have failed before death. Discard that
                // proposal instead of retrying an add onto the corpse. Retain
                // an already captured reset when SQLite is temporarily busy.
                if (fury.PendingUpdate is null || fury.PendingUpdate.Value != 0
                    || fury.PendingUpdate.ActiveAttackPercent != 0 || fury.PendingUpdate.EffectCommands.Any(c => c.Add))
                    fury.PendingUpdate = ResetFuryResources(fury);
                try
                {
                    CommitPlayerFuryUpdate(new(owner.ActorId, owner.Incarnation), entry, fury, fury.PendingUpdate);
                    fury.PendingUpdate = null;
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error)) { continue; }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is ArgumentException or InvalidDataException)
                {
                    fury.Faulted = true;
                    combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, "death-fury-attribute-cleanup: " + error.Message)
                    { Owners = [owner] });
                    while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
                    continue;
                }
            }
            if (!combatEffectOwners.TryGetValue(owner, out var runtime)) { deadBuffOwners.Remove(owner); continue; }
            // Death cleanup precedes this frame's runtime clock advancement.
            // End commands must create children at this scene time, not the
            // runtime's previous observed time (which can make them past due
            // before native Buff notification preparation).
            var proposal = runtime.PrepareRemoval(owner, runtime.Snapshot(owner).Select(e => e.Definition.EffectId).Distinct(), elapsed);
            if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal)) continue;
            var notifications = PrepareCombatBuffPublication(proposal);
            if (!TryCommitCombatEffects(proposal, () => { })) continue;
            foreach (var affected in proposal.ProposedKnownStates.Keys)
                if (TryControlOwner(affected, out var actor)) actor!.KnownEnchants = proposal.CommittedKnownStates![affected];
            ApplyCommittedCombatEffectControls(proposal);
            ApplyCommittedCombatBuffs(notifications);
            deadBuffOwners.Remove(owner);
        }
    }
}
