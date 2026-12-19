using System.Security.Cryptography;
using System.Text;
using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// A bounded Map source survives observer disconnects and receipt loss. It is
// memory only; Game memory acceptance and Archive persistence are later stages.
internal sealed class MapNaturalEventSource(SceneInstanceIdentity identity,
    IReadOnlyDictionary<uint, MonsterRewardDefinition> definitions,
    IReadOnlyDictionary<uint, string>? qualificationGaps = null) : ISceneDeathRewardAdmission
{
    private SceneInstanceIdentity Identity { get; } = identity;
    private readonly ConcurrentDictionary<uint, MonsterRewardDefinition> qualifiedDefinitions = new(definitions);
    private readonly ConcurrentDictionary<uint, byte> gatherableDefinitions = new();
    private readonly ConcurrentDictionary<uint, string> unqualifiedDefinitions = new(qualificationGaps
        ?? new Dictionary<uint, string>());
    private readonly HashSet<uint> reportedQualifications = [];
    private readonly Queue<string> qualificationRejections = new();
    internal void RegisterQualificationGap(uint biologyId, string reason)
    {
        if (qualifiedDefinitions.ContainsKey(biologyId) || gatherableDefinitions.ContainsKey(biologyId))
            throw new InvalidDataException("One actual Map scene cannot replace a qualified reward with a gap.");
        unqualifiedDefinitions.TryAdd(biologyId, reason);
    }
    // Only bounded memory is touched under death admission. Diagnostics are
    // consumed by the Map worker/output observer after leaving the scene gate.
    internal IReadOnlyList<string> DrainQualificationRejections()
    {
        lock (gate)
        {
            var result = qualificationRejections.ToArray(); qualificationRejections.Clear(); return result;
        }
    }
    internal void RegisterDefinition(MonsterRewardDefinition definition)
    {
        if (unqualifiedDefinitions.ContainsKey(definition.BiologyId) || gatherableDefinitions.ContainsKey(definition.BiologyId))
            throw new InvalidDataException("One actual Map scene cannot replace an unqualified canonical reward.");
        var original = qualifiedDefinitions.GetOrAdd(definition.BiologyId, definition);
        if (original != definition)
            throw new InvalidDataException("One actual Map scene cannot register conflicting canonical reward definitions.");
    }
    internal void RegisterGatherableDefinition(SceneBiologyDefinition definition, MonsterRewardDefinition? reward = null,
        string? reason = null)
    {
        if (!LocalSceneInteraction.IsGatherable(definition)
            || reward is not null && (!reward.IsGathering || reward.BiologyId != definition.ClientId)
            || qualifiedDefinitions.TryGetValue(definition.ClientId, out var prior) && prior != reward)
            throw new InvalidDataException("Collection reward differs from its actual model source.");
        if (reward is not null) qualifiedDefinitions[definition.ClientId] = reward;
        if (reason is not null) unqualifiedDefinitions.TryAdd(definition.ClientId, reason);
        gatherableDefinitions.TryAdd(definition.ClientId, 0);
    }
    private readonly object gate = new();
    private readonly Dictionary<ScenePlayerLease, CharacterOwnerIdentity> owners = new();
    private readonly Dictionary<Guid, MapNaturalDeath> events = new();
    private readonly HashSet<Guid> reserved = [];
    private readonly Dictionary<Guid, Guid> pendingActions = new();
    private readonly Dictionary<CharacterOwnerIdentity, long> ownerSequences = new();
    private long sequence;
    private int reservedEventSlots;
    private const int MaximumEvents = 2048;
    internal long LastSequence { get { lock (gate) return sequence; } }
    internal bool IsQuiescent
    { get { lock (gate) return owners.Count == 0 && events.Count == 0 && reserved.Count == 0
        && pendingActions.Count == 0 && reservedEventSlots == 0; } }
    internal long OwnerPrefix(CharacterOwnerIdentity owner) { lock (gate) return ownerSequences.GetValueOrDefault(owner); }
    internal void BindOwner(SceneActorIdentity actor, CharacterOwnerIdentity owner)
    {
        if (actor.Scene != Identity) throw new InvalidDataException("Natural source actor belongs to another scene.");
        lock (gate) owners[new(actor.ActorId, actor.LeaseToken)] = owner;
    }
    internal void UnbindOwner(SceneActorIdentity actor, CharacterOwnerIdentity owner)
    {
        lock (gate)
        {
            if (events.Values.Any(value => value.RewardOwner == owner))
                throw new InvalidDataException("Map cannot forget an owner with unacknowledged natural events.");
            owners.Remove(new(actor.ActorId, actor.LeaseToken)); ownerSequences.Remove(owner);
        }
    }
    public ISceneDeathRewardReservation? TryReserve(SceneInstanceKey scene,
        IReadOnlyList<SceneBiologyDeathRecord> deaths, TimeSpan elapsed, int delayMilliseconds)
    {
        if (scene.MapId != Identity.MapKey || scene.InstanceId != Identity.InstanceId)
            throw new InvalidDataException("Natural source scene differs from the committing instance.");
        lock (gate)
        {
            var keys = deaths.Select(death => death.Incarnation).Distinct().ToArray();
            var slots = deaths.Sum(death =>
            {
                var owner = ResolveOwner(death);
                var killer = death.KillerLease is { } lease ? owners.GetValueOrDefault(lease) : null;
                return owner is not null && killer is not null && owner != killer ? 2 : 1;
            });
            if (keys.Any(key => reserved.Contains(key) || events.ContainsKey(key))
                || events.Count + reservedEventSlots + slots > MaximumEvents) return null;
            foreach (var death in deaths)
            {
                if (death.IsToolRemoval || gatherableDefinitions.ContainsKey(death.FinalActor.BiologyId)
                    && !unqualifiedDefinitions.ContainsKey(death.FinalActor.BiologyId)) continue;
                if (!qualifiedDefinitions.ContainsKey(death.FinalActor.BiologyId))
                {
                    var biologyId = death.FinalActor.BiologyId;
                    if (reportedQualifications.Add(biologyId))
                        qualificationRejections.Enqueue($"Map reward death rejected: scene={Identity}, biology={biologyId}, "
                            + $"actor={death.FinalActor.ActorId}, incarnation={death.Incarnation:N}; "
                            + unqualifiedDefinitions.GetValueOrDefault(biologyId, "No qualified current reward source is registered."));
                    return null;
                }
            }
            // Qualify the complete causal batch before consuming any random
            // inputs. No earlier complete source is rolled for a rejected cut.
            var drops = new Dictionary<Guid, IReadOnlyList<InventoryItem>>();
            foreach (var death in deaths)
            {
                if (death.IsToolRemoval || gatherableDefinitions.ContainsKey(death.FinalActor.BiologyId)
                    && !qualifiedDefinitions.ContainsKey(death.FinalActor.BiologyId))
                { drops[death.Incarnation] = []; continue; }
                var definition = qualifiedDefinitions[death.FinalActor.BiologyId];
                drops[death.Incarnation] = CandidateMonsterRewards.Roll(definition,
                    dropBonusPercent: death.RewardDropBonus);
            }
            foreach (var key in keys) reserved.Add(key);
            reservedEventSlots += slots;
            return new Reservation(this, keys, drops, deaths.ToDictionary(value => value.Incarnation, value => value.RewardSourceEnchants),
                deaths.ToDictionary(value => value.Incarnation, value => value.KillerSourceEnchants), slots);
        }
    }
    private CharacterOwnerIdentity? ResolveOwner(SceneBiologyDeathRecord death)
    {
        // Collection belongs to the actor that completed the cast, independently
        // of ordinary first-hit monster reward ownership.
        if (gatherableDefinitions.ContainsKey(death.FinalActor.BiologyId))
            return death.KillerLease is { } gatherer ? owners.GetValueOrDefault(gatherer) : null;
        var owner = death.RewardOwnerCharacterId is { } character
            ? owners.Values.FirstOrDefault(value => value.Key.CharacterId == character) : null;
        return owner ?? (death.KillerLease is { } lease ? owners.GetValueOrDefault(lease) : null);
    }
    private sealed class Reservation(MapNaturalEventSource source, Guid[] keys,
        Dictionary<Guid, IReadOnlyList<InventoryItem>> drops, Dictionary<Guid, SceneKnownEnchantState> enchantFacts,
        Dictionary<Guid, SceneKnownEnchantState> killerFacts, int slots) : ISceneDeathRewardReservation
    {
        private bool disposed;
        public void Commit(SceneBiologyDeathRecord death, long sceneVersion)
        {
            lock (source.gate)
            {
                if (disposed || !keys.Contains(death.Incarnation) || !source.reserved.Remove(death.Incarnation))
                    throw new InvalidDataException("Natural event did not own its original bounded death reservation.");
                var owner = source.ResolveOwner(death);
                var stable = Encoding.UTF8.GetBytes($"{source.Identity.Authority.InstanceId:N}/{source.Identity.Epoch}/{death.Incarnation:N}/{death.Death.Sequence}");
                var sourceId = new Guid(SHA256.HashData(stable).AsSpan(0, 16));
                var compact = death with { FinalActor = death.FinalActor with
                { CombatCache = null, OffensiveCache = null, Attributes = null } };
                var ownerSequence = owner is null ? 0 : checked(source.ownerSequences.GetValueOrDefault(owner) + 1);
                if (owner is not null) source.ownerSequences[owner] = ownerSequence;
                source.events.Add(death.Incarnation, new(sourceId, source.Identity, ++source.sequence, compact, owner, drops[death.Incarnation])
                { OwnerSequence = ownerSequence,
                    SourceEnchants = source.gatherableDefinitions.ContainsKey(death.FinalActor.BiologyId)
                        ? killerFacts[death.Incarnation] : enchantFacts[death.Incarnation],
                    TaskOnly = source.gatherableDefinitions.ContainsKey(death.FinalActor.BiologyId)
                        && !source.qualifiedDefinitions.ContainsKey(death.FinalActor.BiologyId) });
                if (death.PendingMapOperation is { } operation) source.pendingActions.Add(death.Incarnation, operation);
                var killer = death.KillerLease is { } lease ? source.owners.GetValueOrDefault(lease) : null;
                if (owner is not null && killer is not null && owner != killer && death.KillerLease is { } originalKiller)
                {
                    var taskStable = Encoding.UTF8.GetBytes($"{sourceId:N}/killer-task/{originalKiller.ActorId}/{originalKiller.Token:N}");
                    var taskSource = new Guid(SHA256.HashData(taskStable).AsSpan(0, 16));
                    var taskSequence = checked(source.ownerSequences.GetValueOrDefault(killer) + 1);
                    source.ownerSequences[killer] = taskSequence;
                    source.events.Add(taskSource, new(taskSource, source.Identity, ++source.sequence, compact, killer, [])
                    { OwnerSequence = taskSequence, SourceEnchants = killerFacts[death.Incarnation], TaskOnly = true });
                    if (death.PendingMapOperation is { } taskOperation) source.pendingActions.Add(taskSource, taskOperation);
                }
            }
        }
        public void Dispose()
        {
            lock (source.gate)
            {
                if (disposed) return;
                disposed = true;
                source.reservedEventSlots -= slots;
                foreach (var key in keys) source.reserved.Remove(key);
            }
        }
    }
    internal IReadOnlyList<MapNaturalDeath> Read(long after)
    {
        if (after < 0) throw new ArgumentOutOfRangeException(nameof(after));
        lock (gate)
        {
            // One blocked causal source fences only that owner's later source
            // prefix. Build that fence once, rather than scanning all retained
            // events for every candidate underneath this shared source gate.
            var blocked = new Dictionary<CharacterOwnerIdentity, long>();
            foreach (var key in pendingActions.Keys)
                if (events.TryGetValue(key, out var pending) && pending.RewardOwner is { } owner)
                    blocked[owner] = Math.Min(blocked.GetValueOrDefault(owner, long.MaxValue), pending.OwnerSequence);
            return events.Where(pair => !pendingActions.ContainsKey(pair.Key) && pair.Value.Sequence > after
                    && (pair.Value.RewardOwner is not { } owner || !blocked.TryGetValue(owner, out var before)
                        || before >= pair.Value.OwnerSequence))
                .Select(pair => pair.Value).OrderBy(value => value.Sequence).ToArray();
        }
    }
    public void CompleteMapOperation(Guid operation)
    {
        lock (gate)
            foreach (var key in pendingActions.Where(pair => pair.Value == operation).Select(pair => pair.Key).ToArray()) pendingActions.Remove(key);
    }
    internal void Confirm(Guid source, long prefix)
    {
        lock (gate)
        {
            var match = events.SingleOrDefault(pair => pair.Value.SourceId == source);
            if (match.Value is null || match.Value.Sequence != prefix)
                throw new InvalidDataException("Natural event acknowledgement changed its source or exact sequence.");
            events.Remove(match.Key);
            pendingActions.Remove(match.Key);
        }
    }
}
