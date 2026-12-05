namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record BiologyMeleeCast(CombatEffectEntity Target, int Action,
        CandidateOrdinaryMeleeOutcome Outcome, TimeSpan Started, TimeSpan[] Hits, int[] Damage)
    {
        internal int Slice;
    }
    private readonly Dictionary<Guid, BiologyMeleeCast> scriptedNpcMelee = new();

    private int DispatchScriptedNpcMelee(Entry source, Entry target, SceneAutomaticOrdinaryAttackProfile profile)
    {
        // The script must supply an exact biological threat. No nearby-player
        // substitution, faction inference, invented action or database read.
        if (!target.Actor.IsAlive || ActorClockReserved(target) || source.IsMovingInvulnerable
            || DamageTransferParticipantsBlocked(target)
            || elapsed < source.NativeFloatUntil || source.Ai is not { State.Phase: SceneOrdinaryAiPhase.CombatAwaitExecution } ai
            || ai.IsKeepingDistance || ai.Profile.CandidateFlags.NoAttack || ai.Profile.CandidateFlags.NoMeleeAttack
            || !source.CombatControls.IsComplete || source.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoAttack) > 0
            || source.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoKungfu) > 0
            || scriptedNpcCombat.TryGetValue(source.Incarnation, out var skill) && skill.Cast is not null)
        { scriptedNpcMelee.Remove(source.Incarnation); return 0; }
        if (scriptedNpcMelee.TryGetValue(source.Incarnation, out var cast) && cast.Target != Entity(target))
        { scriptedNpcMelee.Remove(source.Incarnation); cast = null; }
        if (cast is null)
        {
            if (elapsed < source.NextAutomaticAttackAt) return 0;
            EnsureBiologyAttributeFactory(source, Entity(source)); EnsureBiologyAttributeFactory(target, Entity(target));
            if (!BiologyCombatEffectsQualified(source) || !BiologyCombatEffectsQualified(target))
                throw new InvalidDataException("scripted-biology-melee-effect-sources-unqualified");
            var attackFrame = source.AttributeFactory!.ReadSnapshot(epochUtc + elapsed);
            var targetFrame = target.AttributeFactory!.ReadSnapshot(epochUtc + elapsed);
            var combat = target.Placement?.TargetCombatProfile?.Attributes
                ?? throw new InvalidDataException("scripted-biology-melee-target-template-unavailable");
            var interval = profile.Timing(attackFrame);
            var action = SelectAutomaticAction(profile);
            action = CandidateOrdinaryAttackTiming.CreateSlices(interval, action.Timeline, TimeSpan.Zero, action.Quantization);
            var result = CombatDamageCalculator.Resolve(new BiologyMeleeDamageRequest(profile.Attacker,
                new(combat.Level, combat.ValidLevel, combat.FinalDefence, combat.FinalDodge),
                new(CandidateOrdinaryMeleeBranch.BiologyToBiologyQualifiedPhysicalCandidate,
                    CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune), CandidateOrdinaryMeleeParameters.V15Defaults,
                new(targetFrame, new(SkillElement: 0, AttackerCategory: source.Placement?.CombatClassification?.Category), epochUtc + elapsed),
                new(attackFrame, new(SkillElement: 0, TargetCategory: target.Placement?.CombatClassification?.Category,
                    TargetAttribute: target.Placement?.AgainstTargetAttribute, WeaponType: 0), epochUtc + elapsed)), combatRandom);
            var hits = result.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? [action.Slices[0].Deadline]
                : action.Slices.Select(value => value.Deadline).ToArray();
            cast = new(Entity(target), action.Timeline.ActionId, result.Outcome, elapsed, hits,
                CombatDamageCalculator.Split(result.ResolvedDamage, hits.Length));
            scriptedNpcMelee.Add(source.Incarnation, cast);
            source.NextAutomaticAttackAt = elapsed + interval.Interval;
            RecordBiologyMelee(source, cast, SceneOrdinaryCombatEventKind.Started, result.ResolvedDamage, null);
        }
        if (elapsed < cast.Started + cast.Hits[cast.Slice]) return 0;
        var received = CombatDamageCalculator.Resolve(new ReceivedMeleeDamageRequest(cast.Damage[cast.Slice], new(0, 0, 0),
            CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly,
            new(target.AttributeFactory!.ReadSnapshot(epochUtc + elapsed),
                new(SkillElement: 0, AttackerCategory: source.Placement?.CombatClassification?.Category), epochUtc + elapsed)), combatRandom);
        CandidateEffectBatchProposal? effects = null;
        var hp = PrepareCombatDamage(target, checked((uint)received.CommittedDamage), ref effects, new(Entity(source)));
        SceneHealthChange? change = null;
        if (!TryCommitPreparedDamage(effects, () => change = CommitHealth(target, hp.CurrentHp,
            target.Actor.MaxHp, source.Actor.ActorId, resolvedIncomingDamage: hp.PreparedDamage, healthResolution: hp.Resolution), [(target.Actor.ActorId, hp.CurrentHp, null)]))
            throw new IOException("scripted-biology-melee-original-cut-busy");
        RecordBiologyMelee(source, cast, SceneOrdinaryCombatEventKind.CutCommitted, received.CommittedDamage, change);
        if (++cast.Slice == cast.Hits.Length) scriptedNpcMelee.Remove(source.Incarnation);
        return 1;
    }

    private void RecordBiologyMelee(Entry source, BiologyMeleeCast cast, SceneOrdinaryCombatEventKind kind,
        int amount, SceneHealthChange? change)
    {
        combatEvents.Enqueue(new(++combatSequence, elapsed, kind, source.Actor.ActorId, source.Incarnation,
            new(cast.Target.ActorId, cast.Target.Incarnation), cast.Action, cast.Outcome,
            checked((int)(change?.ResolvedIncomingDamage ?? (uint)amount)), cast.Slice, change) { TargetIsBiology = true });
        while (combatEvents.Count > CombatJournalLimit) combatEvents.Dequeue();
    }
}
