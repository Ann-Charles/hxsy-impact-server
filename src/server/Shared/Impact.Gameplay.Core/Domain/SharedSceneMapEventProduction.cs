using Impact.Map.Runtime;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private bool mapSceneEventProduction;
    private long mapSceneEventSourceSequence;
    private readonly Dictionary<ScenePlayerLease, List<MapSceneEventProducedSource>> mapProducedSceneEvents = new();
    private readonly Dictionary<Guid, List<MapSceneEventProducedSource>> mapDeferredProducedSceneEvents = new();
    private readonly Dictionary<ScenePlayerLease, int> mapSceneEventAllowances = new();
    private readonly Dictionary<ScenePlayerLease, int> mapSceneEventOutstanding = new();
    private readonly Dictionary<Guid, MapSceneEventProductionSlot> mapDeathEventSlots = new();
    private readonly HashSet<Guid> mapCommittedDeathEvents = [];
    private readonly Dictionary<Guid, List<MapSceneEventProductionSlot>> mapCommonEventSlots = new();
    private readonly Dictionary<Guid, int> mapProducedPrefixReservations = new();
    private readonly HashSet<Guid> mapCommonPreparedEventAllowances = [];
    private readonly Dictionary<ScenePlayerLease, int> mapSceneEventAdmissionDemand = new();
    private readonly Dictionary<CombatEffectEntity, IReadOnlyDictionary<ScenePlayerLease, int>> mapSceneEventClockDemands = new();
    private bool mapSceneEventAdmissionDeferred;

    private sealed class MapSceneEventProductionSlot(SharedSceneInstance scene, MapSceneEventProducedSource source) : IDisposable
    {
        internal MapSceneEventProducedSource Source = source;
        internal bool Consumed;
        internal bool CommonOwned;
        internal bool InUse;
        public void Dispose()
        {
            lock (scene.gate)
            {
                if (Consumed) return;
                Consumed = true; scene.ReleaseMapSceneEventCredits(Source.Owner, 1);
            }
        }
    }

    private sealed class MapSceneEventSlotBatch(IReadOnlyList<MapSceneEventProductionSlot> slots) : IDisposable
    {
        public void Dispose()
        {
            foreach (var slot in slots)
            {
                slot.InUse = false;
                if (!slot.CommonOwned) slot.Dispose();
            }
        }
    }

    private sealed class MapDeathEventReservation(SharedSceneInstance scene,
        IReadOnlyDictionary<Guid, MapSceneEventProductionSlot> slots) : IDisposable
    {
        internal void Commit(SceneBiologyDeathRecord death)
        {
            if (!slots.TryGetValue(death.Incarnation, out var slot) || slot.Consumed) return;
            slot.Source = slot.Source with { NotBeforeUtcMs = checked((scene.epochUtc + death.DiedAt
                + TimeSpan.FromMilliseconds(scene.policy.BiologyDeathDelayMilliseconds)).ToUnixTimeMilliseconds()) };
            scene.ConsumeMapSceneEventSlot(slot);
            scene.mapCommittedDeathEvents.Add(death.Incarnation);
        }
        public void Dispose()
        {
            lock (scene.gate)
                foreach (var pair in slots)
                {
                    scene.mapDeathEventSlots.Remove(pair.Key);
                    pair.Value.Dispose();
                }
        }
    }

    public void EnableMapSceneEventProduction()
    {
        lock (gate) mapSceneEventProduction = true;
    }

    private void QueueProducedPlayerSceneEvent(ScenePlayerLease owner, ItemSceneEventReference root,
        Guid producerIncarnation)
    {
        if (!mapSceneEventProduction)
        {
            if (!producedPlayerEvents.TryGetValue(owner, out var pending)) producedPlayerEvents.Add(owner, pending = []);
            pending.Add(root); return;
        }
        var slot = TryReserveMapSceneEventSlot(owner, root, producerIncarnation)
            ?? throw new InvalidOperationException("A scene event producer bypassed its pre-commit slot admission.");
        ConsumeMapSceneEventSlot(slot);
    }

    private void ConsumeMapSceneEventSlot(MapSceneEventProductionSlot slot)
    {
        if (slot.Consumed) throw new InvalidOperationException("A scene event slot was consumed twice.");
        slot.Consumed = true;
        var source = slot.Source;
        if (executingMapReservation != Guid.Empty && mapReservationCompletions.ContainsKey(executingMapReservation))
        {
            if (!mapDeferredProducedSceneEvents.TryGetValue(executingMapReservation, out var deferred))
                mapDeferredProducedSceneEvents.Add(executingMapReservation, deferred = []);
            deferred.Add(source); return;
        }
        AppendProducedMapSceneEvent(source);
    }

    private void AppendProducedMapSceneEvent(MapSceneEventProducedSource source)
    {
        if (!mapProducedSceneEvents.TryGetValue(source.Owner, out var pending))
            mapProducedSceneEvents.Add(source.Owner, pending = []);
        pending.Add(source);
    }

    private void MarkMapSceneEventBackpressure(ScenePlayerLease owner, int count)
    {
        mapSceneEventAdmissionDeferred = true;
        if (mapSceneEventProduction) mapSceneEventAdmissionDemand[owner] = Math.Max(1, count);
    }

    private bool MapSceneEventClockBackpressured(CombatEffectEntity owner)
    {
        if (!mapSceneEventClockDemands.TryGetValue(owner, out var demands)) return false;
        foreach (var (producer, demand) in demands)
            if (TryPlayer(producer, out _) && demand > mapSceneEventAllowances.GetValueOrDefault(producer)
                - mapSceneEventOutstanding.GetValueOrDefault(producer)) return true;
        mapSceneEventClockDemands.Remove(owner); return false;
    }

    private void RetainMapSceneEventClockDemand(CombatEffectEntity owner)
        => mapSceneEventClockDemands[owner] = mapSceneEventAdmissionDemand.ToDictionary();

    private bool TryReserveMapWorldEventSources(IReadOnlyList<PreparedWorldEffect> effects, out IDisposable? reservation)
    {
        reservation = null;
        if (!mapSceneEventProduction) return true;
        var slots = new List<MapSceneEventProductionSlot>();
        foreach (var effect in effects.Where(effect => effect.SceneEvent is not null))
        {
            var owner = new ScenePlayerLease(effect.Owner.ActorId, effect.Owner.Incarnation);
            var common = executingMapReservation == Guid.Empty ? null : mapCommonEventSlots.GetValueOrDefault(executingMapReservation);
            var slot = common?.FirstOrDefault(value => !value.Consumed && !value.InUse && value.Source.Owner == owner
                && value.Source.MapId == effect.SceneEvent!.MapId && value.Source.EventId == effect.SceneEvent.EventId);
            if (slot is null && !mapCommonPreparedEventAllowances.Contains(executingMapReservation))
                slot = TryReserveMapSceneEventSlot(owner, effect.SceneEvent!, effect.Source.Incarnation);
            if (slot is null)
            {
                new MapSceneEventSlotBatch(slots).Dispose();
                MarkMapSceneEventBackpressure(owner, effects.Count(value => value.SceneEvent is not null
                    && value.Owner == effect.Owner));
                return false;
            }
            slot.InUse = true; slots.Add(slot); effect.SceneEventSlot = slot;
        }
        if (slots.Count != 0) reservation = new MapSceneEventSlotBatch(slots);
        return true;
    }

    public void RetainMapCombatEffectProduction(SceneMapActionReservation reservation, CandidateEffectBatchProposal? proposal)
    {
        if (proposal is null || !mapSceneEventProduction) return;
        reservation.Inspect(() =>
        {
            lock (gate)
            {
                var actions = proposal.Result.WorldActions.Where(action => action.Command is CandidateEffectSceneEventCommand).ToArray();
                if (actions.Length == 0) return true;
                if (!TryPrepareWorldEffects(actions, out var effects))
                    throw new InvalidDataException("Fixed common effect scene event qualification is unavailable.");
                if (effects.Any(effect => effect.SceneEvent is not null
                    && (!reservation.Participants.Contains(effect.Source) || !reservation.Participants.Contains(effect.Owner))))
                    throw new InvalidDataException("Fixed common effect scene event lacks its actual producer reservation.");
                var slots = new List<MapSceneEventProductionSlot>();
                foreach (var effect in effects.Where(effect => effect.SceneEvent is not null))
                {
                    var owner = new ScenePlayerLease(effect.Owner.ActorId, effect.Owner.Incarnation);
                    var slot = TryReserveMapSceneEventSlot(owner, effect.SceneEvent!, effect.Source.Incarnation);
                    if (slot is null)
                    {
                        foreach (var prior in slots) prior.Dispose();
                        MarkMapSceneEventBackpressure(owner, effects.Count(value => value.Owner == effect.Owner && value.SceneEvent is not null));
                        throw new IOException("Fixed common effect scene event capacity is unavailable before preparation.");
                    }
                    slot.CommonOwned = true; slots.Add(slot);
                }
                if (!mapCommonEventSlots.TryGetValue(reservation.OperationId, out var captured))
                {
                    captured = []; mapCommonEventSlots.Add(reservation.OperationId, captured);
                    reservation.RetainUntilRelease(() =>
                    {
                        lock (gate)
                            if (mapCommonEventSlots.Remove(reservation.OperationId, out var held))
                                foreach (var slot in held) slot.Dispose();
                    });
                }
                captured.AddRange(slots);
                return true;
            }
        });
    }

    public int MapSceneEventProductionOutstanding(ScenePlayerLease owner)
    { lock (gate) return mapSceneEventOutstanding.GetValueOrDefault(owner); }

    public void SetMapSceneEventProductionAllowance(ScenePlayerLease owner, int allowance)
    {
        if (allowance is < 0 or > 4096) throw new InvalidDataException("Invalid exported scene event production allowance.");
        lock (gate) mapSceneEventAllowances[owner] = allowance;
    }

    public void RetainMapSceneEventProductionAllowance(SceneMapActionReservation reservation, int allowance)
    {
        if (allowance is < 0 or > 4096) throw new InvalidDataException("Invalid exported scene event production allowance.");
        lock (gate)
        {
            if (mapSceneEventOutstanding.GetValueOrDefault(reservation.Source)
                - mapProducedPrefixReservations.GetValueOrDefault(reservation.OperationId) > allowance)
                throw new IOException("Fixed Game scene queue allowance does not cover its admitted Map sources before preparation.");
            mapCommonPreparedEventAllowances.Add(reservation.OperationId);
        }
        reservation.RetainUntilSettlement(completed =>
        {
            lock (gate)
            {
                mapCommonPreparedEventAllowances.Remove(reservation.OperationId);
                if (completed) SetMapSceneEventProductionAllowance(reservation.Source, allowance);
            }
        });
    }

    private MapSceneEventProductionSlot? TryReserveMapSceneEventSlot(ScenePlayerLease owner,
        ItemSceneEventReference root, Guid producerIncarnation)
    {
        if (mapRetiringPlayers.Contains(owner)) return null;
        var count = mapSceneEventOutstanding.GetValueOrDefault(owner);
        if (!mapSceneEventAllowances.TryGetValue(owner, out var allowance) || count >= allowance) return null;
        var source = new MapSceneEventProducedSource(Guid.NewGuid(), checked(++mapSceneEventSourceSequence),
            root.MapId, root.EventId, owner, producerIncarnation);
        mapSceneEventOutstanding[owner] = checked(count + 1);
        return new(this, source);
    }

    private void ReleaseMapSceneEventCredits(ScenePlayerLease owner, int count)
    {
        var current = mapSceneEventOutstanding.GetValueOrDefault(owner);
        if (count < 0 || count > current) throw new InvalidOperationException("Scene event slot accounting changed its admitted prefix.");
        if (current == count) mapSceneEventOutstanding.Remove(owner);
        else mapSceneEventOutstanding[owner] = current - count;
    }

    private bool TryReserveMapDeathSceneEvents(IReadOnlyList<SceneBiologyDeathRecord> deaths,
        out MapDeathEventReservation? reservation)
    {
        reservation = null;
        if (!mapSceneEventProduction) return true;
        var slots = new Dictionary<Guid, MapSceneEventProductionSlot>();
        foreach (var death in deaths)
        {
            if (mapCommittedDeathEvents.Contains(death.Incarnation) || mapDeathEventSlots.ContainsKey(death.Incarnation)
                || death.KillerLease is not { } owner || !TryPlayer(owner, out _) || mapRetiringPlayers.Contains(owner)
                || !actors.TryGetValue(death.Death.ActorId, out var target)
                || target.Placement?.GeneratorLifecycle is not { } lifecycle || !lifecycle.Hooks.TryGetValue(10, out var graph)) continue;
            var slot = TryReserveMapSceneEventSlot(owner, new(graph.MapId, graph.RootEventId), death.Incarnation);
            if (slot is null)
            {
                foreach (var prior in slots.Values) prior.Dispose();
                MarkMapSceneEventBackpressure(owner, slots.Values.Count(value => value.Source.Owner == owner) + 1);
                return false;
            }
            slots.Add(death.Incarnation, slot);
        }
        foreach (var pair in slots) mapDeathEventSlots.Add(pair.Key, pair.Value);
        if (slots.Count != 0) reservation = new(this, slots);
        return true;
    }

    private void CompleteMapProducedSceneEvents(Guid root, bool completed)
    {
        if (!mapDeferredProducedSceneEvents.Remove(root, out var sources)) return;
        if (!completed)
        {
            foreach (var group in sources.GroupBy(source => source.Owner)) ReleaseMapSceneEventCredits(group.Key, group.Count());
            return;
        }
        foreach (var source in sources) AppendProducedMapSceneEvent(source);
    }

    public IReadOnlyList<MapSceneEventProducedSource> PeekMapProducedSceneEvents(ScenePlayerLease owner, int maximum = 32)
    {
        if (maximum is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(maximum));
        lock (gate) return mapProducedSceneEvents.TryGetValue(owner, out var pending) ? pending.Take(maximum).ToArray() : [];
    }

    public IReadOnlyList<MapSceneEventProducedSource> CaptureAllMapProducedSceneEvents(ScenePlayerLease owner)
    {
        lock (gate)
        {
            if (!mapRetiringPlayers.Contains(owner) || mapDeferredProducedSceneEvents.Values.Any(values => values.Any(value => value.Owner == owner)))
                throw new InvalidDataException("Final Map event capture requires the true retired causal source prefix.");
            var pending = mapProducedSceneEvents.GetValueOrDefault(owner);
            if (mapSceneEventOutstanding.GetValueOrDefault(owner) != (pending?.Count ?? 0))
                throw new InvalidDataException("Final Map event capture still owns an unsettled production slot.");
            return pending?.ToArray() ?? [];
        }
    }

    private void RetireMapSceneEventProduction(ScenePlayerLease owner)
    {
        mapProducedSceneEvents.Remove(owner);
        mapSceneEventAllowances.Remove(owner); mapSceneEventOutstanding.Remove(owner); mapSceneEventAdmissionDemand.Remove(owner);
        mapSceneEventClockDemands.Remove(new(owner.ActorId, owner.Token));
    }

    public IReadOnlyList<Task> PendingMapProducedSceneEventCompletions(ScenePlayerLease owner)
    {
        lock (gate)
        {
            var roots = mapDeferredProducedSceneEvents.Where(pair => pair.Value.Any(value => value.Owner == owner))
                .Select(pair => pair.Key).ToHashSet();
            if (mapActorReservations.TryGetValue(new(owner.ActorId, owner.Token), out var actual)) roots.Add(actual);
            return roots.Select(root => mapReservationCompletions.GetValueOrDefault(root)?.Task)
                .Where(task => task is not null).Cast<Task>().ToArray();
        }
    }

    public void RetainMapProducedSceneEvents(SceneMapActionReservation reservation,
        IReadOnlyList<MapSceneEventProducedSource> sources)
    {
        lock (gate)
        {
            if (sources.Count == 0) return;
            if (executingMapReservation != reservation.OperationId || sources.Any(value => value.Owner != reservation.Source)
                || !mapProducedSceneEvents.TryGetValue(reservation.Source, out var pending)
                || !pending.Take(sources.Count).SequenceEqual(sources))
                throw new InvalidDataException("Map produced scene events changed their original actual source prefix.");
            mapProducedPrefixReservations.Add(reservation.OperationId, sources.Count);
            reservation.RetainUntilSettlement(completed =>
            {
                lock (gate)
                {
                    mapProducedPrefixReservations.Remove(reservation.OperationId);
                    if (!completed) return;
                    if (!mapProducedSceneEvents.TryGetValue(reservation.Source, out var current)
                        || !current.Take(sources.Count).SequenceEqual(sources))
                        throw new InvalidDataException("Completed Map produced scene event prefix changed before release.");
                    current.RemoveRange(0, sources.Count);
                    ReleaseMapSceneEventCredits(reservation.Source, sources.Count);
                    if (current.Count == 0) mapProducedSceneEvents.Remove(reservation.Source);
                }
            });
        }
    }
}
