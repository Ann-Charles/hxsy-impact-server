namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class OwnedSummon(ScenePlayerLease owner, uint effectId, CandidateCombatEffectRuntime runtime,
        SceneMonsterSkillProfile profile)
    {
        public ScenePlayerLease Owner { get; } = owner;
        public uint EffectId { get; } = effectId;
        public CandidateCombatEffectRuntime Runtime { get; } = runtime;
        public SceneMonsterSkillProfile Profile { get; } = profile;
        public HashSet<ushort> DisabledAutomaticSkills { get; } = [];
        public EidolonCommandControl? EidolonControl { get; init; }
        public OwnedCoordinatedCast? CoordinatedCast { get; set; }
        public SceneMonsterSkillAction? Forced { get; set; }
        public SceneMonsterSkillAction? QueuedAction { get; set; }
        public CombatEffectEntity? ForcedTarget { get; set; }
        public CombatEffectEntity? CommandedTarget { get; set; }
        public TimeSpan NextAt { get; set; }
        public TimeSpan LastMotionAt { get; set; }
        public (ushort Skill, CombatEffectEntity Target, string Reason)? LastApproachFailure { get; set; }
        public OwnedCast? Cast { get; set; }
        public ushort BirthType { get; init; }
        public uint TemplateGroup { get; init; }
        public CombatEffectEntity LifetimeOwner { get; init; }
        public Guid? SourceInstanceId { get; init; }
        public CandidateOwnedSummonBirthSource? BirthSource { get; init; }
        public CandidateEffectSummonCommand? BirthCommand { get; init; }
        public bool IndependentLifetime { get; init; }
        public TimeSpan BornAt { get; init; }
        public bool Stationary { get; init; }
        public bool PassiveFollower { get; init; }
    }
    private sealed class OwnedCast(SceneMonsterSkillAction action, CombatEffectEntity target, uint castId,
        TimeSpan started, ScenePoint aim)
    {
        public SceneMonsterSkillAction Action { get; } = action;
        public CombatEffectEntity Target { get; } = target;
        public uint CastId { get; } = castId;
        public TimeSpan Started { get; } = started;
        public ScenePoint Aim { get; } = aim;
        public ScenePoint Origin { get; init; }
        public bool LinearBlocked { get; set; }
        public int Slice { get; set; }
        public CandidatePlayerTargetSkillDamageResult? Result { get; set; }
        public int[]? Damage { get; set; }
        public Dictionary<CombatEffectEntity, OwnedCast>? AreaVictims { get; set; }
    }
    // V15 types0/9 share the ordinary-pet slot; traps and plural pets use
    // their own type slots. Birth type is distinct from the macro selector.
    private static ushort OwnedSummonSlot(ushort type) => type == 9 ? (ushort)0 : type;
    internal IReadOnlyList<(CandidateCombatEffectRuntime Runtime, CombatEffectEntity Owner, Guid Instance)> ReadOwnedSummonSources(
        CombatEffectEntity owner, ushort birthType, uint? templateGroup = null)
    {
        lock (gate)
            return actors.Values.Where(e => e.Actor.IsAlive && e.Summon is { SourceInstanceId: not null } s
                    && s.Owner == new ScenePlayerLease(owner.ActorId, owner.Incarnation)
                    && OwnedSummonSlot(s.BirthType) == OwnedSummonSlot(birthType))
                .Where(e => templateGroup is null || e.Summon!.TemplateGroup == templateGroup)
                .Select(e => (e.Summon!.Runtime, e.Summon.LifetimeOwner, e.Summon.SourceInstanceId!.Value)).Distinct().ToArray();
    }
    internal CombatEffectEntity? ReadEffectPetOwner(CombatEffectEntity pet)
    {
        lock (gate)
            return TryControlOwner(pet, out var entry) && entry!.Summon is { } summon
                && TryPlayer(summon.Owner, out var owner) && owner.Actor.IsAlive
                ? new(summon.Owner.ActorId, summon.Owner.Token) : null;
    }
    private SceneMonsterSkillAction? DefaultOwnedAction(Entry pet)
    {
        var profile = pet.Summon!.Profile;
        if (profile.IdleOwned) return null;
        if (pet.Summon.EidolonControl is { AttackEnabled: false }) return null;
        if (profile.OwnedAutomaticActions.Count != 0)
            return profile.OwnedAutomaticActions.Where(id => profile.Actions.ContainsKey(id)
                    && !pet.Summon.DisabledAutomaticSkills.Contains(id)
                    && (pet.Summon.EidolonControl is not { } control || profile.OwnedCommandActions.Any(command =>
                        command.Value == id && control.AutomaticOperations.Contains(command.Key))))
                .Select(id => profile.Actions[id])
                .FirstOrDefault(action => OwnedSkillReady(pet, action));
        var phase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, pet.Actor.CurrentHp * 100f / pet.Actor.MaxHp);
        var timed = pet.MonsterSkillSchedule.TakeTimedSelection(profile.Phases, phase, ActorAge(pet), profile.Actions.ContainsKey);
        if (timed is not null) return profile.Actions[timed.SkillId];
        return profile.Phases.Select(p => p.BattleSkillId).Where(profile.Actions.ContainsKey)
            .Select(id => profile.Actions[id]).FirstOrDefault();
    }
    private bool OwnedSummonSourceAlive(OwnedSummon summon)
        => summon.SourceInstanceId is not { } instance
            || summon.Runtime.RegisteredOwners.Contains(summon.LifetimeOwner)
            && summon.Runtime.Snapshot(summon.LifetimeOwner).Any(e => e.InstanceId == instance
                && (e.ExpiresAt is null || e.ExpiresAt > elapsed));
    private void RetireInvalidOwnedSummons()
    {
        foreach (var pet in actors.Values.Where(e => e.Actor.IsAlive && e.Summon is not null).ToArray())
            if (!TryPlayer(pet.Summon!.Owner, out var owner) || !owner.Actor.IsAlive || !OwnedSummonSourceAlive(pet.Summon))
                RetireOwnedSummon(pet);
    }

    private void ApplyPlayerSummonPartnerEffect(ScenePlayerLease source, ScenePlayerTargetSkillProfile profile)
    {
        foreach (var pet in actors.Values.Where(e => e.Actor.IsAlive && e.Summon?.Owner == source).ToArray())
        {
            var entity = new CombatEffectEntity(pet.Actor.ActorId, pet.Incarnation);
            var caster = profile.ShurikenPartnerOriginalCaster ? new(source.ActorId, source.Token) : entity;
            var runtime = pet.Summon!.Runtime;
            if (!TryPrepareSpellParticipants(caster, runtime, out _)) continue;
            var proposal = runtime.PrepareBatch([new(profile.ShurikenPartnerEffect, caster, entity, profile.Attacker.Level, 1,
                profile.ShurikenPartnerDuration)], elapsed);
            if (!proposal.Result.Accepted || !TryCommitCombatEffectStateCore(proposal, null, null, false))
                Console.WriteLine($"[{DateTimeOffset.Now:O}] owned summon partner effect deferred: skill={profile.Definition.SkillId}, "
                    + $"effect={profile.ShurikenPartnerEffect}, reason={proposal.Result.Reason ?? "partner-effect-action-unqualified"}");
        }
    }

    private LocalScenePlacement PrepareOwnedSummonStats(Entry owner, LocalScenePlacement placement,
        IReadOnlyList<int> rates, SceneBiologyDefinition definition)
    {
        var profile = placement.MonsterSkills ?? throw new InvalidDataException("owned-summon-skill-profile-unavailable");
        var attacker = profile.Attacker ?? throw new InvalidDataException("owned-summon-attacker-unavailable");
        var frame = owner.Actor.Attributes?.Core ?? throw new InvalidDataException("owned-summon-boss-attributes-unavailable");
        var axes = new[] { frame.MainSkillAttack ?? frame.MainWeaponAttack, frame.Critical, frame.Speed,
            checked((int?)frame.MaxHp), frame.Defence, frame.Dodge };
        if (axes.Any(v => v is null) || rates.Count != 6) throw new InvalidDataException("owned-summon-inherited-axes-unavailable");
        int Add(int axis, int baseline, int maximum) => Math.Clamp(checked(baseline
            + CombatDamageMath.Round(axes[axis]!.Value * (rates[axis] / 100f))), 0, maximum);
        var maxHp = checked((uint)Math.Max(1, Add(3, checked((int)placement.InitialMaxHp!.Value), int.MaxValue)));
        var changed = attacker with { FinalMagicDamage = Add(0, attacker.FinalMagicDamage, 99999999),
            FinalCritical = Add(1, attacker.FinalCritical, 99999) };
        var baseline = CandidateBiologyAttributeCalculator.Calculate(definition.CandidateCombat!, definition.TemplateLevel!.Value,
            CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects, CandidateBiologyAttributeParameters.V15Defaults);
        var dodge = definition.RawFields[22].Length == 0 ? 0 : int.Parse(definition.RawFields[22], System.Globalization.CultureInfo.InvariantCulture);
        baseline = baseline with { FinalAttack = changed.FinalMagicDamage, FinalCritical = changed.FinalCritical,
            FinalRecover = Add(2, baseline.FinalRecover, 99999), FinalDefence = Add(4, baseline.FinalDefence, 99999) };
        var defence = new SceneBiologyPlayerCombatProfile(new(attacker.Level, attacker.ValidLevel,
            baseline.FinalDefence, Add(5, dodge, 99999)), checked((uint)dodge), definition.RawFields[22].Length == 0,
            definition.ClientId, definition.CandidateCombat!.SourceSha256) { TemplateAttributes = baseline, BodyRadius = profile.BodyRadius };
        return placement with { InitialMaxHp = maxHp, MonsterSkills = profile with { Attacker = changed },
            TargetCombatProfile = defence, TargetTemplateAttribute = definition.TemplateAttribute };
    }

    public int DispatchOwnedSummonSkills()
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            int committed = DispatchScriptedNpcSkills();
            foreach (var pet in actors.Values.Where(e => e.Summon is not null && e.Actor.IsAlive).ToArray())
            {
                var summon = pet.Summon!;
                if (ActorClockReserved(pet)) continue;
                if (pet.Actor.BirthMotion is { } greeting && elapsed < greeting.EndsAt)
                { summon.LastMotionAt = elapsed; continue; }
                if (!TryPlayer(summon.Owner, out var owner) || !owner.Actor.IsAlive
                    || !OwnedSummonSourceAlive(summon))
                { RetireOwnedSummon(pet); continue; }
                if (summon.CoordinatedCast is { } coordinated)
                {
                    if (elapsed < coordinated.EndsAt) { summon.LastMotionAt = elapsed; continue; }
                    summon.CoordinatedCast = null;
                }
                if (pet.EidolonOwner is not null && KeepEidolonNearOwner(pet, owner)) continue;
                if (pet.IsMovingInvulnerable || !pet.CombatControls.IsComplete
                    || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoAttack) > 0
                    || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) > 0)
                {
                    CancelOwnedSummonAction(pet);
                    var age = elapsed - summon.LastMotionAt; summon.LastMotionAt = elapsed;
                    if (!summon.Stationary) AdvanceOwnedSummonMotion(pet, owner.Actor.Position,
                        (summon.Profile.BodyRadius ?? 0) + policy.PlayerAiRadius, age);
                    continue;
                }
                if (summon.PassiveFollower)
                {
                    var age = elapsed - summon.LastMotionAt; summon.LastMotionAt = elapsed;
                    AdvanceOwnedSummonMotion(pet, owner.Actor.Position, (summon.Profile.BodyRadius ?? 0) + policy.PlayerAiRadius, age);
                    continue;
                }
                if (summon.Profile.IdleOwned && summon.Cast is null && summon.Forced is null)
                {
                    // Exact empty current AI still retains its owner/source
                    // lifetime and replacement slot. It never attacks a target
                    // merely because the summoning player selected one.
                    summon.LastMotionAt = elapsed;
                    continue;
                }
                if (summon.Stationary && summon.Profile.BirthEffectEmitterOnly && summon.Cast is null && summon.Forced is null)
                    continue; // Qualified birth/effect clocks advance through the shared runtime, without a fabricated AI action.
                if (summon.Cast is null && summon.Forced is null && elapsed < summon.NextAt) continue;
                var selectedAction = summon.Cast?.Action ?? summon.Forced ?? (summon.QueuedAction ??= DefaultOwnedAction(pet));
                if (selectedAction is null && summon.Profile.OwnedAutomaticActions.Count != 0)
                {
                    var age = elapsed - summon.LastMotionAt; summon.LastMotionAt = elapsed;
                    if (!summon.Stationary) AdvanceOwnedSummonMotion(pet, owner.Actor.Position,
                        (summon.Profile.BodyRadius ?? 0) + policy.PlayerAiRadius, age);
                    continue;
                }
                var utility = selectedAction?.IsOwnedUtility ?? false;
                var pinned = summon.Cast?.Target ?? summon.ForcedTarget;
                if (pinned is { } exact && (!TryControlOwner(exact, out var pinnedEntry) || !pinnedEntry!.Actor.IsAlive))
                { summon.Cast = null; summon.Forced = null; summon.ForcedTarget = null; continue; }
                var selectedTargetId = TryResolvePlayerSelectedTargetCore(summon.Owner, out var selection, out _, out _)
                    ? selection.Target.ActorId : 0;
                var targetId = pinned?.ActorId ?? (utility ? 0
                    : summon.CommandedTarget?.ActorId ?? selectedTargetId);
                if (pinned is null && !utility && summon.CommandedTarget is { } commanded
                    && (!TryControlOwner(commanded, out var commandedEntry) || !commandedEntry!.Actor.IsAlive))
                { summon.CommandedTarget = null; targetId = selectedTargetId; }
                if (utility && targetId == 0) targetId = selectedAction!.Definition.TargetMode is 1 or 3
                    ? pet.Actor.ActorId : summon.Owner.ActorId;
                if (summon.Stationary && !utility && summon.Cast is null && selectedAction is { } ranged)
                    targetId = actors.Values.Where(e => e.Actor.IsAlive && e.Actor.IsOffensiveTarget && !e.IsMovingInvulnerable
                            && LocalScenePatrolPosition.DistanceSquared(pet.Actor.Position, e.Actor.Position)
                                <= ranged.Definition.MaximumRange * ranged.Definition.MaximumRange)
                        .OrderBy(e => LocalScenePatrolPosition.DistanceSquared(pet.Actor.Position, e.Actor.Position))
                        .ThenBy(e => e.Actor.ActorId).Select(e => e.Actor.ActorId).FirstOrDefault();
                var motionAge = elapsed - summon.LastMotionAt;
                summon.LastMotionAt = elapsed;
                if (!actors.TryGetValue(targetId, out var victim) || !victim.Actor.IsAlive
                    || pet.EidolonOwner is not null && !EidolonWithinOwnerLeash(owner, victim.Actor.Position)
                    || (utility ? !FriendlyPlayers(pet, victim) : !victim.Actor.IsOffensiveTarget))
                {
                    summon.Cast = null;
                    if (pinned is not null) { summon.Forced = null; summon.ForcedTarget = null; }
                    if (!summon.Stationary)
                        AdvanceOwnedSummonMotion(pet, owner.Actor.Position, summon.Profile.BodyRadius!.Value + policy.PlayerAiRadius, motionAge);
                    continue;
                }
                if (ActorClockReserved(owner) || ActorClockReserved(victim)) continue;
                try
                {
                    if (summon.Cast is null)
                    {
                        if (elapsed < summon.NextAt) continue;
                        var action = selectedAction;
                        if (action is null) throw new InvalidDataException("owned-summon-current-ai-action-unavailable");
                        if (!OwnedSkillReady(pet, action))
                        { summon.Forced = null; summon.ForcedTarget = null; summon.QueuedAction = null; continue; }
                        var reach = SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(action.Definition)
                            ? action.Definition.AreaShapeExtent : action.Definition.MaximumRange;
                        if (LocalScenePatrolPosition.DistanceSquared(pet.Actor.Position, victim.Actor.Position)
                            > reach * reach)
                        {
                            if (!summon.Stationary)
                            {
                                var approachRange = OwnedSummonApproachRange(pet.Actor.Position, victim.Actor.Position, reach);
                                var reason = AdvanceOwnedSummonMotion(pet, victim.Actor.Position, approachRange, motionAge);
                                if (reason is not null)
                                    RecordOwnedSummonApproachFailure(pet, victim, action, reach, approachRange, reason);
                            }
                            continue;
                        }
                        StopOwnedSummonMotion(pet);
                        summon.LastApproachFailure = null;
                        summon.Forced = null; summon.ForcedTarget = null; summon.QueuedAction = null;
                        pet.MonsterCooldowns[checked((ushort)action.Definition.SkillId)] = elapsed + action.Cooldown;
                        if (action.Definition.SharedCooldownKey != 0)
                            pet.MonsterGroupCooldowns[action.Definition.SharedCooldownKey] = elapsed + action.Cooldown;
                        summon.Cast = new(action, new(victim.Actor.ActorId, victim.Token ?? victim.Incarnation), checked(++nextMonsterCastId), elapsed, victim.Actor.Position)
                            { Origin = pet.Actor.Position };
                        RecordOwnedSummonSkill(pet, summon, summon.Cast, SceneOrdinaryCombatEventKind.Started, 0, 0, null);
                    }
                    var cast = summon.Cast;
                    if (cast.Target.ActorId != victim.Actor.ActorId || cast.Target.Incarnation != (victim.Token ?? victim.Incarnation))
                    { summon.Cast = null; continue; }
                    if (elapsed < cast.Started + cast.Action.Hits[cast.Slice]) continue;
                    if (SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(cast.Action.Definition)
                        || SceneMonsterSkillAction.IsOwnedCenteredUtilityDefinition(cast.Action.Definition)
                        || SceneMonsterSkillAction.IsOwnedTargetAreaDefinition(cast.Action.Definition))
                    {
                        cast.AreaVictims ??= ReadOwnedSummonAreaTargets(pet, victim, cast.Action.Definition, cast.Origin, cast.Aim)
                            .ToDictionary(entity => entity, entity => new OwnedCast(cast.Action, entity, cast.CastId, cast.Started, cast.Aim)
                                { Origin = cast.Origin });
                        LinearSkillBarrier? lineBarrier = null;
                        if (!utility && cast.Action.Definition.AreaShapeMode == 1
                            && !TryReadLinearBarrier(pet, cast.Origin, cast.Aim, cast.Action.Definition.AreaShapeExtent,
                                cast.Action.Definition.MaximumRange, out lineBarrier, out var lineReason))
                        {
                            if (lineReason == "effect-participant-reservation-deferred") continue;
                            throw new InvalidDataException(lineReason);
                        }
                        foreach (var (entity, areaCast) in cast.AreaVictims)
                        {
                            if (!TryControlOwner(entity, out var areaTarget) || !areaTarget!.Actor.IsAlive
                                || utility && !FriendlyPlayers(pet, areaTarget) || areaCast.Slice > cast.Slice) continue;
                            if (IsBehindLinearBarrier(lineBarrier, areaTarget))
                            {
                                RecordLinearBlock(lineBarrier, cast.Action.Definition.SkillId, cast.CastId, areaCast.Slice++, [areaTarget.Actor.ActorId]);
                                continue;
                            }
                            if (ActorClockReserved(areaTarget)) continue;
                            if (!TryCommitBiologySkillSlice(pet, areaTarget, summon.Profile, summon.Runtime, areaCast,
                                utility, summon.Owner.ActorId, out var areaHealth, out var areaDamage, lineBarrier, lineGeometryQualified: true)) continue;
                            RecordOwnedSummonSkill(pet, summon, areaCast, SceneOrdinaryCombatEventKind.CutCommitted,
                                areaCast.Slice++, areaDamage, areaHealth);
                            committed++;
                        }
                        if (cast.AreaVictims.Any(pair => pair.Value.Slice <= cast.Slice
                            && TryControlOwner(pair.Key, out var pendingTarget) && pendingTarget!.Actor.IsAlive
                            && (!utility || FriendlyPlayers(pet, pendingTarget)))) continue;
                        if (++cast.Slice == cast.Action.Hits.Count)
                        { summon.NextAt = OwnedCastRecovery(summon, cast); summon.Cast = null; }
                        continue;
                    }
                    if (!TryCommitBiologySkillSlice(pet, victim, summon.Profile, summon.Runtime, cast, utility,
                        summon.Owner.ActorId, out var health, out var damage)) continue;
                    if (!cast.LinearBlocked)
                        RecordOwnedSummonSkill(pet, summon, cast, SceneOrdinaryCombatEventKind.CutCommitted, cast.Slice, damage, health);
                    committed++;
                    if (++cast.Slice == cast.Action.Hits.Count)
                    { summon.NextAt = OwnedCastRecovery(summon, cast); summon.Cast = null; }
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
                {
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] owned summon skill deferred: actor={pet.Actor.ActorId}, template={pet.Actor.BiologyId}, reason={error.Message}");
                    summon.Cast = null; summon.NextAt = elapsed + TimeSpan.FromSeconds(1);
                }
            }
            return committed;
        }
    }
    private static TimeSpan OwnedCastRecovery(OwnedSummon summon, OwnedCast cast)
        => cast.Started + (summon.Profile.OwnedAutomaticActions.Count != 0 || cast.Action.End > cast.Action.Cooldown
            ? cast.Action.End : cast.Action.Cooldown);
    private void RetireOwnedSummon(Entry pet)
    {
        pet.RewardOwnerCharacterId = null; CommitHealth(pet, 0, pet.Actor.MaxHp, null);
        biologyDeaths[pet.Actor.ActorId] = biologyDeaths[pet.Actor.ActorId] with { IsToolRemoval = true, RewardOwnerCharacterId = null };
    }
    private void StopOwnedSummonMotion(Entry pet)
    {
        if (pet.Actor.PatrolMotion is { IsMoving: true } motion)
        {
            pet.Actor = pet.Actor with { PatrolMotion = motion with { Goal = pet.Actor.Position, IsMoving = false, Revision = motion.Revision + 1 } };
            version++;
        }
    }
    // A float32 endpoint projected exactly onto the cast boundary can round
    // outside it and then project to itself forever. Only the motion goal is
    // inset by current coordinate precision; the actual cast-range test above
    // remains unchanged. No collision, body or target qualification is bypassed.
    private static float OwnedSummonApproachRange(ScenePoint source, ScenePoint target, float reach)
    {
        if (!float.IsFinite(reach) || reach < 0 || !float.IsFinite(source.X) || !float.IsFinite(source.Y)
            || !float.IsFinite(target.X) || !float.IsFinite(target.Y))
            throw new InvalidDataException("owned-summon-approach-range-or-position-unqualified");
        static float Step(float value) => MathF.BitIncrement(MathF.Abs(value)) - MathF.Abs(value);
        var precision = MathF.Max(MathF.Max(Step(source.X), Step(source.Y)), MathF.Max(Step(target.X), Step(target.Y)));
        if (!float.IsFinite(precision) || precision <= 0)
            throw new InvalidDataException("owned-summon-approach-coordinate-precision-unavailable");
        return MathF.Max(0, reach - MathF.Min(reach, precision * 4));
    }

    private void RecordOwnedSummonApproachFailure(Entry pet, Entry target, SceneMonsterSkillAction action,
        float reach, float approachRange, string reason)
    {
        var summon = pet.Summon!;
        var failure = (checked((ushort)action.Definition.SkillId), Entity(target), reason);
        if (summon.LastApproachFailure == failure) return;
        summon.LastApproachFailure = failure;
        var identities = FormattableString.Invariant($"actor={pet.Actor.ActorId}:{pet.Incarnation:N}, owner={summon.Owner.ActorId}:{summon.Owner.Token:N}, skill={action.Definition.SkillId}, target={target.Actor.ActorId}:{target.Incarnation:N}");
        var positions = FormattableString.Invariant($"position={pet.Actor.Position.X:R},{pet.Actor.Position.Y:R}, goal={target.Actor.Position.X:R},{target.Actor.Position.Y:R}");
        var geometry = FormattableString.Invariant($"reach={reach:R}, approachRange={approachRange:R}, distanceSquared={LocalScenePatrolPosition.DistanceSquared(pet.Actor.Position, target.Actor.Position):R}");
        Console.WriteLine($"[{DateTimeOffset.Now:O}] owned summon approach deferred: {identities}, {positions}, {geometry}, reason={reason}");
    }

    private string? AdvanceOwnedSummonMotion(Entry pet, ScenePoint goal, float stopRange, TimeSpan age)
    {
        // Local friendly follow policy, current sourced speed and common SMP
        // clipping. Missing speed/collision never produces teleport movement.
        if (age <= TimeSpan.Zero || sceneCollision is null || pet.Placement?.RunSpeed is not > 0
            || !MovementAllowed(pet.CombatControls) || elapsed < pet.NativeFloatUntil || elapsed < pet.ForcedMoveUntil)
        { StopOwnedSummonMotion(pet); return age <= TimeSpan.Zero ? "movement-clock-not-advanced"
                : sceneCollision is null ? "scene-collision-unavailable" : pet.Placement?.RunSpeed is not > 0
                    ? "movement-speed-unavailable" : "movement-controlled-or-forced"; }
        var from = pet.Actor.Position;
        var distance = Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(from, goal));
        if (distance <= stopRange) { StopOwnedSummonMotion(pet); return null; }
        var speed = pet.Placement.RunSpeed.Value;
        var length = Math.Min(distance - stopRange, speed * age.TotalSeconds);
        var next = new ScenePoint((float)(from.X + (goal.X - from.X) * length / distance),
            (float)(from.Y + (goal.Y - from.Y) * length / distance));
        var clipping = sceneCollision.ClipMove(from, next);
        next = clipping.Position;
        if (next == from) { StopOwnedSummonMotion(pet); return clipping.Reason ?? "movement-float-no-progress"; }
        var revision = (pet.Actor.PatrolMotion?.Revision ?? 0) + 1;
        pet.Actor = pet.Actor with { Position = next, PatrolMotion = new(goal, speed, true, revision, -1) };
        version++;
        return null;
    }
    private void RecordOwnedSummonSkill(Entry pet, OwnedSummon owner, OwnedCast cast, SceneOrdinaryCombatEventKind kind,
        int slice, int amount, SceneHealthChange? health)
    {
        monsterSkillEvents.Enqueue(new SceneMonsterSkillEvent(++monsterSkillSequence, elapsed, pet.Actor.ActorId, pet.Incarnation,
            new(cast.Target.ActorId, cast.Target.Incarnation), cast.CastId, cast.Action, cast.Aim, kind, slice,
            cast.Result?.Outcome ?? CandidateOrdinaryMeleeOutcome.Hit,
            checked((int)(health?.ResolvedIncomingDamage ?? (uint)amount)), health) { SummonOwner = owner.Owner });
        while (monsterSkillEvents.Count > CombatJournalLimit) monsterSkillEvents.Dequeue();
    }

    // Shared biology-to-biology cut: player-owned summons and scripted friendly
    // NPCs use the same sourced damage, root effects, shields, HP and publication.
    private bool TryCommitBiologySkillSlice(Entry pet, Entry victim, SceneMonsterSkillProfile profile,
        CandidateCombatEffectRuntime runtime, OwnedCast cast, bool utility, uint? killer,
        out SceneHealthChange? health, out int damage, LinearSkillBarrier? lineBarrier = null, bool lineGeometryQualified = false)
    {
        health = null; damage = 0; cast.LinearBlocked = false;
        if (!utility && cast.Action.Definition.AreaShapeMode == 1)
        {
            if (!lineGeometryQualified && !TryReadLinearBarrier(pet, cast.Origin, cast.Aim, cast.Action.Definition.AreaShapeExtent,
                cast.Action.Definition.MaximumRange, out lineBarrier, out var lineReason))
            {
                if (lineReason == "effect-participant-reservation-deferred") return false;
                throw new InvalidDataException(lineReason);
            }
            if (IsBehindLinearBarrier(lineBarrier, victim))
            {
                cast.LinearBlocked = true;
                RecordLinearBlock(lineBarrier, cast.Action.Definition.SkillId, cast.CastId, cast.Slice, [victim.Actor.ActorId]);
                return true;
            }
        }
        if (!utility && DamageTransferParticipantsBlocked(victim)) return false;
        var caster = new CombatEffectEntity(pet.Actor.ActorId, pet.Incarnation);
        if (!TryPrepareSpellParticipants(caster, runtime, out _)) throw new InvalidDataException("owned-summon-effect-participants-unavailable");
        if (victim.Actor.Kind == SceneActorKind.Biology) EnsureBiologyAttributeFactory(victim, cast.Target);
        var execution = runtime.BeginExecution(elapsed, PreviewCombatAttributes);
        var definition = cast.Action.Definition;
        if (!utility && cast.Result is null)
        {
            var combat = victim.Placement!.TargetCombatProfile ?? throw new InvalidDataException("owned-summon-target-profile-unavailable");
            var sourceAttributes = execution.ReadPlayerAttributes(caster)
                ?? throw new InvalidDataException("owned-summon-source-attributes-unavailable");
            var axes = sourceAttributes.Core?.Biology
                ?? throw new InvalidDataException("owned-summon-source-biology-core-unavailable");
            var attacker = profile.Attacker! with { FinalMagicDamage = axes.Attack,
                FinalCritical = axes.Critical, FinalCriticalDamagePercent = axes.CriticalDamage,
                FinalHitRatePercent = axes.HitRate };
            var element = victim.Placement.TargetTemplateAttribute?.NativeCode ?? throw new InvalidDataException("owned-summon-target-element-unavailable");
            var inputs = definition.Damage with { ElementModifiers = new(false, 20, 0, 0, 300,
                0, 0, 0, element == definition.Damage.Attribute, 25, 0, 0, "Owned pet current spell/template; V15 ordinary element candidate") };
            cast.Result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(attacker, combat.Attributes,
                inputs, CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                CandidatePlayerMeleeParameters.V15Defaults, Attributes: new(sourceAttributes,
                    new(SkillElement: inputs.Attribute, SkillGroup: definition.SpellGroup,
                        SkillWeaponMask: definition.WeaponMask, TargetCategory: victim.Placement.CombatClassification?.Category,
                        TargetAttribute: victim.Placement.AgainstTargetAttribute), epochUtc + elapsed),
                TargetAttributes: new(execution.ReadPlayerAttributes(cast.Target)!,
                    new(SkillElement: inputs.Attribute, SkillGroup: definition.SpellGroup, AttackerCategory: "hostile-player"), epochUtc + elapsed)), execution);
            cast.Damage = CombatDamageCalculator.AllocateSkillHits(cast.Result.ResolvedDamage,
                cast.Action.Hits.Count, PlayerSkillDamageAllocation.PerImpact);
        }
        damage = utility ? 0 : cast.Damage![cast.Slice];
        var incoming = PrepareCombatDamage(victim, checked((uint)damage), execution, new(caster, definition.SkillId));
        var hp = incoming.CurrentHp;
        if ((utility || cast.Result!.Outcome != CandidateOrdinaryMeleeOutcome.Miss) && cast.Action.EffectKeys[cast.Slice])
        {
            var roots = CandidatePlayerSpellEffectRoots.Create(definition, caster, cast.Target, pet.Actor.Level,
                new(0, 0, "Owned summon has no duration modifier"),
                definition.EffectIds.ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(hp > 0, true, "Owned pet current spell root")),
                new(caster, cast.Target, cast.Result?.ResolvedDamage ?? 0,
                    cast.Result?.Outcome ?? CandidateOrdinaryMeleeOutcome.Hit, hp)
                    { CanReceiveDamage = !victim.Actor.GmGodMode });
            var step = execution.ApplyBatch(roots);
            if (!step.Accepted) throw new InvalidDataException(step.Reason ?? "owned-summon-effect-rejected");
        }
        var proposal = execution.Seal(); SceneHealthChange? fixedHealth = null;
        var notifications = PrepareCombatBuffPublication(proposal);
        if (!TryCommitCombatEffects(proposal, () => { if (!utility) fixedHealth = CommitHealth(victim, hp, victim.Actor.MaxHp,
            killer, resolvedIncomingDamage: incoming.PreparedDamage, healthResolution: incoming.Resolution); },
            rewardHealth: utility ? [] : [(victim.Actor.ActorId, hp, killer)]))
        {
            if (rewardAdmissionDeferred || damageTransferAdmissionDeferred) return false;
            throw new InvalidDataException("owned-summon-impact-commit-rejected");
        }
        foreach (var entity in proposal.ProposedKnownStates.Keys)
            if (TryControlOwner(entity, out var entry) && proposal.CommittedKnownStates!.TryGetValue(entity, out var known)) entry!.KnownEnchants = known;
        ApplyCommittedCombatEffectControls(proposal); ApplyCommittedCombatBuffs(notifications);
        health = fixedHealth;
        return true;
    }
}
