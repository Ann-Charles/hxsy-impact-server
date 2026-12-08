namespace Impact.Server.Domain;

public sealed record SceneGeneratorActionEvent(long Sequence, uint ActorId, Guid Incarnation,
    ushort ActionId, string? Dialogue)
{
    public float? Heading { get; init; }
    public ScenePlayerLease? Viewer { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private readonly Queue<SceneGeneratorActionEvent> generatorActions = new();
    private long generatorActionSequence;

    private readonly Queue<SceneEventProgram> deferredGeneratorPrograms = new();
    private SceneEventExecution ExecuteGeneratorEvent(SceneEventProgram program)
    {
        if (MapSceneEventProgramReserved(program))
        {
            if (deferredGeneratorPrograms.Count >= 4096) throw new InvalidDataException("Deferred generator event budget exhausted.");
            deferredGeneratorPrograms.Enqueue(program);
            return new(0, 0);
        }
        return SceneEventExecutor.Execute(program,
        new(Key.MapId, SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl | SceneEventCapabilities.MonsterAction,
            condition => condition is SceneGeneratorCountCondition count
                && generators.TryGetValue(count.PlacementId, out var generator)
                && SceneEventExecutor.Compare(LiveGeneratorCount(count.PlacementId, generator), count.Quantity, count.Compare),
            ApplyGeneratorEventAction));
    }

    private bool ApplyGeneratorEventAction(SceneEventAction instruction)
    {
        switch (instruction)
        {
            case SceneVariableAction variable: return ApplySceneVariable(variable);
            case SceneWorldVisualAction visual: return ApplyScriptWorldVisual(visual);
            case SceneGeneratorControl control:
                ApplyGeneratorControl(control);
                return true;
            case SceneAudienceAction or SceneScriptKill or SceneScriptThreat:
                return ApplyScriptWorldAction(instruction);
            case SceneGeneratorWorldAction action:
                return ApplyGeneratorScriptAction(action);
            case SceneGeneratorAction action:
                foreach (var target in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology && e.Actor.IsAlive
                    && e.Actor.PlacementId == action.PlacementId).ToArray())
                {
                    target.GeneratorActionUntil = elapsed + TimeSpan.FromSeconds(action.Seconds);
                    target.GeneratorActionInvincible = action.Invincible;
                    SetActorMovementBlocked(target, true);
                    target.Actor = target.Actor with { MovementStopSequence = checked(target.Actor.MovementStopSequence + 1) };
                    generatorActions.Enqueue(new(++generatorActionSequence, target.Actor.ActorId, target.Incarnation,
                        action.ActionId, action.Dialogue));
                    if (generatorActions.Count > 2048) generatorActions.Dequeue();
                    version++;
                }
                return true;
            default: throw new InvalidOperationException("Unqualified generator event action.");
        }
    }

    private void AdvanceGeneratorPatrolEvents(Entry owner)
    {
        if (!owner.Actor.IsAlive) return;
        var pending = owner.Ai?.PendingPatrolEvents ?? owner.Patrol?.PendingEvents ?? [];
        foreach (var item in pending.Where(e => e.Sequence > owner.GeneratorPatrolCursor))
        {
            if (owner.ScriptedPatrolEvents is { } scripts)
            {
                if (!scripts.TryGetValue(checked((uint)item.EventCandidate), out var graph))
                    throw new InvalidDataException($"Scripted patrol lost its qualified callback: actor={owner.Actor.ActorId},event={item.EventCandidate}.");
                if (graph.Events.Values.Any(MapSceneEventProgramReserved)) break;
                if (generatorEventSchedules.Count >= 4096) break;
                foreach (var pair in graph.InitialStates) eventStates.TryAdd(pair.Key, pair.Value);
                var schedule = new SceneEventSchedule(graph.Events);
                schedule.Enqueue(graph.RootEventId, 0, elapsed);
                generatorEventSchedules.Add(new(schedule, graph.RootEventId, owner.Incarnation));
                owner.GeneratorPatrolCursor = item.Sequence;
                continue;
            }
            if (owner.Placement?.GeneratorLifecycle is not { } lifecycle) return;
            if (lifecycle.PatrolEvents.TryGetValue((uint)item.EventCandidate, out var pendingProgram)
                && MapSceneEventProgramReserved(pendingProgram)) break;
            owner.GeneratorPatrolCursor = item.Sequence;
            if (lifecycle.PatrolEvents.TryGetValue((uint)item.EventCandidate, out var program)) ExecuteGeneratorEvent(program);
        }
    }
}
