using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed record SceneMonsterSkillEvent(long Sequence, TimeSpan At, uint SourceId, Guid Incarnation,
    ScenePlayerLease Target, uint CastId, SceneMonsterSkillAction Action, ScenePoint Aim,
    SceneOrdinaryCombatEventKind Kind, int Slice, CandidateOrdinaryMeleeOutcome Outcome,
    int Amount, SceneHealthChange? Health)
{
    public ScenePlayerLease? SummonOwner { get; init; }
    public bool TargetIsBiology { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private readonly Queue<SceneMonsterSkillEvent> monsterSkillEvents = new();
    private long monsterSkillSequence;
    private uint nextMonsterCastId;

    private sealed class MonsterVictim(ScenePlayerLease lease)
    {
        public ScenePlayerLease Lease { get; } = lease;
        public CandidatePlayerTargetSkillDamageResult? Result { get; set; }
        public int[]? Damages { get; set; }
        public int NextSlice { get; set; }
        public CandidateEffectBatchProposal? Effects { get; set; }
        public IReadOnlyList<CurrentEffectBuffNotification>? Notifications { get; set; }
        public bool RootEffectsCommitted { get; set; }
        public uint? ShieldDamage { get; set; }
        public HealthAmount? ShieldHealth { get; set; }
    }
    private sealed class PendingMonsterSkill(SceneMonsterSkillAction action, ScenePlayerLease target,
        TimeSpan started, ScenePoint aim, uint castId)
    {
        public SceneMonsterSkillAction Action { get; } = action;
        public ScenePlayerLease Target { get; } = target;
        public TimeSpan Started { get; } = started;
        public TimeSpan ActionAt { get; } = started + action.Preparation;
        public bool ActionPublished { get; set; }
        public ScenePoint Aim { get; } = aim;
        public ScenePoint Origin { get; init; }
        public uint CastId { get; } = castId;
        public List<MonsterVictim>? Victims { get; set; }
        public CandidateCombatEffectRuntime? Effects { get; set; }
        public IReadOnlyDictionary<CombatEffectEntity, uint>? SourceKeys { get; set; }
    }

    // One scene clock/roll/HP owner, independent of AOI and connection count.
    public SceneCombatDispatchResult DispatchMonsterSkills()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            var dispatchPolicy = runtimePolicy?.Invoke() ?? policy;
            var started = 0;
            var cuts = 0;
            var faults = new List<SceneCombatFault>();
            foreach (var owner in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology).OrderBy(e => e.Actor.ActorId).ToArray())
            {
                if (ActorClockReserved(owner) || owner.MonsterSkill is { } reservedCast
                    && actors.TryGetValue(reservedCast.Target.ActorId, out var reservedVictim) && ActorClockReserved(reservedVictim)
                    || owner.Ai?.State.TargetIdentity is { } reservedTarget
                    && actors.TryGetValue(reservedTarget.ActorId, out var reservedPlayer) && ActorClockReserved(reservedPlayer)) continue;
                if (owner.Placement?.MonsterSkills is not { Attacker: not null, BodyRadius: not null } profile) continue;
                if (!MonsterCanCast(owner))
                {
                    CancelMonsterSkill(owner);
                    if (owner.Ai?.State.Phase is SceneOrdinaryAiPhase.Roam or SceneOrdinaryAiPhase.Return or SceneOrdinaryAiPhase.Dead)
                        owner.MonsterSkillSchedule.ClearQueue();
                    continue;
                }
                if (owner.MonsterSkill is null)
                {
                    var identity = owner.Ai!.State.TargetIdentity!;
                    var target = new ScenePlayerLease(identity.ActorId, identity.LeaseToken);
                    if (!TryPlayer(target, out var enemy) || !PlayerBusinessInterestEligible(enemy)) continue;
                    var phase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * owner.Actor.CurrentHp / owner.Actor.MaxHp);
                    owner.MonsterSkillSchedule.ObservePhase(phase);
                    if (phase < 0 || !AdvanceMonsterStage(owner, profile, phase)) continue;
                    if (profile.Actions.Count == 0 || owner.PendingAttack is not null || elapsed < owner.NextMonsterDecisionAt) continue;
                    owner.NextMonsterDecisionAt = elapsed + TimeSpan.FromMilliseconds(dispatchPolicy.AutomaticCombatTickMilliseconds);
                    var action = SelectMonsterSkill(owner, profile, phase,
                        candidate => MonsterInRange(owner, enemy, candidate, profile.BodyRadius.Value), out var dialogue);
                    if (action is null) continue;
                    // Local primary-hate target policy. V15 Spell+26 sign-bit
                    // random targeting has no qualified current field mapping;
                    // current original30 is DWORD+360, not that old BYTE.
                    owner.MonsterSkill = new(action, target, elapsed, enemy.Actor.Position, checked(++nextMonsterCastId))
                        { Origin = owner.Actor.Position };
                    RecordMonsterDialogue(owner, dialogue);
                    if (action.EffectGaps.Count == 0 && action.Definition.EffectIds.Count != 0 && profile.Effects is { } effects)
                    {
                        if (TrySelectCombatEffectRuntime(effects.Key, random => CreateOrdinarySpellEffectRuntime(effects.Programs, random), out var runtime)
                            && TryPrepareSpellParticipants(new CombatEffectEntity(owner.Actor.ActorId, owner.Incarnation), runtime!, out var keys))
                        { owner.MonsterSkill.Effects = runtime; owner.MonsterSkill.SourceKeys = keys; }
                        else faults.Add(new(owner.Actor.ActorId, target.ActorId, $"monster spell{action.Definition.SkillId}: effect-participants-unavailable", false));
                    }
                    owner.MonsterCooldowns[action.Definition.SkillId] = elapsed + action.Cooldown;
                    if (action.Definition.SharedCooldownKey != 0)
                        owner.MonsterGroupCooldowns[action.Definition.SharedCooldownKey] = elapsed + action.Cooldown;
                    if (action.Preparation > TimeSpan.Zero)
                        RecordMonsterSkill(owner, owner.MonsterSkill, target, SceneOrdinaryCombatEventKind.Preparing, -1,
                            CandidateOrdinaryMeleeOutcome.Hit, 0, null);
                    if (owner.MonsterSkill.Effects is { } movementRuntime
                        && !TryExecuteSpellMovement(movementRuntime, action.Definition.EffectIds,
                            new(owner.Actor.ActorId, owner.Incarnation), new(target.ActorId, target.Token)))
                        faults.Add(new(owner.Actor.ActorId, target.ActorId,
                            $"monster spell{action.Definition.SkillId}: movement-effect-proposal-unavailable", false));
                    SetActorMovementBlocked(owner, true);
                    started++;
                }
                var cast = owner.MonsterSkill;
                if (cast is null || elapsed < cast.ActionAt) continue;
                if (!cast.ActionPublished)
                {
                    RecordMonsterSkill(owner, cast, cast.Target, SceneOrdinaryCombatEventKind.Started, -1,
                        CandidateOrdinaryMeleeOutcome.Hit, 0, null);
                    cast.ActionPublished = true;
                }
                if (elapsed < cast.ActionAt + cast.Action.Hits[0]) continue;
                if (!TryPlayer(cast.Target, out var primary) || !PlayerBusinessInterestEligible(primary))
                { CancelMonsterSkill(owner); continue; }
                cast.Victims ??= SelectMonsterVictims(owner, cast, primary);
                var lineBarriers = new Dictionary<int, LinearSkillBarrier?>();
                foreach (var victim in cast.Victims)
                {
                    if (victim.NextSlice >= cast.Action.Hits.Count || elapsed < cast.ActionAt + cast.Action.Hits[victim.NextSlice]) continue;
                    if (!TryPlayer(victim.Lease, out var player) || !PlayerBusinessInterestEligible(player))
                    { victim.NextSlice = cast.Action.Hits.Count; continue; }
                    // An already published victim may have an unrelated real
                    // Map operation in progress. Keep its original slice for
                    // retry instead of observing the in-flight view or dropping
                    // that victim from the fixed cast.
                    if (ActorClockReserved(player)) continue;
                    if (player.CombatAuthority is null || player.CombatAuthorityFaulted
                        || !ScenePlayerCombatAuthority.Qualifies(player.Actor.Attributes?.Defensive)
                        || !EvaluateCombatQualification(player.CombatAuthority.EffectsQualified))
                    { victim.NextSlice = cast.Action.Hits.Count; continue; }
                    if (cast.Action.Definition.AreaShapeMode == 1)
                    {
                        if (!lineBarriers.TryGetValue(victim.NextSlice, out var barrier))
                        {
                            if (!TryReadLinearBarrier(owner, cast.Origin, cast.Aim, cast.Action.Definition.AreaShapeExtent,
                                cast.Action.Definition.MaximumRange, out barrier, out var lineReason, targetBiologies: false))
                            {
                                if (lineReason != "effect-participant-reservation-deferred")
                                {
                                    faults.Add(new(owner.Actor.ActorId, victim.Lease.ActorId, lineReason!, false));
                                    victim.NextSlice = cast.Action.Hits.Count;
                                }
                                continue;
                            }
                            lineBarriers[victim.NextSlice] = barrier;
                        }
                        if (IsBehindLinearBarrier(barrier, player))
                        {
                            RecordLinearBlock(barrier, cast.Action.Definition.SkillId, cast.CastId, victim.NextSlice++, [player.Actor.ActorId]);
                            continue;
                        }
                    }
                    if (DamageTransferParticipantsBlocked(player)) continue;
                    try
                    {
                        // Known effects and controls are scene-owned. Unknown source
                        // modifiers never receive an invented identity calculation.
                        if (!BiologyCombatEffectsQualified(owner))
                            throw new InvalidDataException("monster-source-effect-damage-adapter-unavailable");
                        if (victim.Result is null)
                        {
                            var cache = player.Actor.Attributes!.Defensive!;
                            // V15 986F50 normal entity forwards GetLevel; only
                            // ElfPet1291 substitutes another valid-level owner.
                            victim.Result = CombatDamageCalculator.Resolve(new BiologySkillDamageRequest(profile.Attacker,
                                new(checked((byte)cache.Level), checked((short)cache.Level), cache.Defence, cache.Dodge),
                                cast.Action.Definition.Damage,
                                new(player.Actor.Attributes!, new(SkillElement: cast.Action.Definition.Damage.Attribute,
                                    SkillGroup: cast.Action.Definition.SpellGroup,
                                    AttackerCategory: owner.Placement.CombatClassification?.Category), epochUtc + elapsed),
                                new(owner.AttributeFactory!.ReadSnapshot(epochUtc + elapsed),
                                    new(SkillElement: cast.Action.Definition.Damage.Attribute,
                                        SkillGroup: cast.Action.Definition.SpellGroup, SkillWeaponMask: cast.Action.Definition.WeaponMask,
                                        WeaponType: 0, TargetCategory: "hostile-player", TargetAttribute: 0), epochUtc + elapsed)), combatRandom);
                            victim.Damages = CombatDamageCalculator.Split(victim.Result.ResolvedDamage,
                                victim.Result.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? 1 : cast.Action.Hits.Count);
                        }
                        if (victim.NextSlice >= victim.Damages!.Length)
                        { victim.NextSlice = cast.Action.Hits.Count; continue; }
                        var damage = victim.Damages[victim.NextSlice];
                        var before = player.Actor;
                        var hp = PreviewCombatDamage(player, checked((uint)damage)).CurrentHp;
                        if (!victim.RootEffectsCommitted && victim.Result.Outcome != CandidateOrdinaryMeleeOutcome.Miss
                            && cast.Action.EffectKeys.Count == cast.Action.Hits.Count && cast.Action.EffectKeys[victim.NextSlice]
                            && cast.Effects is not null && victim.Effects is null)
                            PrepareMonsterSkillEffects(owner, player, cast, victim, hp);
                        if (victim.ShieldDamage is null)
                        {
                            var shieldProposal = victim.Effects;
                            var prepared = PrepareCombatDamage(player, checked((uint)damage), ref shieldProposal, new(Entity(owner), cast.Action.Definition.SkillId));
                            victim.Effects = shieldProposal;
                            victim.ShieldHealth = prepared; victim.ShieldDamage = prepared.PreparedDamage ?? 0;
                            if (shieldProposal is not null) victim.Notifications = PrepareCombatBuffPublication(shieldProposal,
                                victim.Notifications is { Count: > 0 } ? victim.Notifications : null);
                        }
                        hp = victim.ShieldHealth!.Value.CurrentHp;
                        SceneHealthChange? change = null;
                        CharacterInitialProfile? committedProfile = null;
                        ScenePersistedHealth<bool>? preparedPersisted = null;
                        void PreparePersisted()
                        {
                            ScenePersistedHealth<bool> persisted;
                            healthTransactionInProgress = true;
                            try { persisted = player.CombatAuthority.PersistForActor(player.CharacterId!.Value, before, hp); }
                            finally { healthTransactionInProgress = false; }
                            if (persisted.CurrentHp != hp || persisted.MaxHp != before.MaxHp)
                                throw new InvalidDataException("monster-skill-persistence-mismatch");
                            preparedPersisted = persisted;
                            committedProfile = persisted.CommittedProfile;
                        }
                        void CommitDamage()
                        {
                            if (preparedPersisted is null) PreparePersisted();
                            change = CommitHealth(player, hp, preparedPersisted!.MaxHp, owner.Actor.ActorId,
                                resolvedIncomingDamage: victim.ShieldDamage, healthResolution: victim.ShieldHealth?.Resolution);
                        }
                        if (victim.Effects is { } proposal)
                        {
                            if (!TryCommitCombatEffects(proposal, CommitDamage,
                                rewardHealth: [(player.Actor.ActorId, hp, owner.Actor.ActorId)], beforeJointHealth: PreparePersisted))
                            {
                                if (damageTransferAdmissionDeferred || rewardAdmissionDeferred) continue;
                                throw new InvalidDataException("monster-effect-proposal-stale");
                            }
                            foreach (var affected in proposal.ProposedKnownStates.Keys)
                                if (TryControlOwner(affected, out var entry)) entry!.KnownEnchants = proposal.CommittedKnownStates![affected];
                            ApplyCommittedCombatEffectControls(proposal);
                            ApplyCommittedCombatBuffs(victim.Notifications!);
                            victim.Effects = null;
                            victim.RootEffectsCommitted = true;
                        }
                        else CommitDamage();
                        // Effect attribute batches own their factory while committing HP.
                        // Refresh the persisted core only after those batches have unwound,
                        // retaining their accepted Buff contributions and producer watermark.
                        // Immediate effect damage/recovery may have followed the
                        // leading cut in the same memory-owned HP batch. Do not
                        // publish that cut's older HP as the final panel profile.
                        ApplyCommittedProfile(player, committedProfile is null ? null
                            : committedProfile with { CurrentHp = player.Actor.CurrentHp }, player.Actor.CurrentHp, before.MaxHp);
                        PublishBuffAttributeSnapshot(player);
                        RecordMonsterSkill(owner, cast, victim.Lease, SceneOrdinaryCombatEventKind.CutCommitted,
                            victim.NextSlice++, victim.Result.Outcome, before.GmGodMode ? 0 : damage, change);
                        victim.ShieldDamage = null; victim.ShieldHealth = null;
                        cuts++;
                    }
                    catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
                    { faults.Add(new(owner.Actor.ActorId, victim.Lease.ActorId, $"monster spell{cast.Action.Definition.SkillId}: storage {error.Message}", true)); }
                    catch (DamageTransferDeferredException) { continue; }
                    catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
                    {
                        victim.NextSlice = cast.Action.Hits.Count;
                        faults.Add(new(owner.Actor.ActorId, victim.Lease.ActorId, $"monster spell{cast.Action.Definition.SkillId}: {error.Message}", false));
                    }
                }
                if (cast.Victims.All(v => v.NextSlice >= cast.Action.Hits.Count) && elapsed >= cast.ActionAt + cast.Action.End)
                    owner.MonsterSkill = null;
            }
            UpdateActors();
            return new(started, cuts, faults.AsReadOnly());
        }
    }

    private bool BiologyCombatEffectsQualified(Entry owner)
        => BiologyCombatEffectsQualified(owner, out _);

    private static bool RejectBiologyCombatSource(out string? reason, string diagnostic)
    { reason = diagnostic; return false; }

    private bool BiologyCombatEffectsQualified(Entry owner, out string? reason)
    {
        reason = null;
        EnsureBiologyAttributeFactory(owner, new(owner.Actor.ActorId, owner.Incarnation));
        var frame = owner.AttributeFactory!.ReadSnapshot(epochUtc + elapsed);
        if (!frame.CanCalculateCombat || frame.Core?.Biology is null) return RejectBiologyCombatSource(out reason, "biology-core-unavailable");
        if (!owner.KnownEnchants.IsComplete) return RejectBiologyCombatSource(out reason, "known-enchants-incomplete");
        var entity = new CombatEffectEntity(owner.Actor.ActorId, owner.Incarnation);
        if (!combatEffectOwners.TryGetValue(entity, out var runtime))
            return owner.KnownEnchants.Stacks.Count == 0 || RejectBiologyCombatSource(out reason, "nonempty-known-enchants-without-runtime");
        if (runtime.IsClockFaulted(entity)) return RejectBiologyCombatSource(out reason, "source-runtime-clock-faulted");
        var instances = runtime.Snapshot(entity);
        var groups = instances.GroupBy(i => SceneEnchantIdentity.Key(i.Definition)).ToArray();
        if (groups.Any(group => group.Select(instance => instance.Stack).Distinct().Count() != 1))
            return RejectBiologyCombatSource(out reason, "source-runtime-same-namespace-stack-ambiguous");
        var known = groups.ToDictionary(group => group.Key, group => group.First().Stack);
        // External/unknown enchant state cannot silently pass as empty.
        if (known.Count != owner.KnownEnchants.Stacks.Count
            || owner.KnownEnchants.Stacks.Any(p => known.GetValueOrDefault(p.Key) != p.Value))
            return RejectBiologyCombatSource(out reason, "source-runtime-and-known-stacks-differ");
        // The ledger must own every active attribute source. Actual selection
        // and formula capability are checked by the common damage entry.
        foreach (var state in runtime.AttributeSources(entity).Where(state => state.BasicAttributes.Count != 0))
            if (owner.BuffAttributes?.QualifiesCombatAttributeSource(entity, state.Instance, frame, elapsed) != true)
                return RejectBiologyCombatSource(out reason, $"basic-source-not-installed-or-effective/effect{state.Instance.Definition.EffectId}"
                    + $"/instance{state.Instance.InstanceId:N}/expires{state.Instance.ExpiresAt}/now{elapsed}");
        return true;
    }

    private void CancelMonsterSkill(Entry owner)
    {
        if (owner.MonsterSkill is not { } cast) return;
        RecordMonsterSkill(owner, cast, cast.Target, SceneOrdinaryCombatEventKind.Cancelled, -1,
            CandidateOrdinaryMeleeOutcome.Hit, 0, null);
        owner.MonsterSkill = null;
    }

    private void PrepareMonsterSkillEffects(Entry owner, Entry player, PendingMonsterSkill cast, MonsterVictim victim, uint afterHp)
    {
        var definition = cast.Action.Definition;
        var caster = new CombatEffectEntity(owner.Actor.ActorId, owner.Incarnation);
        var target = new CombatEffectEntity(player.Actor.ActorId, player.Token!.Value);
        var execution = cast.Effects!.BeginExecution(elapsed, PreviewCombatAttributes);
        var incoming = PrepareCombatDamage(player, checked((uint)victim.Damages![victim.NextSlice]), execution, new(caster, definition.SkillId));
        afterHp = incoming.CurrentHp;
        victim.ShieldHealth = incoming; victim.ShieldDamage = incoming.PreparedDamage ?? 0;
        var gates = definition.EffectIds.Where(id => id != 0).ToDictionary(id => id,
            _ => new CandidateSpellRootEffectEligibility(afterHp > 0, true,
                "Local normal player victim after base damage; V15 ordinary biology-to-player root candidate"));
        var roots = CandidatePlayerSpellEffectRoots.Create(definition, caster, target, definition.FormulaKey,
            new(0, 0, "Known empty biology spell/group duration modifiers"), gates,
            new(caster, target, victim.Result!.ResolvedDamage, victim.Result.Outcome, afterHp)
            {
                CanReceiveDamage = !player.Actor.GmGodMode,
                // Siphon is based on this slice's prepared real HP loss,
                // after shields/floors/transfers, not the whole cast result.
                // This receipt belongs to the same leading HP proposal.
                ActualDamage = checked((int)incoming.ActualAmount), SpellSource = definition,
                CastId = cast.CastId, SliceIndex = victim.NextSlice
            });
        execution.ApplyBatch(roots);
        var proposal = execution.Seal();
        if (!proposal.CanCommit || !ValidateCombatEffectControlProposal(proposal))
            throw new InvalidDataException(proposal.Result.Reason ?? "monster-effect-proposal-unavailable");
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
            transition => cast.SourceKeys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
            "Current monster spell root; opaque common incarnation source key");
        var notifications = CombatEffectBuffNotifications.Prepare(proposal.Result, elapsed, bindings);
        victim.Notifications = PrepareCombatBuffPublication(proposal, notifications);
        victim.Effects = proposal;
    }

    private bool MonsterCanCast(Entry e) => e.Actor.IsAlive && !e.IsMovingInvulnerable && elapsed >= e.NativeFloatUntil
        && e.Ai is { State.Phase: SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution } ai
        && !ai.IsKeepingDistance && !ai.Profile.CandidateFlags.NoAttack && ai.State.TargetIdentity is not null
        && e.CombatControls.TryGet(CandidateEffectControl.NoMagic, out var magic) && magic == 0
        && e.CombatControls.TryGet(CandidateEffectControl.NoKungfu, out var kungfu) && kungfu == 0;

    private SceneMonsterSkillAction? SelectMonsterSkill(Entry owner, SceneMonsterSkillProfile profile, int phase,
        Func<SceneMonsterSkillAction, bool> admitted, out string? dialogue)
    {
        dialogue = null;
        var timedId = owner.MonsterSkillSchedule.TakeTimedSelection(profile.Phases, phase, elapsed - owner.BornAt,
            id => profile.KnownSkillIds?.Contains(id) ?? profile.Actions.ContainsKey(id));
        if (timedId is { Refilled: true }) RecordMonsterDialogue(owner, profile.Phases[phase].TimedDialogue);
        if (timedId is { } selected && Ready(selected.SkillId, out var timed)) return timed;
        var draw = CombatDamageMath.Draw(combatRandom, 100);
        var battleId = CandidateMonsterSkillSchedule.SelectBattleSelection(profile.Phases, phase, draw, id => Ready(id, out _));
        if (battleId is not { } battle) return null;
        dialogue = profile.Phases[battle.Phase].BattleDialogue;
        return profile.Actions[battle.SkillId];

        bool Ready(ushort id, out SceneMonsterSkillAction? action)
        {
            return profile.Actions.TryGetValue(id, out action) && SceneMonsterSkillAction.SupportsPlayerTarget(action.Definition)
                && admitted(action) && elapsed >= owner.MonsterCooldowns.GetValueOrDefault(id)
                && (action.Definition.SharedCooldownKey == 0 || elapsed >= owner.MonsterGroupCooldowns.GetValueOrDefault(action.Definition.SharedCooldownKey));
        }
    }

    private bool MonsterInRange(Entry source, Entry target, SceneMonsterSkillAction action, float bodyRadius)
    {
        var range = action.Definition.MaximumRange + bodyRadius + policy.PlayerAiRadius;
        return range >= 0 && float.IsFinite(range)
            && LocalScenePatrolPosition.DistanceSquared(source.Actor.Position, target.Actor.Position) <= range * range;
    }

    private List<MonsterVictim> SelectMonsterVictims(Entry source, PendingMonsterSkill cast, Entry primary)
    {
        // Reuse the scene's actual published-player eligibility: initializing
        // and retiring incarnations cannot enter a fixed enemy AoE membership.
        // A published player's temporary reservation is handled at its slice.
        var radius = cast.Action.Definition.AreaShapeExtent;
        if (cast.Action.Definition.AreaShapeMode == 1)
            return actors.Values.Where(e => PlayerBusinessInterestEligible(e)
                && ScenePlayerTargetSkillAreaPolicy.ContainsLine(cast.Origin, cast.Aim, e.Actor.Position, radius,
                    cast.Action.Definition.MaximumRange, policy.PlayerAiRadius))
                .OrderBy(e => e.Actor.ActorId).Select(e => new MonsterVictim(new(e.Actor.ActorId, e.Token!.Value))).ToList();
        if (cast.Action.Definition.TargetMode == 4 && radius <= 0) return [new(cast.Target)];
        // Explicit local target-centered circle candidate for current mode4/5.
        // Other shape/relationship families are diagnosed in the catalog.
        if (radius <= 0) return [new(cast.Target)];
        return actors.Values.Where(e => PlayerBusinessInterestEligible(e)
            && ScenePlayerTargetSkillAreaPolicy.Contains(cast.Aim, e.Actor.Position, radius, policy.PlayerAiRadius))
            .OrderBy(e => e.Actor.ActorId).Select(e => new MonsterVictim(new(e.Actor.ActorId, e.Token!.Value))).ToList();
    }

    private void RecordMonsterSkill(Entry owner, PendingMonsterSkill cast, ScenePlayerLease target,
        SceneOrdinaryCombatEventKind kind, int slice, CandidateOrdinaryMeleeOutcome outcome, int amount, SceneHealthChange? health)
    {
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && outcome == CandidateOrdinaryMeleeOutcome.Critical
            && (health?.ResolvedIncomingDamage ?? health?.ActualDamage ?? 0) > 0)
            QueueEquipmentCritical(new(owner.Actor.ActorId, owner.Incarnation), new(target.ActorId, target.Token),
                cast.Action.Definition.Damage.Attribute == 0);
        monsterSkillEvents.Enqueue(new(++monsterSkillSequence, elapsed, owner.Actor.ActorId, owner.Incarnation,
            target, cast.CastId, cast.Action, cast.Aim, kind, slice, outcome,
            checked((int)(health?.ResolvedIncomingDamage ?? (uint)amount)), health));
        while (monsterSkillEvents.Count > CombatJournalLimit) monsterSkillEvents.Dequeue();
    }
}
