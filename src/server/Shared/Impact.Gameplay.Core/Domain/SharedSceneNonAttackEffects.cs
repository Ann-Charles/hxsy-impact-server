namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record NonAttackKillContext(Guid Correlation, long DeathSequence, TimeSpan CapturedAt,
        CombatEffectEntity Victim, uint Biology, CombatEffectEntity Killer);
    private sealed record NonAttackEffect(CombatEffectEntity Owner, CombatEffectEntity Caster, EquipmentEffectEvent Event,
        Guid? InstanceId, ushort ReferenceLevel)
    {
        public Guid TraceId { get; init; } = Guid.NewGuid();
        public NonAttackKillContext? Kill { get; init; }
        public CandidateCombatEffectInstance? SourceInstance { get; init; }
        public bool DeferredTraced { get; init; }
        public CurrentTargetedSkillDefinition? SpellSource { get; init; }
    }
    private readonly Queue<NonAttackEffect> nonAttackEffects = new();
    private readonly Dictionary<CombatEffectEntity, uint> lastNonAttackCast = new();

    private void QueueSkillCastEffects(ScenePlayerTargetSkillPlan plan)
    {
        var owner = new CombatEffectEntity(plan.Source.ActorId, plan.Source.Token);
        // Repeated keeping/linked Started notifications belong to one cast.
        // Internal proc spells are effects of that cast and do not cast again.
        if (plan.OutgoingProcDepth > 0 || lastNonAttackCast.GetValueOrDefault(owner) == plan.CastId) return;
        lastNonAttackCast[owner] = plan.CastId;
        QueueNonAttackEffects(owner, 10, spellSource: plan.Profile.Definition);
    }

    private void QueueSelfHealingEffects(CombatEffectEntity caster, CombatEffectEntity target, SceneHealthChange change)
    {
        if (caster == target && change.ActualHealing > 0) QueueNonAttackEffects(caster, 8);
    }

    private void QueueBiologyKillEffects(Entry victim, SceneDeathEvent death)
    {
        // Current event12 descriptions say "each killed biology". Only the
        // real positive-HP -> zero transition reaches this outlet. Retain the
        // exact current killer incarnation, never a reward owner or pet owner.
        if (victim.Actor.Kind != SceneActorKind.Biology || death.KillerActorId is not { } killer
            || killer == victim.Actor.ActorId || !actors.TryGetValue(killer, out var source)
            || source.Actor.Kind != SceneActorKind.Player || source.Token is not { } token
            || !source.Actor.IsAlive || MapActorRetiring(source)) return;
        var context = new NonAttackKillContext(Guid.NewGuid(), death.Sequence, elapsed,
            Entity(victim), victim.Actor.BiologyId, new(killer, token));
        Console.WriteLine($"[{DateTimeOffset.Now:O}] biology kill capture: " + System.Text.Json.JsonSerializer.Serialize(context));
        QueueNonAttackEffects(new(killer, token), 12, allowDuringDispatch: true, kill: context);
    }

    private void QueueNonAttackEffects(CombatEffectEntity owner, byte trigger, bool allowDuringDispatch = false,
        NonAttackKillContext? kill = null, CurrentTargetedSkillDefinition? spellSource = null)
    {
        if (processingEquipmentEvents && !allowDuringDispatch || !equipmentEffectRuntimes.TryGetValue(owner, out var runtime)
            || !TryControlOwner(owner, out var entry) || !entry!.Actor.IsAlive) return;
        foreach (var source in (entry.AttributeBuildPlan?.EquipmentEvents ?? []).Where(e => e.Trigger == trigger
            && (e.SpellGroups.Count == 0 || spellSource is not null && e.SpellGroups.Contains(spellSource.SpellGroup))))
        {
            var captured = new NonAttackEffect(owner, owner, source, null, checked((ushort)entry.Actor.Level))
                { Kill = kill, SpellSource = spellSource };
            nonAttackEffects.Enqueue(captured); TraceNonAttack(captured, "captured");
        }
        foreach (var instance in runtime.Snapshot(owner))
            if ((instance.ExpiresAt is null || instance.ExpiresAt > elapsed) && !instance.Definition.IsEventProjection
                && runtime.EventProgramOf(instance) is { } program && program.Trigger == trigger)
            {
                var captured = new NonAttackEffect(owner, instance.Caster, new(instance.Definition.EffectId, trigger, program.Probability,
                    program.DurationTenths, program.CooldownTenths, program.Program), instance.InstanceId, instance.Level)
                    { Kill = kill, SourceInstance = instance, SpellSource = spellSource };
                nonAttackEffects.Enqueue(captured); TraceNonAttack(captured, "captured");
            }
    }

    private void AdvanceNonAttackEffects(ScenePlayerLease? retiringOwner)
    {
        var count = nonAttackEffects.Count;
        while (count-- > 0 && nonAttackEffects.TryDequeue(out var pending))
        {
            var owner = pending.Owner;
            if (retiringOwner is { } retiring && (owner.ActorId != retiring.ActorId || owner.Incarnation != retiring.Token))
            { nonAttackEffects.Enqueue(pending); continue; }
            if (!TryControlOwner(owner, out var entry) || !entry!.Actor.IsAlive || MapActorRetiring(entry)
                || !equipmentEffectRuntimes.TryGetValue(owner, out var runtime))
            { TraceNonAttack(pending, "owner-unavailable"); continue; }
            if (ActorReserved(entry) || runtime.IsOwnerReserved(owner) || runtime.IsOwnerReserved(pending.Caster))
            {
                if (!pending.DeferredTraced) TraceNonAttack(pending, "reservation-deferred");
                nonAttackEffects.Enqueue(pending with { DeferredTraced = true }); continue;
            }
            if (pending.InstanceId is { } instance)
            {
                if (!runtime.Snapshot(owner).Any(current => current.InstanceId == instance && current.Caster == pending.Caster
                    && (current.ExpiresAt is null || current.ExpiresAt > elapsed)))
                { TraceNonAttack(pending, "source-expired-or-replaced"); continue; }
            }
            else if (entry.AttributeBuildPlan?.EquipmentEvents.Contains(pending.Event) != true)
            { TraceNonAttack(pending, "permanent-source-removed"); continue; }
            DispatchQualifiedEquipmentEvent(owner, owner, runtime, pending.Event, pending.ReferenceLevel, null, pending.Caster, pending);
        }
        foreach (var owner in lastNonAttackCast.Keys.Where(owner => !TryControlOwner(owner, out _)).ToArray())
            lastNonAttackCast.Remove(owner);
    }
}
