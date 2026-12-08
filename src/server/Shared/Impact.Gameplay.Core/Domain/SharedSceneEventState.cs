namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // V15 node-instance state, shared by players in this scene only. Reentry
    // does not reset runtime overrides; a new scene instance starts from data.
    private readonly Dictionary<uint, bool> eventStates = new();
    private readonly Dictionary<ScenePlayerLease, HashSet<(uint Map, uint Event)>> preparedPlayerEvents = new();
    private readonly Dictionary<ScenePlayerLease, List<ItemSceneEventReference>> producedPlayerEvents = new();
    private sealed class ScopedMapPlayerEvents
    {
        internal Dictionary<uint, bool> Defaults { get; } = new();
        internal HashSet<(uint Map, uint Event)> Events { get; } = [];
        internal bool PublishOnCompletion;
    }
    private readonly Dictionary<(Guid Root, ScenePlayerLease Player), ScopedMapPlayerEvents> scopedMapPlayerEvents = new();

    // Original-operation metadata, visible only from this real Map reservation.
    // Failed/aborted source capture changes no instance event state or lasting
    // player registration. Successful registration publishes at joint release.
    public bool PrepareScopedMapPlayerSceneEvents(SceneMapActionReservation reservation,
        IReadOnlyDictionary<uint, bool> initial, IEnumerable<SceneEventProgram> programs, uint mapId,
        bool publishOnCompletion = false, bool requireAlive = true)
        => PrepareScopedMapRecipientSceneEvents(reservation, reservation.Source, initial, programs, mapId, publishOnCompletion, requireAlive);

    public bool PrepareScopedMapRecipientSceneEvents(SceneMapActionReservation reservation, ScenePlayerLease lease,
        IReadOnlyDictionary<uint, bool> initial, IEnumerable<SceneEventProgram> programs, uint mapId,
        bool publishOnCompletion = false, bool requireAlive = true)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (executingMapReservation != reservation.OperationId
                || mapActorReservations.GetValueOrDefault(new(lease.ActorId, lease.Token)) != reservation.OperationId
                || !reservation.Participants.Contains(new(lease.ActorId, lease.Token))
                || !TryPlayer(lease, out var player) || requireAlive && !player.Actor.IsAlive) return false;
            var fixedPrograms = programs.ToArray();
            foreach (var program in fixedPrograms)
            {
                if (program.SceneKey != Key.MapId) return false;
                foreach (var branch in program.Branches)
                    if (!SceneEventDependenciesAvailable(branch)) return false;
            }
            var key = (reservation.OperationId, lease);
            if (!scopedMapPlayerEvents.TryGetValue(key, out var scope))
            {
                scope = new(); scopedMapPlayerEvents.Add(key, scope);
                reservation.RetainUntilSettlement(completed =>
                {
                    lock (gate)
                    {
                        if (!scopedMapPlayerEvents.Remove(key, out var captured)) return;
                        if (!completed || !captured.PublishOnCompletion) return;
                        if (!TryPlayer(lease, out _)
                            || mapActorReservations.GetValueOrDefault(new(lease.ActorId, lease.Token)) != reservation.OperationId)
                            throw new InvalidDataException("Map event registration lost its exact completed source owner.");
                        foreach (var pair in captured.Defaults) eventStates.TryAdd(pair.Key, pair.Value);
                        if (!preparedPlayerEvents.TryGetValue(lease, out var registered))
                            preparedPlayerEvents.Add(lease, registered = []);
                        registered.UnionWith(captured.Events);
                    }
                });
            }
            scope.PublishOnCompletion |= publishOnCompletion;
            foreach (var pair in initial)
            {
                if (eventStates.ContainsKey(pair.Key)) continue;
                if (scope.Defaults.TryGetValue(pair.Key, out var previous) && previous != pair.Value)
                    throw new InvalidDataException("Map event source has conflicting canonical initial states.");
                scope.Defaults[pair.Key] = pair.Value;
            }
            foreach (var program in fixedPrograms) scope.Events.Add((mapId, program.EventId));
            return true;
        }
    }

    private bool ReadPlayerEventState(ScenePlayerLease player, uint eventId)
        => eventStates.TryGetValue(eventId, out var current) ? current
            : executingMapReservation != Guid.Empty
                && scopedMapPlayerEvents.TryGetValue((executingMapReservation, player), out var scope)
                && scope.Defaults.GetValueOrDefault(eventId);

    private bool PlayerEventPrepared(ScenePlayerLease player, uint map, uint eventId)
        => preparedPlayerEvents.TryGetValue(player, out var existing) && existing.Contains((map, eventId))
            || executingMapReservation != Guid.Empty
                && scopedMapPlayerEvents.TryGetValue((executingMapReservation, player), out var scope)
                && scope.Events.Contains((map, eventId));

    private bool SceneEventDependenciesAvailable(SceneEventBranch branch) =>
        SceneEventDependencies.Generators(branch).All(generators.ContainsKey)
        && SceneEventDependencies.ActorPlacements(branch).All(actorPlacementDefinitions.Contains);

    public bool PreparePlayerSceneEvents(ScenePlayerLease lease, IReadOnlyDictionary<uint, bool> initial,
        IEnumerable<SceneEventProgram> programs, uint mapId = 0)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive) return false;
            foreach (var program in programs)
            {
                if (program.SceneKey != Key.MapId) return false;
                foreach (var branch in program.Branches)
                {
                    if (!SceneEventDependenciesAvailable(branch)) return false;
                }
            }
            foreach (var pair in initial) eventStates.TryAdd(pair.Key, pair.Value);
            if (mapId != 0)
            {
                if (!preparedPlayerEvents.TryGetValue(lease, out var registered))
                    preparedPlayerEvents.Add(lease, registered = new());
                foreach (var program in programs) registered.Add((mapId, program.EventId));
            }
            return true;
        }
    }

    public bool PersistPlayerItemEffects(ScenePlayerLease lease, Action<IReadOnlyList<CandidateCombatEffectInstance>, TimeSpan, long> persist)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)
                || !combatEffectOwners.TryGetValue(owner, out var runtime)) return false;
            var instances = runtime.PersistentSnapshot(owner);
            var capturedElapsed = elapsed;
            var revision = runtime.PersistentRevision(owner);
            RunPlayerResourceCommit(lease, player, () =>
            {
                persist(instances, capturedElapsed, revision);
                return true;
            }, combatResource: true);
            return true;
        }
    }

    // Read-only facts may be captured by the gated item transaction. No tick,
    // effect dispatch or nested persistence occurs in this callback.
    public bool EvaluatePlayerSceneCondition(ScenePlayerLease lease, SceneEventCondition condition)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive) return false;
            return condition switch
            {
                SceneEventStateCondition c => ReadPlayerEventState(lease, c.EventId) == c.Enabled,
                SceneVariableCondition c => SceneEventExecutor.Compare(sceneVariables.GetValueOrDefault(c.VariableId), c.Value, c.Compare),
                SceneGeneratorStateCondition c => generators.TryGetValue(c.PlacementId, out var g) && g.Controller.State.Enabled == c.Enabled,
                SceneGeneratorCountCondition c => generators.TryGetValue(c.PlacementId, out var g)
                    && SceneEventExecutor.Compare(LiveGeneratorCount(c.PlacementId, g), c.Quantity, c.Compare),
                ScenePlayerBuffCondition c => c.Evaluate(player.KnownEnchants),
                _ => false
            };
        }
    }

    // Event_If_Monster checks live population. A monster whose HP just reached 0
    // still holds its generator ticket until its 0.5s NotificationReady tick;
    // exclude those already-dead corpses so immediate death-triggered scripts
    // observe the true post-death live count.
    private int LiveGeneratorCount(uint placementId, GeneratorEntry generator)
    {
        var pendingDead = actors.Values.Count(entry => entry.Actor.Kind == SceneActorKind.Biology
            && entry.Actor.PlacementId == placementId && !entry.Actor.IsAlive
            && entry.PendingCleanup is { NotificationReady: false });
        return Math.Max(0, generator.Controller.State.CurrentAmount - pendingDead);
    }

    public bool TryApplyPlayerSceneState(ScenePlayerLease lease, SceneEventAction action)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || !player.Actor.IsAlive) return false;
            if (action is SceneEventStateChange state)
            {
                if (mapEventReservations.TryGetValue((false, state.EventId), out var owner) && owner != executingMapReservation) return false;
                eventStates[state.EventId] = state.Enabled; version++; return true;
            }
            if (action is SceneGeneratorControl control && generators.ContainsKey(control.PlacementId))
                if (!MapGeneratorReserved(control.PlacementId))
                return ApplyGeneratorEventAction(control);
            if (action is SceneVariableAction variable) return ApplySceneVariable(variable);
            return false;
        }
    }

    public bool PersistProducedPlayerEvents(ScenePlayerLease lease, Action<IReadOnlyList<ItemSceneEventReference>> persist)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)
                || !producedPlayerEvents.TryGetValue(lease, out var pending) || pending.Count == 0) return false;
            var captured = pending.ToArray();
            RunPlayerResourceCommit(lease, player, () => { persist(captured); return true; }, combatResource: true);
            // Events appended while I/O was running belong to the next save.
            pending.RemoveRange(0, captured.Length);
            return true;
        }
    }
}
