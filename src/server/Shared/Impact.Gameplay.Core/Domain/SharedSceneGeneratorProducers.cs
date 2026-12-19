namespace Impact.Server.Domain;

public sealed record SceneGeneratorHookFault(long Sequence, uint ActorId, Guid Incarnation,
    int Column, SceneGeneratorHookGap Source);

public sealed partial class SharedSceneInstance
{
    private readonly Queue<SceneGeneratorHookFault> generatorHookFaults = new();
    private readonly HashSet<(Guid Incarnation, int Column)> retainedGeneratorHooks = new();
    private long generatorHookFaultSequence;
    public IReadOnlyList<SceneGeneratorHookFault> ReadGeneratorHookFaults(long afterSequence = 0)
    {
        lock (gate) return generatorHookFaults.Where(fault => fault.Sequence > afterSequence).ToArray();
    }

    private sealed class NodeEventRun(SceneEventSchedule schedule, uint root, Guid producer)
    {
        internal SceneEventSchedule Schedule = schedule;
        internal uint Root = root;
        internal Guid Producer = producer;
        internal SceneEventProgram? Current;
        internal int Branch;
        internal int Action;
        internal bool? Matched;
    }
    private readonly List<NodeEventRun> generatorEventSchedules = new();
    private readonly HashSet<Guid> generatorCombatStarted = new();
    private readonly HashSet<Guid> generatorFirstCombatProduced = new();

    // Native Birth/OutBattle/first combat use node context. Death may carry
    // an exact player incarnation; never substitute the first nearby player.
    private void ProduceGeneratorEvent(Entry source, int column, ScenePlayerLease? player = null)
    {
        if (source.Placement?.GeneratorLifecycle is not { } lifecycle) return;
        if (lifecycle.DeferredHooks.TryGetValue(column, out var missing))
        {
            if (retainedGeneratorHooks.Add((source.Incarnation, column)))
            {
                var fault = new SceneGeneratorHookFault(++generatorHookFaultSequence,
                    source.Actor.ActorId, source.Incarnation, column, missing);
                generatorHookFaults.Enqueue(fault);
                while (generatorHookFaults.Count > 2048)
                {
                    var old = generatorHookFaults.Dequeue(); retainedGeneratorHooks.Remove((old.Incarnation, old.Column));
                }
                Console.WriteLine($"generator event source retained: map={missing.MapId},placement={missing.PlacementId},actor={source.Actor.ActorId},incarnation={source.Incarnation:N},column={column},event={missing.EventId}: {missing.Diagnostic}");
            }
            return;
        }
        if (!lifecycle.Hooks.TryGetValue(column, out var graph)) return;
        // The pre-admitted death source already owns its real delayed deadline
        // and identity. Cleanup must not produce a second root after Commit.
        if (column == 10 && mapCommittedDeathEvents.Remove(source.Incarnation)) return;
        if (column == 10 && mapSceneEventProduction) player = null;
        foreach (var pair in graph.InitialStates) eventStates.TryAdd(pair.Key, pair.Value);
        if (player is { } lease && TryPlayer(lease, out var actor) && actor.Actor.IsAlive)
        {
            QueueProducedPlayerSceneEvent(lease, new(graph.MapId, graph.RootEventId), source.Incarnation);
            return;
        }
        // Node context can execute world branches only. Player predicates are
        // false and player side effects cannot acquire an invented recipient.
        var schedule = new SceneEventSchedule(graph.Events);
        schedule.Enqueue(graph.RootEventId, 0, elapsed);
        if (generatorEventSchedules.Count >= 4096) throw new InvalidDataException("Node scene event source budget exhausted.");
        generatorEventSchedules.Add(new(schedule, graph.RootEventId, source.Incarnation));
    }

    private void AdvanceGeneratorEventProducers()
    {
        AdvanceScriptBirthEffects();
        var deferred = deferredGeneratorPrograms.Count;
        for (var index = 0; index < deferred; index++)
        {
            var program = deferredGeneratorPrograms.Dequeue();
            ExecuteGeneratorEvent(program);
        }
        foreach (var run in generatorEventSchedules.ToArray()) AdvanceNodeEvent(run);
    }

    private void AdvanceNodeEvent(NodeEventRun run)
    {
        var schedule = run.Schedule;
        if (run.Current is null)
        {
            if (schedule.PeekDue(elapsed) is not { } next || MapSceneEventProgramReserved(next)) return;
            run.Current = schedule.TakeDue(elapsed);
            run.Branch = run.Action = 0; run.Matched = null;
            if (!eventStates.GetValueOrDefault(next.EventId)) run.Current = null;
        }
        if (run.Current is { } program)
        {
            // Keep a cursor across temporary reservation/backpressure. An action
            // accepted before a busy sibling is never replayed on the next tick.
            var budget = 256;
            try
            {
                while (run.Branch < program.Branches.Count && budget-- > 0)
                {
                    if (MapSceneEventProgramReserved(program)) return;
                    var branch = program.Branches[run.Branch];
                    run.Matched ??= branch.Conditions.All(condition => condition switch
                    {
                        SceneEventStateCondition value => eventStates.GetValueOrDefault(value.EventId) == value.Enabled,
                        SceneVariableCondition value => SceneEventExecutor.Compare(sceneVariables.GetValueOrDefault(value.VariableId), value.Value, value.Compare),
                        SceneGeneratorStateCondition value => generators.TryGetValue(value.PlacementId, out var generator)
                            && generator.Controller.State.Enabled == value.Enabled,
                        SceneGeneratorCountCondition value => generators.TryGetValue(value.PlacementId, out var generator)
                            && SceneEventExecutor.Compare(LiveGeneratorCount(value.PlacementId, generator), value.Quantity, value.Compare),
                        _ => false // Node context has no invented player predicate.
                    });
                    if (run.Matched != true || run.Action >= branch.Actions.Count)
                    { run.Branch++; run.Action = 0; run.Matched = null; continue; }
                    var action = branch.Actions[run.Action];
                    bool accepted;
                    if (action is SceneTriggerEvent trigger)
                    { schedule.Enqueue(trigger.EventId, trigger.DelaySeconds, elapsed); accepted = true; }
                    else if (action is SceneEventStateChange state)
                    { eventStates[state.EventId] = state.Enabled; version++; accepted = true; }
                    else if ((action.Capability & (SceneEventCapabilities.PlayerBuff | SceneEventCapabilities.ScreenMessage
                        | SceneEventCapabilities.Cinematic | SceneEventCapabilities.Transport | SceneEventCapabilities.Achievement)) != 0)
                        throw new InvalidDataException("Node scene action requires an exact player context.");
                    else accepted = ApplyGeneratorEventAction(action);
                    if (!accepted) throw new IOException("Node scene action awaits its original effect/source capacity.");
                    run.Action++;
                }
                if (run.Branch >= program.Branches.Count) run.Current = null;
            }
            catch (IOException) { return; }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
            {
                var message = $"node-event-failed: map={scriptSource?.MapClientId},root={run.Root},producer={run.Producer:N},event={program.EventId},branch={run.Branch},action={run.Action}: {error.Message}";
                combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed, message));
                while (combatEffectFaults.Count > CombatJournalLimit) combatEffectFaults.Dequeue();
                Console.WriteLine(message); generatorEventSchedules.Remove(run); return;
            }
        }
        if (run.Current is null && schedule.IsComplete) generatorEventSchedules.Remove(run);
    }
}
