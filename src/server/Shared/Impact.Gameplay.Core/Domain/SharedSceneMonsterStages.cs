namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // V15 StageShout/StageExtraBuff, qualified current group inputs. State is
    // owned by this incarnation; an observer/login never restarts it.
    private bool AdvanceMonsterStage(Entry owner, SceneMonsterSkillProfile profile, int phase)
    {
        var stage = profile.Phases[phase];
        if (profile.OrdinaryStageShout && owner.MonsterSkillSchedule.TryStageShout(phase))
            RecordMonsterDialogue(owner, stage.StageDialogue);
        if (owner.MonsterSkillSchedule.CanQueueStageEffect(phase)
            && stage.StageEffectQualified && stage.StageEffectId > 0 && stage.StageEffectId <= int.MaxValue
            && owner.KnownEnchants.IsComplete && !owner.KnownEnchants.Stacks.ContainsKey(stage.StageEffectId)
            && pendingAreaChildren.Count < 4096 && profile.Effects is { } source)
        {
            var entity = new CombatEffectEntity(owner.Actor.ActorId, owner.Incarnation);
            // Reuse the actor's existing scene effect owner. Never register a
            // second runtime over its already-active Buff sources.
            CandidateCombatEffectRuntime? runtime;
            if ((combatEffectOwners.TryGetValue(entity, out runtime)
                || TrySelectCombatEffectRuntime(source.Key, random => CreateOrdinarySpellEffectRuntime(source.Programs, random), out runtime))
                && TryPrepareSpellParticipants(entity, runtime!, out _, advanceActors: false)
                && owner.MonsterSkillSchedule.TryQueueStageEffect(phase,
                    runtime!.Snapshot(entity).Any(e => e.Definition.EffectId == stage.StageEffectId)))
                pendingAreaChildren.Enqueue(new(runtime!,
                    new(stage.StageEffectId, entity, entity, owner.Actor.Level, 1, -2), aiStage: phase));
        }
        // A busy effect commit keeps its one queued proposal. Select damage
        // only after the stage's shared attribute/control publication commits.
        return !owner.MonsterSkillSchedule.IsStageEffectPending(phase);
    }

    private void RecordMonsterDialogue(Entry owner, string? text)
    {
        if (text is null) return;
        generatorActions.Enqueue(new(++generatorActionSequence, owner.Actor.ActorId, owner.Incarnation, 0, text));
        while (generatorActions.Count > 2048) generatorActions.Dequeue();
        version++;
    }
}
