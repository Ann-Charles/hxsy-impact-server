namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<(bool Generator, uint Id), Guid> mapEventReservations = new();
    private readonly Dictionary<Guid, SceneEventAction> mapEventReleaseActions = new();
    private readonly Dictionary<Guid, CombatEffectEntity[]> mapEventAudienceRecipients = new();

    // Capture actual biology incarnations before the common actor reservation.
    // The second validation below rejects a birth/death between these two turns.
    public IReadOnlyList<CombatEffectEntity> MapSceneEventParticipants(SceneEventProgram program,
        int branchIndex, int actionIndex, bool evaluateBranch, bool readActivation = false)
    {
        lock (gate)
        {
            _ = MapSceneEventKeys(program, branchIndex, actionIndex, evaluateBranch, readActivation);
            return MapSceneEventActorEntries(program, branchIndex, actionIndex, evaluateBranch)
                .Select(Entity).OrderBy(value => value.ActorId).ToArray();
        }
    }

    public bool TryRetainMapSceneEventStep(SceneMapActionReservation reservation, SceneEventProgram program,
        int branchIndex, int actionIndex, bool evaluateBranch, bool readActivation = false)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                var keys = MapSceneEventKeys(program, branchIndex, actionIndex, evaluateBranch, readActivation);
                if (program.SceneKey != Key.MapId || keys.Any(key => mapEventReservations.TryGetValue(key, out var owner)
                    && owner != reservation.OperationId)) return false;
                if (MapSceneEventActorEntries(program, branchIndex, actionIndex, evaluateBranch)
                    .Any(entry => !reservation.Participants.Contains(Entity(entry))))
                    return false;
                foreach (var key in keys) mapEventReservations[key] = reservation.OperationId;
                reservation.RetainUntilSettlement(completed =>
                {
                    lock (gate)
                    {
                        mapEventAudienceRecipients.Remove(reservation.OperationId, out var recipients);
                        ReleaseSceneVariable(reservation.OperationId, completed);
                        if (mapEventReleaseActions.Remove(reservation.OperationId, out var action) && completed)
                            reservation.Inspect(() =>
                            {
                                if (action is SceneVariableAction) { /* Fixed value was applied once by joint release above. */ }
                                else if (action is SceneEventStateChange state) { eventStates[state.EventId] = state.Enabled; version++; }
                                else if (action is SceneAudienceAction audience)
                                    PublishScriptPresentation(audience, recipients ?? throw new InvalidDataException("Scene audience lost its captured recipients."));
                                else if (action is SceneGeneratorDialogue { Audience: 13 } dialogue)
                                    ApplyGeneratorScriptAction(dialogue, reservation.Source);
                                else if (action is SceneScriptThreat { TargetSelector: 13 } threat)
                                    ApplyPlayerScriptThreat(threat, reservation.Source);
                                else if (!ApplyGeneratorEventAction(action))
                                    throw new InvalidDataException("Prepared canonical scene graph action failed its actual release.");
                                return true;
                            });
                        foreach (var key in keys)
                        {
                            if (mapEventReservations.GetValueOrDefault(key) != reservation.OperationId)
                                throw new InvalidDataException("Scene graph key lost its original actual Map reservation.");
                            mapEventReservations.Remove(key);
                        }
                    }
                });
                return true;
            }
        });

    public void RetainMapSceneEventAction(SceneMapActionReservation reservation, SceneEventAction? action)
    {
        if (action is not (SceneWorldVisualAction or SceneVariableAction or SceneEventStateChange or SceneGeneratorControl or SceneGeneratorAction or SceneGeneratorWorldAction or SceneScriptThreat or SceneAudienceAction { Action: not (ScenePlayerBuff or ScenePlayerBuffRemoval) })) return;
        // Global state has no actor before-image. Publish it at both-completed
        // release, never at either participant's earlier Finalize.
        lock (gate)
        {
            if (action is SceneGeneratorWorldAction generatorAction) ValidateGeneratorScriptAction(generatorAction);
            if (action is SceneVariableAction variable) PrepareSceneVariable(reservation.OperationId, variable);
            if (action is SceneWorldVisualAction visual) ValidateScriptWorldVisual(visual);
            if (action is SceneScriptThreat { TargetSelector: 13 } playerThreat) ValidatePlayerScriptThreat(playerThreat, reservation.Source);
            if (mapEventReleaseActions.TryGetValue(reservation.OperationId, out var previous) && previous != action)
                throw new InvalidDataException("The original scene graph release action changed on replay.");
            if (action is SceneAudienceAction audience)
            {
                var recipients = ScriptRecipients(audience).Select(Entity).ToArray();
                if (recipients.Any(recipient => !reservation.Participants.Contains(recipient)))
                    throw new InvalidDataException("Scene presentation changed its reserved audience.");
                if (mapEventAudienceRecipients.TryGetValue(reservation.OperationId, out var captured)
                    && !captured.SequenceEqual(recipients))
                    throw new InvalidDataException("Scene presentation changed its original captured recipients.");
                mapEventAudienceRecipients[reservation.OperationId] = recipients;
            }
            mapEventReleaseActions[reservation.OperationId] = action;
        }
    }

    private bool MapGeneratorReserved(uint placementId) => mapEventReservations.TryGetValue((true, placementId), out var owner)
        && owner != executingMapReservation;

    private IEnumerable<Entry> MapSceneEventActorEntries(SceneEventProgram program, int branchIndex,
        int actionIndex, bool evaluateBranch)
    {
        var branch = program.Branches[branchIndex];
        if (evaluateBranch)
        {
            var placements = branch.Conditions.OfType<SceneGeneratorCountCondition>().Select(value => value.PlacementId).ToHashSet();
            return actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                && placements.Contains(entry.Actor.PlacementId));
        }
        return branch.Actions[actionIndex] switch
        {
            SceneGeneratorControl { Clear: true } control => actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology
                && entry.Actor.PlacementId == control.PlacementId && entry.PendingCleanup is null),
            SceneGeneratorAction action => actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                && entry.Actor.PlacementId == action.PlacementId),
            SceneGeneratorWorldAction action => actors.Values.Where(entry => entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                && entry.Actor.PlacementId == action.PlacementId),
            SceneAudienceAction audience => ScriptRecipients(audience),
            SceneScriptKill kill => actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.BiologyId == kill.BiologyId),
            SceneScriptThreat threat => actors.Values.Where(entry => entry.Actor.IsAlive && entry.Actor.Kind == SceneActorKind.Biology
                && (entry.Actor.PlacementId == threat.PlacementId || entry.Actor.PlacementId == threat.TargetPlacementId)),
            _ => []
        };
    }

    private bool MapSceneEventProgramReserved(SceneEventProgram program)
        => Enumerable.Range(0, program.Branches.Count).Any(branch =>
            MapSceneEventKeys(program, branch, 0, true, readActivation: true).Any(key => mapEventReservations.TryGetValue(key, out var owner)
                && owner != executingMapReservation)
            || Enumerable.Range(0, program.Branches[branch].Actions.Count).Any(action =>
                MapSceneEventKeys(program, branch, action, false).Any(key => mapEventReservations.TryGetValue(key, out var owner)
                    && owner != executingMapReservation)
                || MapSceneEventActorEntries(program, branch, action, false).Any(ActorReserved)));

    private static HashSet<(bool Generator, uint Id)> MapSceneEventKeys(SceneEventProgram program,
        int branchIndex, int actionIndex, bool evaluateBranch, bool readActivation = false)
    {
        if (branchIndex < 0 || branchIndex >= program.Branches.Count)
            throw new InvalidDataException("Scene graph branch is outside its canonical program.");
        var keys = new HashSet<(bool, uint)>();
        if (readActivation) keys.Add((false, program.EventId));
        var branch = program.Branches[branchIndex];
        if (evaluateBranch)
            foreach (var condition in branch.Conditions)
                switch (condition)
                {
                    case SceneEventStateCondition state: keys.Add((false, state.EventId)); break;
                    case SceneVariableCondition variable: keys.Add((false, variable.VariableId)); break;
                    case SceneGeneratorStateCondition state: keys.Add((true, state.PlacementId)); break;
                    case SceneGeneratorCountCondition count: keys.Add((true, count.PlacementId)); break;
                }
        else
        {
            if (actionIndex < 0 || actionIndex >= branch.Actions.Count)
                throw new InvalidDataException("Scene graph action is outside its canonical branch.");
            switch (branch.Actions[actionIndex])
            {
                case SceneEventStateChange state: keys.Add((false, state.EventId)); break;
                case SceneVariableAction variable: keys.Add((false, variable.VariableId)); break;
                case SceneWorldVisualAction visual: keys.Add((false, visual.Token)); break;
                case SceneGeneratorControl control: keys.Add((true, control.PlacementId)); break;
                case SceneGeneratorAction action: keys.Add((true, action.PlacementId)); break;
                case SceneGeneratorWorldAction action:
                    keys.Add((true, action.PlacementId));
                    if (action is SceneGeneratorPatrol patrol) keys.Add((true, patrol.SourceReferenceId));
                    break;
                case SceneScriptThreat threat:
                    keys.Add((true, threat.PlacementId));
                    if (threat.TargetSelector == 15) keys.Add((true, threat.TargetPlacementId));
                    break;
                case SceneAudienceAction { Selector: 15 } audience: keys.Add((true, audience.PlacementId)); break;
            }
        }
        return keys;
    }
}
