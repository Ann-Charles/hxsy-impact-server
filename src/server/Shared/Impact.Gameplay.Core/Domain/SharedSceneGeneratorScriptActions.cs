namespace Impact.Server.Domain;

public sealed record SceneGeneratorScriptSkip(long Sequence, uint PlacementId, string Action, SceneGeneratorControl Source);

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<uint, SceneGeneratorControl> explicitlyInactiveScriptActors = new();
    private readonly Queue<SceneGeneratorScriptSkip> generatorScriptSkips = new();
    private long generatorScriptSkipSequence;
    public IReadOnlyList<SceneGeneratorScriptSkip> ReadGeneratorScriptSkips()
    { lock (gate) return generatorScriptSkips.ToArray(); }
    private Entry[] GeneratorScriptTargets(SceneGeneratorWorldAction action) => actors.Values
        .Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
            && entry.Actor.PlacementId == action.PlacementId).ToArray();

    private IReadOnlyDictionary<uint, SceneGeneratorEventGraph> ScriptedPatrolGraphs(SceneGeneratorPatrol patrol)
    {
        var callbacks = new Dictionary<uint, SceneGeneratorEventGraph>();
        foreach (var id in patrol.ArrivalEvents.Distinct())
        {
            var graph = scriptSource?.GeneratorEvents?.Invoke(id)
                ?? throw new InvalidDataException($"Scripted patrol callback unavailable: placement={patrol.PlacementId},reference={patrol.SourceReferenceId},event={id}.");
            // The arriving actor owns a node event, not a substitute player.
            // Player conditions/own-player actions require a separate exact
            // recipient producer and cannot silently disappear on arrival.
            if (graph.Events.Values.SelectMany(program => program.Branches).Any(branch =>
                branch.Conditions.Any(condition => condition.Capability == SceneEventCapabilities.PlayerCondition)
                || branch.Actions.Any(action => action is SceneClientTriggerRegistration or SceneGeneratorDialogue { Audience: 13 } or SceneScriptThreat { TargetSelector: 13 })
                || branch.Actions.Any(action => (action.Capability & (SceneEventCapabilities.PlayerBuff | SceneEventCapabilities.ScreenMessage
                    | SceneEventCapabilities.Cinematic | SceneEventCapabilities.Transport | SceneEventCapabilities.Equipment)) != 0)))
                throw new InvalidDataException($"Scripted patrol callback needs an exact player context: event={id}.");
            callbacks.Add(id, graph);
        }
        return callbacks;
    }

    private void ValidateGeneratorScriptAction(SceneGeneratorWorldAction action)
    {
        if (!actorPlacementDefinitions.Contains(action.PlacementId)) throw new InvalidDataException("Scripted actor placement unavailable.");
        var targets = GeneratorScriptTargets(action);
        if (targets.Length == 0)
        {
            if (generators.TryGetValue(action.PlacementId, out var population))
            {
                var state = population.Controller.State;
                if (state.Enabled && state.NextDueAt is not null)
                    throw new IOException($"Scripted actor awaits original pending birth: placement={action.PlacementId}.");
                if (state.CurrentAmount == 0 && !state.Enabled && explicitlyInactiveScriptActors.ContainsKey(action.PlacementId)) return;
            }
            throw new InvalidDataException($"Scripted actor has no live incarnation or explicit inactive source: placement={action.PlacementId}.");
        }
        if (action is SceneGeneratorPatrol patrol)
        {
            if (!LocalScenePatrol.SupportsPatrol(patrol.SourceRoute))
                throw new InvalidDataException("Scripted patrol reference or route unavailable.");
            _ = ScriptedPatrolGraphs(patrol);
            foreach (var target in targets)
            {
                if (target.Placement is not { WalkSpeed: > 0, RunSpeed: > 0 } movement
                    || !float.IsFinite(movement.WalkSpeed.Value) || !float.IsFinite(movement.RunSpeed.Value))
                    throw new InvalidDataException($"Scripted patrol lacks sourced finite actor speeds: placement={action.PlacementId}.");
                if (target.Ai?.CanReplaceScriptedPatrol == false)
                    throw new IOException("Scripted patrol awaits its exact actor's Roam state.");
            }
        }
    }

    private bool ApplyGeneratorScriptAction(SceneGeneratorWorldAction action)
        => ApplyGeneratorScriptAction(action, null);

    private bool ApplyGeneratorScriptAction(SceneGeneratorWorldAction action, ScenePlayerLease? viewer)
    {
        ValidateGeneratorScriptAction(action);
        var targets = GeneratorScriptTargets(action);
        if (targets.Length == 0)
        {
            // Alternative outcomes can deliberately leave one population empty
            // (the canonical exit addresses both alternatives). This is allowed
            // only after an actual explicit Suspend/Clear, never missing data,
            // initial inactivity or a pending birth. Retain that exact source.
            generatorScriptSkips.Enqueue(new(++generatorScriptSkipSequence, action.PlacementId,
                action.GetType().Name, explicitlyInactiveScriptActors[action.PlacementId]));
            while (generatorScriptSkips.Count > 2048) generatorScriptSkips.Dequeue();
            version++;
            return true;
        }
        foreach (var target in targets)
        {
            switch (action)
            {
                case SceneGeneratorDialogue dialogue:
                    if (dialogue.Audience == 13 && (viewer is not { } exact || !TryPlayer(exact, out var player) || !player.Actor.IsAlive))
                        throw new InvalidDataException("Actor self dialogue requires its exact original player context.");
                    generatorActions.Enqueue(new(++generatorActionSequence, target.Actor.ActorId, target.Incarnation, 0, dialogue.Text)
                        { Viewer = dialogue.Audience == 13 ? viewer : null });
                    break;
                case SceneGeneratorFaceDirection facing:
                    var heading = facing.Degrees * (MathF.PI / 180f);
                    target.FacingDirection = new(-MathF.Sin(heading), -MathF.Cos(heading));
                    target.Actor = target.Actor with { ScriptHeading = heading };
                    generatorActions.Enqueue(new(++generatorActionSequence, target.Actor.ActorId, target.Incarnation, 0, null) { Heading = heading });
                    break;
                case SceneGeneratorPatrol patrol:
                    var callbacks = ScriptedPatrolGraphs(patrol);
                    var placement = target.Placement! with { Position = target.Actor.Position, PatrolEnabled = true,
                        PatrolRoute = patrol.SourceRoute with { Mode = 5 } };
                    // One finite traversal, beginning with the actual first
                    // slot at this incarnation's current monotonic actor age.
                    // No initial selection can emit an arrival callback.
                    if (target.Ai is { } ai)
                    {
                        ai.ReplaceScriptedPatrol(ActorAge(target), placement, policy);
                        target.Actor = target.Actor with { PatrolMotion = ai.Motion, AiState = ai.State };
                    }
                    else
                    {
                        var factor = target.Patrol?.MovementFactor ?? 1;
                        target.Patrol = new(placement, policy, ActorAge(target), startAtFirstSlot: true,
                            initialRevision: target.Actor.PatrolMotion?.Revision ?? 0);
                        target.Patrol.SetMovementFactor(ActorAge(target), factor);
                        target.Actor = target.Actor with { PatrolMotion = target.Patrol.Motion };
                    }
                    target.ScriptedPatrolEvents = callbacks;
                    target.GeneratorPatrolCursor = 0;
                    target.Actor = target.Actor with { MovementStopSequence = checked(target.Actor.MovementStopSequence + 1) };
                    SetActorMovementBlocked(target, !MovementAllowed(target.CombatControls)
                        || scriptedNpcCombat.GetValueOrDefault(target.Incarnation)?.Cast is not null);
                    break;
                default: throw new InvalidDataException("Unqualified scripted actor action.");
            }
            while (generatorActions.Count > 2048) generatorActions.Dequeue();
            version++;
        }
        return true;
    }
}
