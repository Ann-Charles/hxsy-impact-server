using System.Collections.ObjectModel;
using System.Collections.Frozen;

namespace Impact.Server.Domain;

public sealed record CandidateEffectRuntimeTransition(CombatEffectEntity Owner, CandidateEffectChange Change);
public sealed record CandidateEffectRuntimeResult(bool Accepted, bool Suppressed,
    IReadOnlyList<CandidateEffectRuntimeTransition> Transitions, string? Reason = null)
{
    public IReadOnlyList<string> DeferredChildDiagnostics { get; init; } = [];
    public IReadOnlyList<CandidateEffectControlTransition> ControlChanges { get; init; } = Array.Empty<CandidateEffectControlTransition>();
}
public sealed record CandidateCombatEffectApplication(uint EffectId, CombatEffectEntity Caster,
    CombatEffectEntity Target, ushort Level, int StackDelta, int DurationTenths)
{
    internal CandidateCombatEffectProgram? ProgramOverride { get; init; }
    // Only a spell root carries this gate. Child command probabilities have
    // their own mapped semantics and must not inherit the spell's roll.
    public CandidateSpellRootEffectAdmission? RootAdmission { get; init; }
    public bool RestoreWithoutOnce { get; init; }
    public bool PersistSelfEffect { get; init; }
    // Only the owned equipped-mount entry qualifies this capability. Generic
    // spell roots/children do not silently acquire the former unknown macro.
    public bool EquippedRideQualified { get; init; }
    public CurrentTargetedSkillDefinition? SpellSource { get; init; }
    public CandidateEffectAttackContext? AttackContext { get; init; }
    internal CandidateEffectSkillOrigin? SkillOrigin { get; init; }
    internal CandidateLinkedCommandOrigin? CommandOrigin { get; init; }
    internal TimeSpan? BirthClockOrigin { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateEffectAreaSource? AreaSource { get; init; }
}
public sealed record CandidateEffectApplicationOutcome(CandidateCombatEffectApplication Application,
    bool Accepted, bool Suppressed, string? Reason);
public sealed record CandidateEffectOwnerRegistration(CombatEffectEntity Owner,
    SceneKnownEnchantState ExternalEnchants, CandidateEffectControlSnapshot ExternalControls);
internal sealed record CandidateEffectTriggeredSpellTrace(ushort Skill, int SourceSlot, CombatEffectEntity Caster,
    CombatEffectEntity Target, Guid? ParentInstance, uint? ParentEffect)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal uint? DirectParentEffect { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateEffectAreaSource? AreaSource { get; init; }
}

public sealed record CandidateEffectBatchResult(bool Accepted,
    IReadOnlyList<CandidateEffectApplicationOutcome> Outcomes,
    IReadOnlyList<CandidateEffectRuntimeTransition> Transitions, string? Reason = null)
{
    public IReadOnlyList<string> DeferredChildDiagnostics { get; init; } = [];
    public IReadOnlyList<CandidateEffectWorldAction> WorldActions { get; init; } = [];
    internal IReadOnlyList<CandidateEffectTriggeredSpellTrace> ExecutedSpells { get; init; } = [];
    public IReadOnlyList<CandidateEffectControlTransition> ControlChanges { get; init; } = Array.Empty<CandidateEffectControlTransition>();
    public IReadOnlySet<CombatEffectEntity> SkillSourceChanges { get; init; } = FrozenSet<CombatEffectEntity>.Empty;
}

// Scene-local transactional command owner. It publishes qualified commands;
// uncompiled optional NextID children remain explicit deferred diagnostics.
// Admission/immunity, received-element minimum/baseline,
// calendar duration, persistence and
// native presentation are supplied by their separate qualified adapters.
public sealed partial class CandidateCombatEffectRuntime(
    Func<uint, CandidateCombatEffectProgramLookup> programs,
    Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity, string?> qualifyDefinition,
    Func<int, int> random,
    Func<CurrentCombatEffectDefinition, CandidateEffectControlCommand, CombatEffectEntity, CombatEffectEntity,
        CandidateEffectControlQualification?>? qualifyControl = null,
    Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity,
        CandidateEffectAttributeQualification?>? qualifyAttributeOverride = null,
    Func<CandidateGeneratedSystemEffectCommand, CombatEffectEntity, CombatEffectEntity,
        CandidateGeneratedSystemEffectQualification?>? qualifyGenerated = null,
    Func<DateTimeOffset>? calendarNow = null,
    Func<CandidateEffectTargetChildCommand, CombatEffectEntity, CombatEffectEntity, IReadOnlyList<CombatEffectEntity>?>? selectTargets = null)
{
    // Retain the earlier constructor shape for existing module consumers.
    // Native1082 p5 selects literal zero, not a level from the definition;
    // this former resolver is deliberately never invoked.
    public CandidateCombatEffectRuntime(
        Func<uint, CandidateCombatEffectProgramLookup> programs,
        Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity, string?> qualifyDefinition,
        Func<int, int> random,
        Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity, ushort?> definitionLevel,
        Func<CurrentCombatEffectDefinition, CandidateEffectControlCommand, CombatEffectEntity, CombatEffectEntity,
            CandidateEffectControlQualification?>? qualifyControl = null,
        Func<CurrentCombatEffectDefinition, CombatEffectEntity, CombatEffectEntity,
            CandidateEffectAttributeQualification?>? qualifyAttributeOverride = null,
        Func<CandidateGeneratedSystemEffectCommand, CombatEffectEntity, CombatEffectEntity,
            CandidateGeneratedSystemEffectQualification?>? qualifyGenerated = null)
        : this(programs, qualifyDefinition, random, qualifyControl, qualifyAttributeOverride, qualifyGenerated) { }

    private sealed class Owner(CombatEffectEntity entity, SceneKnownEnchantState external)
    {
        // Read caches belong only to an immutable published owner. Fork never
        // copies this flag or these results into a mutable execution graph.
        public bool IsPublished { get; private set; }
        public SceneKnownEnchantState? CachedCombinedKnown { get; set; }
        public CandidateEffectControlSnapshot? CachedControls { get; set; }
        public void MarkPublished() => IsPublished = true;
        public uint ProfessionMask { get; set; }
        public ushort ActorLevel { get; set; }
        public int Grudge { get; set; }
        public int DragonPower { get; set; }
        public CandidateBookVoidState BookVoid { get; set; } = CandidateBookVoidState.Empty;
        public CandidateResonanceState Resonance { get; set; } = CandidateResonanceState.Empty;
        public CandidateDualPistolMagazineState DualPistol { get; set; } = CandidateDualPistolMagazineState.Empty;
        public Dictionary<Guid, IReadOnlyList<Guid>> TransientEffectScopes { get; } = new();
        // Scene-memory only. These exact instance dependencies are never
        // serialized as durable Buffs or inferred again after a reconnect.
        public Dictionary<Guid, InheritedChildLifetimeScope> InheritedChildLifetimes { get; } = new();
        public CandidateDragonPuppetState DragonPuppet { get; set; } = CandidateDragonPuppetState.Empty;
        public int BloodEnergy { get; set; }
        public int DestinyPoints { get; set; }
        public int DestinyGain { get; set; }
        public int DestinyPeriodTenths { get; set; }
        public TimeSpan NextDestinyAt { get; set; }
        public TimeSpan DestinyBlockedUntil { get; set; }
        public long BloodSoulConsumptionSequence { get; set; }
        public Dictionary<(Guid Instance, int Slot), ushort> Forms { get; } = new();
        public Dictionary<(Guid Instance, int Slot), (CandidateEffectPetModifierCommand Command, long Sequence)> PetModifiers { get; } = new();
        public long PetModifierSequence { get; set; }
        public HashSet<uint> PassiveMarkers { get; } = new();
        public HashSet<uint> ScenePassiveEvents { get; } = new();
        // Reset keeps its old primary-ID entry while detaching type/time
        // indices (V15 B51930/B4D6D0/B4AC50). Scoped condition reads only;
        // never copied into a published owner or serialized as another buff.
        public Dictionary<Guid, CandidateCombatEffectInstance> ResetConditionInstances { get; } = new();
        public CandidateCombatEffectLifecycle Effects { get; set; } = new(entity);
        public CandidateCombatEffectClock Clock { get; set; } = new();
        public HashSet<Guid> PersistentInstances { get; } = new();
        public long PersistentRevision { get; set; }
        public SceneKnownEnchantState External { get; set; } = new(external.IsComplete,
            new ReadOnlyDictionary<uint, ushort>(external.Stacks.ToDictionary()));
        public Dictionary<(Guid Instance, int Slot, CandidateEffectElementField Field, byte Element), long> Contributions { get; } = new();
        public CandidateEffectElementSnapshot CompiledElements { get; set; } = new(
            new ReadOnlyDictionary<(CandidateEffectElementField, byte), short>(new Dictionary<(CandidateEffectElementField, byte), short>()));
        public CandidateEffectControlSnapshot ExternalControls { get; set; } = CandidateEffectControlSnapshot.Unknown;
        public Dictionary<(Guid Instance, int Slot, CandidateEffectControl Control), int> ControlContributions { get; } = new();
        public CandidateEffectAttributeQualification? AttributeQualification { get; set; }
        public long AttributeSequence { get; set; }
        public Dictionary<(Guid Instance, int Slot), (ushort Code, long Sequence)> AttributeContributions { get; } = new();
        public Dictionary<CandidateGeneratedSystemEffectKind, CandidateGeneratedSystemEffectInstance> Generated { get; } = new();
        public Dictionary<(Guid Instance, int Slot, ushort Group), int> SpellGroupContributions { get; } = new();
        public Dictionary<Guid, CurrentTargetedSkillDefinition?> PeriodicSpells { get; } = new();
        public Dictionary<Guid, CandidateEffectAttackContext> TriggeringAttacks { get; } = new();
        public Dictionary<Guid, CandidateEffectSkillOrigin> SkillOrigins { get; } = new();
        public Dictionary<uint, ushort> PassiveRoots { get; } = new();
        public Dictionary<Guid, uint> PassiveOrigins { get; } = new();
        public Dictionary<(Guid Instance, int Slot), CandidateEffectTimesShieldState> Shields { get; } = new();
        public Dictionary<(Guid Instance, int Slot), CandidateEffectDeathProtectionState> DeathProtections { get; } = new();
        public long DeathProtectionSequence { get; set; }
        public HashSet<Guid> HealthFloorInstances { get; } = [];
        public HashSet<Guid> DamageTransferInstances { get; } = [];
        public HashSet<Guid> LinearBlockInstances { get; } = [];
        public Dictionary<(Guid Instance, int Slot), (ushort Skill, ushort Remaining, long Version)> LimitedSkillUses { get; } = new();
        public long LimitedSkillVersion { get; set; }
        public Dictionary<Guid, IReadOnlyList<ushort>> TemporarySkillGrants { get; } = new();
        public Dictionary<Guid, IReadOnlyDictionary<ushort, ushort>> TemporarySkillSwaps { get; } = new();
        public HashSet<Guid> SkillUseReceipts { get; } = [];
        public Queue<Guid> SkillUseReceiptOrder { get; } = new();
        public Dictionary<uint, TimeSpan> EventCooldowns { get; } = new();
        public Dictionary<(Guid Instance, int Slot), (CandidateEffectHurtCountCommand Command, int Count)> HurtCounts { get; } = new();
        public Dictionary<(Guid Instance, int Slot), ActivityCheck> ActivityChecks { get; } = new();
        public Owner Fork()
        {
            var copy = new Owner(Effects.Owner, External) { Effects = Effects.Fork(), Clock = Clock.Fork(), ExternalControls = ExternalControls,
                PersistentRevision = PersistentRevision, ProfessionMask = ProfessionMask, Grudge = Grudge, DragonPower = DragonPower, ActorLevel = ActorLevel,
                BloodEnergy = BloodEnergy, BloodSoulConsumptionSequence = BloodSoulConsumptionSequence, BookVoid = BookVoid, Resonance = Resonance, DragonPuppet = DragonPuppet,
                DestinyPoints = DestinyPoints, DestinyGain = DestinyGain, DestinyPeriodTenths = DestinyPeriodTenths,
                NextDestinyAt = NextDestinyAt, DestinyBlockedUntil = DestinyBlockedUntil, DualPistol = DualPistol };
            foreach (var pair in TransientEffectScopes) copy.TransientEffectScopes.Add(pair.Key, pair.Value);
            foreach (var pair in InheritedChildLifetimes) copy.InheritedChildLifetimes.Add(pair.Key, pair.Value);
            foreach (var pair in Forms) copy.Forms.Add(pair.Key, pair.Value);
            copy.PetModifierSequence = PetModifierSequence;
            foreach (var pair in PetModifiers) copy.PetModifiers.Add(pair.Key, pair.Value);
            copy.PassiveMarkers.UnionWith(PassiveMarkers);
            copy.ScenePassiveEvents.UnionWith(ScenePassiveEvents);
            foreach (var pair in EventCooldowns) copy.EventCooldowns.Add(pair.Key, pair.Value);
            foreach (var pair in HurtCounts) copy.HurtCounts.Add(pair.Key, pair.Value);
            foreach (var pair in ActivityChecks) copy.ActivityChecks.Add(pair.Key, pair.Value);
            copy.PersistentInstances.UnionWith(PersistentInstances);
            foreach (var pair in Contributions) copy.Contributions.Add(pair.Key, pair.Value);
            copy.CompiledElements = CompiledElements;
            foreach (var pair in ControlContributions) copy.ControlContributions.Add(pair.Key, pair.Value);
            copy.AttributeQualification = AttributeQualification;
            copy.AttributeSequence = AttributeSequence;
            foreach (var pair in AttributeContributions) copy.AttributeContributions.Add(pair.Key, pair.Value);
            foreach (var pair in Generated) copy.Generated.Add(pair.Key, pair.Value);
            foreach (var pair in SpellGroupContributions) copy.SpellGroupContributions.Add(pair.Key, pair.Value);
            foreach (var pair in PeriodicSpells) copy.PeriodicSpells.Add(pair.Key, pair.Value);
            foreach (var pair in TriggeringAttacks) copy.TriggeringAttacks.Add(pair.Key, pair.Value);
            foreach (var pair in SkillOrigins) copy.SkillOrigins.Add(pair.Key, pair.Value);
            foreach (var pair in PassiveRoots) copy.PassiveRoots.Add(pair.Key, pair.Value);
            foreach (var pair in PassiveOrigins) copy.PassiveOrigins.Add(pair.Key, pair.Value);
            foreach (var pair in Shields) copy.Shields.Add(pair.Key, pair.Value);
            foreach (var pair in DeathProtections) copy.DeathProtections.Add(pair.Key, pair.Value);
            copy.DeathProtectionSequence = DeathProtectionSequence;
            foreach (var pair in LimitedSkillUses) copy.LimitedSkillUses.Add(pair.Key, pair.Value);
            copy.LimitedSkillVersion = LimitedSkillVersion;
            foreach (var pair in TemporarySkillGrants) copy.TemporarySkillGrants.Add(pair.Key, pair.Value);
            foreach (var pair in TemporarySkillSwaps) copy.TemporarySkillSwaps.Add(pair.Key, pair.Value);
            copy.SkillUseReceipts.UnionWith(SkillUseReceipts);
            foreach (var token in SkillUseReceiptOrder) copy.SkillUseReceiptOrder.Enqueue(token);
            copy.HealthFloorInstances.UnionWith(HealthFloorInstances);
            copy.DamageTransferInstances.UnionWith(DamageTransferInstances);
            copy.LinearBlockInstances.UnionWith(LinearBlockInstances);
            return copy;
        }
    }

    private sealed class Work(Dictionary<CombatEffectEntity, Owner> owners,
        IReadOnlyDictionary<CombatEffectEntity, Owner>? originals = null,
        IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>? baseKnownStates = null,
        IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>? baseControlStates = null)
    {
        public TimeSpan Now { get; set; }
        public Dictionary<CombatEffectEntity, Owner> Owners { get; } = owners;
        public IReadOnlyDictionary<CombatEffectEntity, Owner> Originals { get; } = originals ?? owners.ToDictionary();
        // Published owners are immutable. A detached execution owns only the
        // owners it actually writes; the complete index and baselines remain
        // its CAS boundary, including untouched owners.
        public HashSet<CombatEffectEntity> WrittenOwners { get; } = new();
        public Owner Write(CombatEffectEntity entity)
        {
            if (!Owners.TryGetValue(entity, out var owner)) throw new Gap("effect-participant-incarnation-unavailable");
            if (WrittenOwners.Add(entity)) Owners[entity] = owner = owner.Fork();
            return owner;
        }
        public void PutOwned(CombatEffectEntity entity, Owner owner)
        {
            Owners[entity] = owner;
            WrittenOwners.Add(entity);
        }
        public List<CandidateEffectRuntimeTransition> Changes { get; } = new();
        public List<CandidateEffectControlTransition> ControlChanges { get; } = new();
        public List<CandidateEffectWorldAction> WorldActions { get; } = new();
        public List<CandidateEffectTriggeredSpellTrace> ExecutedSpells { get; } = [];
        public CandidateCombatEffectProgram? DirectOnceProgram { get; set; }
        public CandidateEffectAreaSource? AreaSource { get; set; }
        public List<string> DeferredChildDiagnostics { get; } = new();
        public int Operations { get; set; }
        public int CleanupDepth { get; set; }
        public bool PersistSelfEffect { get; set; }
        public InheritedChildLifetimeScope? InheritedChildScope { get; set; }
        public List<InheritedChildLifetimeBinding> InheritedChildBindings { get; } = [];
        public CurrentTargetedSkillDefinition? SpellSource { get; set; }
        public CandidateEffectSkillOrigin? SkillOrigin { get; set; }
        public CandidateLinkedCommandOrigin? CommandOrigin { get; set; }
        public uint PassiveOrigin { get; set; }
        public CandidateEffectAttackContext? AttackContext { get; set; }
        public Dictionary<CombatEffectEntity, uint> AttackHealth { get; } = new();
        public Dictionary<CombatEffectEntity, uint> PreparedHealth { get; } = new();
        public List<CandidatePreparedHealthCut> HealthCuts { get; } = [];
        public List<CandidateEffectTransferredHealthChange> TransferredHealth { get; } = [];
        public Dictionary<CombatEffectEntity, SceneKnownEnchantState> BaseKnownStates { get; } =
            baseKnownStates?.ToDictionary() ?? throw new InvalidDataException("effect-work-base-known-state-required");
        public Dictionary<CombatEffectEntity, CandidateEffectControlSnapshot> BaseControlStates { get; } =
            baseControlStates?.ToDictionary() ?? owners.ToDictionary(p => p.Key, p => ControlState(p.Value));
        public HashSet<CombatEffectEntity> ExternalStateOwners { get; } = new();
        public HashSet<CombatEffectEntity> SkillSourceChanges { get; } = new();
        public int? ShieldTransitionsStart { get; set; }
    }
    private sealed class Gap(string reason) : Exception(reason);
    private Dictionary<CombatEffectEntity, Owner> owners = new();
    private void PublishOwner(CombatEffectEntity entity, Owner owner)
    {
        owner.MarkPublished();
        owners[entity] = owner;
    }
    private void PublishWork(Work work)
    {
        foreach (var entity in work.WrittenOwners)
            if (work.Owners.TryGetValue(entity, out var owner)) owner.MarkPublished();
        owners = work.Owners;
    }
    private long revision;
    private TimeSpan lastObservedTime;
    private readonly Dictionary<CombatEffectEntity, Guid> storageReservations = new();
    private readonly HashSet<CombatEffectEntity> faultedClocks = new();
    internal bool IsOwnerReserved(CombatEffectEntity owner) => storageReservations.TryGetValue(owner, out var operation)
        && operation != executingMapReservation;
    private bool OwnerClockReserved(CombatEffectEntity entity, Owner owner)
        => faultedClocks.Contains(entity) || mapRetirementClocks.Contains(entity) || storageReservations.ContainsKey(entity)
            || owner.Effects.Snapshot.Any(effect => storageReservations.ContainsKey(effect.Caster));
    private bool batchCommitInProgress;
    private object? publishingScene;
    internal IReadOnlyList<CombatEffectEntity> RegisteredOwners => Array.AsReadOnly(owners.Keys.ToArray());
    internal bool ContainsOwner(CombatEffectEntity owner) => owners.ContainsKey(owner);
    public TimeSpan? NextAt => owners.Where(p => !OwnerClockReserved(p.Key, p.Value)).Select(p => p.Value).SelectMany(o => new[] { o.Clock.NextAt,
        o.Generated.Values.Select(e => (TimeSpan?)e.ExpiresAt).Min(), o.ActivityChecks.Values.Select(value => (TimeSpan?)value.NextAt).Min(),
        o.DualPistol.Definition is { } magazine && o.DualPistol.Loaded.Count < magazine.Capacity ? (TimeSpan?)o.DualPistol.NextFillAt : null }).Min();

    internal IReadOnlyList<CombatEffectEntity> DueClockOwners(TimeSpan now) => owners
        .Where(p => !OwnerClockReserved(p.Key, p.Value)
            && (p.Value.Clock.NextAt is { } due && due <= now || p.Value.Generated.Values.Any(e => e.ExpiresAt <= now)
                || p.Value.DestinyGain > 0 && p.Value.NextDestinyAt <= now
                || p.Value.DualPistol.Definition is { } magazine && p.Value.DualPistol.Loaded.Count < magazine.Capacity
                    && p.Value.DualPistol.NextFillAt <= now
                || p.Value.ActivityChecks.Values.Any(value => value.NextAt <= now)))
        .Select(p => p.Key).ToArray();

    internal bool IsClockFaulted(CombatEffectEntity owner) => faultedClocks.Contains(owner);
    internal void SetClockFaultForScene(object scene, CombatEffectEntity owner, bool faulted)
    {
        RequireNoBatchCommit();
        if (!ReferenceEquals(publishingScene, scene))
            throw new InvalidOperationException("Only the publishing scene can isolate an effect clock.");
        if (faulted && owners.ContainsKey(owner)) faultedClocks.Add(owner);
        else faultedClocks.Remove(owner);
    }

    private void RequireNoBatchCommit()
    {
        if (batchCommitInProgress) throw new InvalidOperationException("An effect batch HP commit cannot reenter its runtime.");
    }

    private void RequireStandaloneWrite()
    {
        RequireNoBatchCommit();
        if (publishingScene is not null)
            throw new InvalidOperationException("A scene-bound effect runtime must publish changes through its owning scene.");
    }

    internal bool CanPublishToScene(object scene) => publishingScene is null || ReferenceEquals(publishingScene, scene);
    internal bool IsSceneBound => publishingScene is not null;

    public void RegisterOwner(CombatEffectEntity entity, SceneKnownEnchantState knownExternal,
        CandidateEffectControlSnapshot? externalControls = null)
    {
        RequireStandaloneWrite();
        ArgumentNullException.ThrowIfNull(knownExternal);
        if (owners.Keys.Any(e => e.ActorId == entity.ActorId))
            throw new InvalidOperationException("An actor incarnation already owns effects.");
        PublishOwner(entity, new(entity, knownExternal)
            { ExternalControls = (externalControls ?? CandidateEffectControlSnapshot.Unknown).Freeze() });
        revision++;
    }

    public bool RemoveOwner(CombatEffectEntity entity)
    {
        RequireStandaloneWrite();
        return RemoveOwnerCore(entity);
    }

    internal bool RemoveOwnerForScene(object scene, CombatEffectEntity entity)
    {
        RequireNoBatchCommit();
        if (!ReferenceEquals(publishingScene, scene))
            throw new InvalidOperationException("Only the publishing scene can remove a bound effect owner.");
        return RemoveOwnerCore(entity);
    }

    private bool RemoveOwnerCore(CombatEffectEntity entity)
    {
        if (!owners.Remove(entity)) return false;
        faultedClocks.Remove(entity);
        mapRetirementClocks.Remove(entity);
        revision++;
        return true;
    }

    // The scene supplies its current non-runtime contributions (item buffs,
    // passives, Fury, equipment). Partial snapshots retain IsComplete=false;
    // they must never turn an unknown passive into a known absence.
    public bool UpdateKnownExternal(CombatEffectEntity entity, SceneKnownEnchantState knownExternal)
    {
        RequireStandaloneWrite();
        ArgumentNullException.ThrowIfNull(knownExternal);
        if (!owners.TryGetValue(entity, out var owner)) return false;
        var next = owner.Fork();
        next.External = new(knownExternal.IsComplete,
            new ReadOnlyDictionary<uint, ushort>(knownExternal.Stacks.ToDictionary()));
        PublishOwner(entity, next);
        revision++;
        return true;
    }

    public IReadOnlyList<CandidateCombatEffectInstance> PersistentSnapshot(CombatEffectEntity entity)
        => owners[entity].Effects.Snapshot.Where(i => owners[entity].PersistentInstances.Contains(i.InstanceId)).ToArray();

    // Only fields persisted by the self-effect store matter. Periodic clocks,
    // temporary effects, caster metadata and other owners cannot dirty this set.
    public long PersistentRevision(CombatEffectEntity entity) => owners[entity].PersistentRevision;
    private static (uint Effect, ushort Level, ushort Stack, TimeSpan? End)[] PersistentState(Owner owner)
        => owner.Effects.Snapshot.Where(i => owner.PersistentInstances.Contains(i.InstanceId))
            .Select(i => (Effect: i.Definition.EffectId, i.Level, i.Stack, End: i.ExpiresAt))
            .OrderBy(i => i.Effect).ThenBy(i => i.Level).ThenBy(i => i.Stack).ThenBy(i => i.End).ToArray();

    private void StampPersistentRevisions(Work work, IReadOnlyList<CombatEffectEntity>? changed = null)
    {
        foreach (var entity in changed ?? work.Owners.Keys.ToArray())
        {
            if (!work.Owners.TryGetValue(entity, out var next)) continue;
            owners.TryGetValue(entity, out var before);
            var previous = before is null ? [] : PersistentState(before);
            var persistentChanged = !previous.SequenceEqual(PersistentState(next));
            var nextRevision = checked((before?.PersistentRevision ?? 0) + (persistentChanged ? 1 : 0));
            if (next.PersistentRevision != nextRevision) work.Write(entity).PersistentRevision = nextRevision;
        }
    }

    public IReadOnlyList<CandidateCombatEffectInstance> Snapshot(CombatEffectEntity entity) => owners[entity].Effects.Snapshot;
    public IReadOnlyList<CandidateGeneratedSystemEffectInstance> GeneratedSnapshot(CombatEffectEntity entity)
        => Array.AsReadOnly(owners[entity].Generated.Values.OrderBy(e => e.Kind).ToArray());
    public SceneKnownEnchantState KnownState(CombatEffectEntity entity) => Combine(owners[entity], owners[entity].Effects.KnownState);
    public CandidateEffectElementSnapshot ElementState(CombatEffectEntity entity) => ElementState(owners[entity]);
    public int ReceivedSpellGroupRate(CombatEffectEntity entity, ushort group)
        => ReadSpellGroupRate(owners[entity], group);
    private int ReadSpellGroupRate(Owner owner, ushort group)
    {
        if (!owner.External.IsComplete || owner.External.Stacks.Any(p => p.Value != 0
            && (owner.External.Program(p.Key, programs) is not { } program || program.SpellGroups.Count != 0)))
            throw new InvalidDataException("spell-group-external-contribution-owner-unavailable");
        // Standalone lifecycle inspection compatibility. Scene damage consumes
        // the common attribute snapshot, never this raw producer ledger.
        return checked((int)owner.SpellGroupContributions.Where(p => p.Key.Group == group).Sum(p => (long)p.Value));
    }
    public CandidateEffectControlSnapshot ControlState(CombatEffectEntity entity) => ControlState(owners[entity]);
    public CandidateEffectAttributeSnapshot AttributeState(CombatEffectEntity entity) => AttributeState(owners[entity]);
    public long AttributeRevision => revision;
    private CandidateCombatEffectProgram? ProgramOf(CandidateCombatEffectInstance instance)
        => instance.Definition.RuntimeProgram ?? programs(instance.Definition.EffectId).Program;
    internal CandidateEffectEventProgram? EventProgramOf(CandidateCombatEffectInstance instance) => ProgramOf(instance)?.EventProgram;

    public IReadOnlyList<CombatBuffAttributeState> AttributeSources(CombatEffectEntity entity) => AttributeSources(owners[entity]);
    private IReadOnlyList<CombatBuffAttributeState> AttributeSources(Owner owner) => Array.AsReadOnly(
        owner.Effects.Snapshot.Select(instance => new CombatBuffAttributeState(instance,
            Array.AsReadOnly(owner.Contributions.Where(p => p.Key.Instance == instance.InstanceId)
                .OrderBy(p => p.Key.Slot).ThenBy(p => p.Key.Field).ThenBy(p => p.Key.Element)
                .Select(p => new CombatBuffElementContribution(p.Key.Slot, p.Key.Field, p.Key.Element, p.Value)).ToArray()),
            owner.AttributeContributions.Where(p => p.Key.Instance == instance.InstanceId)
                .OrderBy(p => p.Value.Sequence).Select(p => new CombatBuffAttributeOverride(p.Key.Slot, p.Value.Code, p.Value.Sequence))
                .LastOrDefault())
            { BasicAttributes = ProgramOf(instance)?.BasicAttributes ?? [],
                LevelAttributeBasis = ProgramOf(instance)?.LevelAttributeBasis?.Invoke(instance.Level),
                AttributeDamageRateLimit = ProgramOf(instance)?.AttributeDamageRateLimit,
                AttributeAgainstTargetRateLimit = ProgramOf(instance)?.AttributeAgainstTargetRateLimit,
                SpellGroups = Array.AsReadOnly(owner.SpellGroupContributions.Where(p => p.Key.Instance == instance.InstanceId)
                    .Select(p => new CombatBuffSpellGroupContribution(p.Key.Slot, p.Key.Group, p.Value)).ToArray()) })
            .OrderBy(s => s.Override?.Sequence ?? 0).ThenBy(s => s.Instance.InstanceId).ToArray());
    private static CandidateEffectAttributeSnapshot AttributeState(Owner owner)
    {
        if (owner.AttributeQualification is not { } qualified) return CandidateEffectAttributeSnapshot.Unknown;
        var code = owner.AttributeContributions.Count == 0 ? qualified.BaselineOverride
            : owner.AttributeContributions.Values.MaxBy(value => value.Sequence).Code;
        return new(code, qualified.Provenance);
    }
    public bool UpdateExternalControls(CombatEffectEntity entity, CandidateEffectControlSnapshot externalControls)
    {
        RequireStandaloneWrite();
        ArgumentNullException.ThrowIfNull(externalControls);
        var frozen = externalControls.Freeze();
        if (!owners.TryGetValue(entity, out var owner)) return false;
        var proposed = owner.Fork();
        proposed.ExternalControls = frozen;
        ControlState(proposed); // Reject overflow before touching the owner/revision.
        PublishOwner(entity, proposed);
        revision++;
        return true;
    }
    private static CandidateEffectControlSnapshot ControlState(Owner owner)
    {
        if (owner.IsPublished && owner.CachedControls is { } cached) return cached;
        var counts = owner.ExternalControls.Counts.ToDictionary();
        foreach (var group in owner.ControlContributions.GroupBy(p => p.Key.Control))
        {
            var count = (long)counts.GetValueOrDefault(group.Key) + group.Sum(p => (long)p.Value);
            if (count is < 0 or > short.MaxValue) throw new Gap("effect-control-counter-domain-unavailable");
            counts[group.Key] = (short)count;
        }
        var result = new CandidateEffectControlSnapshot(owner.ExternalControls.IsComplete,
            new ReadOnlyDictionary<CandidateEffectControl, short>(counts),
            "qualified external controls plus captured V15 candidate command contributions");
        if (owner.IsPublished) owner.CachedControls = result;
        return result;
    }
    private static CandidateEffectElementSnapshot ElementState(Owner owner) => owner.CompiledElements;
    private static void CompileElements(Owner owner) => owner.CompiledElements = new(
        new ReadOnlyDictionary<(CandidateEffectElementField, byte), short>(owner.Contributions
            .GroupBy(p => (p.Key.Field, p.Key.Element)).ToDictionary(g => g.Key,
                g => unchecked((short)g.Sum(p => p.Value)))));

    public CandidateEffectRuntimeResult Apply(uint effectId, CombatEffectEntity caster, CombatEffectEntity target,
        ushort level, int stackDelta, int durationTenths, TimeSpan now)
    {
        RequireStandaloneWrite();
        var work = Fork();
        try
        {
            Advance(work, now);
            var mutation = Apply(work, effectId, caster, target, level, stackDelta, durationTenths, now);
            if (!mutation.Accepted) return new(false, false, [], mutation.Reason);
            if (InheritedChildLifetimeFailure(work) is { } childFailure) throw new Gap(childFailure);
            StampPersistentRevisions(work);
            PublishWork(work);
            revision++;
            return new(true, mutation.Suppressed, work.Changes.AsReadOnly())
            { ControlChanges = work.ControlChanges.AsReadOnly(), DeferredChildDiagnostics = work.DeferredChildDiagnostics.AsReadOnly() };
        }
        catch (Gap error) { return new(false, false, [], error.Message); }
    }

    public CandidateEffectRuntimeResult Advance(TimeSpan now)
    {
        RequireStandaloneWrite();
        var work = Fork();
        try
        {
            Advance(work, now);
            if (InheritedChildLifetimeFailure(work) is { } childFailure) throw new Gap(childFailure);
            StampPersistentRevisions(work);
            PublishWork(work);
            revision++;
            return new(true, false, work.Changes.AsReadOnly()) { ControlChanges = work.ControlChanges.AsReadOnly() };
        }
        catch (Gap error) { return new(false, false, [], error.Message); }
    }

    // A spell can reference several effects, including repeated IDs. Keep the
    // original order and run them against one detached graph. Native admission
    // refusals are individual outcomes; an unknown consumer invalidates the
    // whole proposed graph. A scene still owns HP/resource and wire commits.
    public CandidateEffectBatchResult ApplyBatch(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now)
    {
        RequireStandaloneWrite();
        var proposal = PrepareBatch(applications, now);
        if (!proposal.Result.Accepted) return proposal.Result;
        return proposal.TryCommit(() => { }) ? proposal.Result
            : new(false, [], [], "effect-batch-proposal-stale");
    }

    public CandidateEffectBatchProposal PrepareBatch(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now)
        => PrepareBatchCore(applications, now, null);

    internal CandidateEffectBatchProposal PrepareSelfAttributeBatch(IEnumerable<CandidateCombatEffectApplication> applications,
        IReadOnlyList<CandidateCombatEffectApplication> selfAttributes, TimeSpan now)
        => PrepareBatchCore(applications, now, null, selfAttributes);

    internal CandidateEffectBatchProposal PrepareRecoveryBatch(IEnumerable<CandidateCombatEffectApplication> applications,
        IReadOnlyList<CandidateCombatEffectApplication> selfAttributes, IReadOnlyList<CandidateEffectWorldAction> recovery,
        TimeSpan now)
        => PrepareBatchCore(applications, now, null, selfAttributes, recovery);

    private CandidateEffectBatchProposal PrepareBatchCore(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, Action<Work>? resourceCommit,
        IReadOnlyList<CandidateCombatEffectApplication>? selfAttributes = null,
        IReadOnlyList<CandidateEffectWorldAction>? recovery = null)
    {
        RequireNoBatchCommit();
        ArgumentNullException.ThrowIfNull(applications);
        var inputs = applications.ToArray();
        if (inputs.Any(input => input is null)) throw new ArgumentException("Effect applications cannot contain null.", nameof(applications));
        var work = Fork();
        var expectedRevision = revision;
        var outcomes = new List<CandidateEffectApplicationOutcome>();
        try
        {
            PrepareOperationTime(work, now);
            resourceCommit?.Invoke(work);
            var changesBeforeRoots = work.Changes.Count;
            foreach (var input in inputs)
            {
                var result = ApplyRoot(work, input, now);
                outcomes.Add(new(input, result.Accepted, result.Suppressed, result.Reason));
            }
            if (selfAttributes is { Count: > 0 })
            {
                // Bind only to a self root actually installed/refreshed by
                // this cast and still alive in the same staged graph. Empty
                // resource suppression or a toggle/removal must not recreate
                // a self attribute/event-source rider after the root's End
                // already removed it. Event installation executes no hit.
                var installed = work.Changes.Skip(changesBeforeRoots)
                    .Where(change => change.Change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed)
                    .Select(change => (change.Owner, Instance: change.Change.After ?? change.Change.Before))
                    .Where(change =>
                    outcomes.Any(outcome => outcome.Accepted && !outcome.Suppressed
                        && outcome.Application.Caster == change.Owner && outcome.Application.Target == change.Owner
                        && outcome.Application.EffectId == change.Instance.Definition.EffectId)
                    && work.Owners[change.Owner].Effects.Snapshot.Any(instance => instance.InstanceId == change.Instance.InstanceId))
                    .Select(change => change.Owner).ToHashSet();
                foreach (var attribute in selfAttributes)
                {
                    if (attribute.Caster != attribute.Target) throw new Gap("self-attribute-follow-up-owner-mismatch");
                    if (!installed.Contains(attribute.Caster)) continue;
                    var result = ApplyRoot(work, attribute, now);
                    outcomes.Add(new(attribute, result.Accepted, result.Suppressed, result.Reason));
                }
            }
            if (recovery is not null)
                foreach (var action in recovery)
                {
                    if (action.Command is not CandidateEffectPeriodicHealthAction { TopLevelSpellRecovery: true,
                            EffectKind: 1, Spell.Damage.Attribute: 7 } heal
                        || !work.Owners.ContainsKey(action.Caster) || !work.Owners.ContainsKey(action.Target)
                        || heal.MinimumRate < 0 || heal.MinimumRate != heal.MaximumRate
                        || heal.MinimumAttackRate < 0 || heal.MinimumAttackRate != heal.MaximumAttackRate)
                        throw new Gap("spell-recovery-fixed-source-unavailable");
                    work.WorldActions.Add(action);
                }
            return CreateProposal(work, expectedRevision, outcomes);
        }
        // Do not return pre-abort accepted outcomes: callers must not mistake
        // staged roots for committed effects when deciding notifications.
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    // A clock source owns its complete proposal, including every child target
    // and HP result. This is not a split by health recipient: cross-owner
    // effects remain one atomic graph. An unrelated clock is never consumed
    // merely because another source's periodic command cannot qualify.
    internal CandidateEffectBatchProposal PrepareClockAdvance(CombatEffectEntity clockOwner, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (!owners.TryGetValue(clockOwner, out var owner) || OwnerClockReserved(clockOwner, owner))
            return RejectedProposal("effect-clock-owner-unavailable");
        var work = Fork();
        try
        {
            Advance(work, now, clockOwner);
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    public CandidateCombatEffectExecution BeginExecution(TimeSpan now,
        Func<CombatEffectEntity, IReadOnlyList<CombatBuffAttributeState>, PlayerBattleAttributeSnapshot?>? projectAttributes = null)
    {
        RequireNoBatchCommit();
        var expectedRevision = revision;
        var work = Fork();
        var outcomes = new List<CandidateEffectApplicationOutcome>();
        string? failure = null;
        var sealedExecution = false;
        var operationInProgress = false;
        try { PrepareOperationTime(work, now); }
        catch (Gap error) { failure = error.Message; }
        var frames = new Dictionary<CombatEffectEntity, PlayerBattleAttributeSnapshot?>();
        void CheckOpen()
        {
            RequireNoBatchCommit();
            if (sealedExecution) throw new InvalidOperationException("The detached effect execution is sealed.");
            if (failure is not null) throw new InvalidDataException(failure);
            if (revision != expectedRevision) throw new InvalidDataException("effect-execution-stale");
        }
        Owner GetOwner(CombatEffectEntity entity)
        {
            CheckOpen();
            return work.Owners.TryGetValue(entity, out var owner) ? owner
                : throw new InvalidDataException("effect-execution-owner-incarnation-unavailable");
        }
        PlayerBattleAttributeSnapshot? ReadFrame(CombatEffectEntity entity)
        {
            var owner = GetOwner(entity);
            if (projectAttributes is null) return null;
            if (operationInProgress)
                throw new InvalidOperationException("An attribute phase cannot reenter an executing effect command or preview.");
            if (!frames.TryGetValue(entity, out var frame))
            {
                operationInProgress = true;
                try
                {
                    frame = projectAttributes(entity, AttributeSources(owner));
                    CheckOpen();
                    frames.Add(entity, frame);
                }
                catch
                {
                    failure = "effect-execution-attribute-preview-failed";
                    throw;
                }
                finally { operationInProgress = false; }
            }
            return frame;
        }
        void CheckWritable()
        {
            CheckOpen();
            if (operationInProgress) throw new InvalidOperationException("Detached effect execution cannot reenter a command or random operation.");
        }
        CandidateEffectBatchResult Step(IEnumerable<CandidateCombatEffectApplication> applications)
        {
            CheckWritable();
            operationInProgress = true;
            var changesStart = work.Changes.Count;
            var controlChangesStart = work.ControlChanges.Count;
            var worldActionsStart = work.WorldActions.Count;
            var outcomesStart = outcomes.Count;
            var diagnosticsStart = work.DeferredChildDiagnostics.Count;
            try
            {
                ArgumentNullException.ThrowIfNull(applications);
                foreach (var input in applications)
                {
                    if (input is null) throw new Gap("null-effect-execution-application");
                    var mutation = ApplyRoot(work, input, now);
                    outcomes.Add(new(input, mutation.Accepted, mutation.Suppressed, mutation.Reason));
                }
                // Each command batch is a distinct staged attribute phase.
                // Unread owners need no preview; a later read must see this
                // batch's effects, including real removal/End contributions.
                frames.Clear();
                return new(true, Array.AsReadOnly(outcomes.Skip(outcomesStart).ToArray()),
                    Array.AsReadOnly(work.Changes.Skip(changesStart).ToArray()))
                    { ControlChanges = Array.AsReadOnly(work.ControlChanges.Skip(controlChangesStart).ToArray()),
                        DeferredChildDiagnostics = Array.AsReadOnly(work.DeferredChildDiagnostics.Skip(diagnosticsStart).ToArray()),
                        WorldActions = Array.AsReadOnly(work.WorldActions.Skip(worldActionsStart).ToArray()) };
            }
            catch (Gap error)
            {
                failure = error.Message;
                return new(false, [], [], failure);
            }
            catch (Exception)
            {
                // Enumeration/admission adapters can throw after earlier
                // roots were staged. Such a graph can never be sealed valid.
                failure = "effect-execution-adapter-failed";
                throw;
            }
            finally { operationInProgress = false; }
        }
        int Next(int bound)
        {
            CheckWritable();
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
            operationInProgress = true;
            try { return Draw(bound); }
            catch (Gap error) { failure = error.Message; throw new InvalidDataException(failure, error); }
            catch (Exception) { failure = "effect-execution-random-adapter-failed"; throw; }
            finally { operationInProgress = false; }
        }
        uint Absorb(CombatEffectEntity entity, uint damage)
        {
            CheckWritable(); operationInProgress = true;
            try { var value = AbsorbShieldDamage(work, entity, damage); frames.Clear(); return value; }
            catch (Gap error) { failure = error.Message; throw new InvalidDataException(failure, error); }
            catch (Exception) { failure = "shield-effect-execution-failed"; throw; }
            finally { operationInProgress = false; }
        }
        CandidateEffectBatchProposal Seal()
        {
            RequireNoBatchCommit();
            if (operationInProgress) throw new InvalidOperationException("An executing effect command cannot seal its graph.");
            if (sealedExecution) throw new InvalidOperationException("The detached effect execution is sealed.");
            sealedExecution = true;
            return failure is not null ? RejectedProposal(failure)
                : revision != expectedRevision ? RejectedProposal("effect-execution-stale")
                : CreateProposal(work, expectedRevision, outcomes);
        }
        CandidateEffectHealthResolution Health(CombatEffectEntity entity, uint current, uint maximum, long delta,
            CandidateIncomingDamageContext? incoming)
        {
            CheckWritable(); operationInProgress = true;
            try { var value = ResolveHealthChange(work, entity, current, maximum, delta, incoming); frames.Clear(); return value; }
            catch (Gap error) { failure = error.Message; throw new InvalidDataException(failure, error); }
            catch (Exception) { failure = "health-effect-execution-failed"; throw; }
            finally { operationInProgress = false; }
        }
        void Movement(IEnumerable<uint> effects, CombatEffectEntity caster, CombatEffectEntity target)
        {
            CheckWritable(); operationInProgress = true;
            try { StageMovement(work, effects, caster, target, now); }
            catch (Gap error) { failure = error.Message; throw new InvalidDataException(failure, error); }
            catch (Exception) { failure = "movement-effect-execution-failed"; throw; }
            finally { operationInProgress = false; }
        }
        return new(Step, entity => { var owner = GetOwner(entity); return Combine(owner, owner.Effects.KnownState); },
            entity => ElementState(GetOwner(entity)), Next, Seal, entity => ControlState(GetOwner(entity)),
            entity => AttributeState(GetOwner(entity)), ReadFrame,
            (entity, group) => projectAttributes is null ? ReadSpellGroupRate(GetOwner(entity), group)
                : ReadFrame(entity)?.Modifiers.SpellGroup(group)
                    ?? throw new InvalidDataException("spell-group-public-snapshot-unavailable"),
            (entity, group) => Array.AsReadOnly(GetOwner(entity).Effects.Snapshot.SelectMany(instance =>
                ProgramOf(instance)?.SpellHits ?? []).Where(command => command.SpellGroup == group).ToArray()), Absorb,
            entity => ProfessionResourceOf(GetOwner(entity)), Health, Movement);
    }

    private CandidateEffectBatchProposal RejectedProposal(string reason) =>
        new(new(false, [], [], reason), () => false, (_, _) => false, () => null,
            new ReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>(new Dictionary<CombatEffectEntity, CandidateEffectControlSnapshot>()), this);

    // V15 SEffectData commands_move execute at CastTest, before hit admission
    // and independently of Once/Start. They create no parent enchant or roll.
    public CandidateEffectBatchProposal PrepareMovement(IEnumerable<uint> effectIds, CombatEffectEntity caster,
        CombatEffectEntity target, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork();
        if (!work.Owners.ContainsKey(caster) || !work.Owners.ContainsKey(target))
            return RejectedProposal("movement-effect-participant-unavailable");
        try
        {
            StageMovement(work, effectIds, caster, target, now);
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    private void StageMovement(Work work, IEnumerable<uint> effectIds, CombatEffectEntity caster,
        CombatEffectEntity target, TimeSpan now)
    {
        if (!work.Owners.ContainsKey(caster) || !work.Owners.ContainsKey(target))
            throw new Gap("movement-effect-participant-unavailable");
        foreach (var id in effectIds.Where(id => id != 0))
        {
            var lookup = programs(id);
            var program = lookup.Program ?? throw new Gap(lookup.Reason ?? "movement-effect-program-unavailable");
            foreach (var command in program.Movement) ExecuteOnce(work, command, caster, target, 0, now);
        }
    }

    private CandidateEffectBatchProposal CreateProposal(Work work, long expectedRevision,
        IReadOnlyList<CandidateEffectApplicationOutcome> outcomes, Guid? storageToken = null)
    {
        if (OwnedSummonSourceFailure(work) is { } summonFailure) return RejectedProposal(summonFailure);
        if (InheritedChildLifetimeFailure(work) is { } childFailure) return RejectedProposal(childFailure);
        var result = new CandidateEffectBatchResult(true, Array.AsReadOnly(outcomes.ToArray()),
            Array.AsReadOnly(work.Changes.ToArray())) { ControlChanges = Array.AsReadOnly(work.ControlChanges.ToArray()),
                DeferredChildDiagnostics = Array.AsReadOnly(work.DeferredChildDiagnostics.ToArray()),
                WorldActions = Array.AsReadOnly(work.WorldActions.ToArray()),
                SkillSourceChanges = work.SkillSourceChanges.ToFrozenSet(),
                ExecutedSpells = Array.AsReadOnly(work.ExecutedSpells.ToArray()) };
        var used = false;
        IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>? committedStates = null;
        var preparedStates = new ReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>(
            work.Owners.ToDictionary(pair => pair.Key, pair => Combine(pair.Value, pair.Value.Effects.KnownState)));
        var preparedControls = new ReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>(
            work.Owners.ToDictionary(pair => pair.Key, pair => ControlState(pair.Value)));
        var changed = work.Owners.Keys.Union(work.Originals.Keys).Where(key =>
            !work.Owners.TryGetValue(key, out var next) || !work.Originals.TryGetValue(key, out var previous)
            || !SameOwner(previous, next)).ToArray();
        IEnumerable<CombatEffectEntity> attributeOwners = publishingScene is null ? work.Owners.Keys : changed;
        var participants = changed.Concat(work.WorldActions.SelectMany(EffectActionParticipants))
            .Concat(outcomes.SelectMany(o => new[] { o.Application.Caster, o.Application.Target }))
            .Concat(work.PreparedHealth.Keys).Concat(work.HealthCuts.Select(cut => cut.Target)).Distinct().ToArray();
        bool Blocked() => participants.Any(key => storageReservations.TryGetValue(key, out var token)
            && token != storageToken && token != executingMapReservation);
        bool Current() => !used && !batchCommitInProgress && revision == expectedRevision && !Blocked();
        CandidateEffectCommitReservation? Reserve()
        {
            if (!Current() || storageToken is not null || participants.Any(key => !owners.ContainsKey(key))) return null;
            var token = executingMapReservation != Guid.Empty ? executingMapReservation : Guid.NewGuid();
            var added = participants.Where(key => !storageReservations.ContainsKey(key)).ToArray();
            foreach (var key in added) storageReservations.Add(key, token);
            CandidateEffectBatchProposal? Rebase()
            {
                if (participants.Any(key => !owners.TryGetValue(key, out var live)
                    || !work.Originals.TryGetValue(key, out var baseline) || !SameOwner(baseline, live))) return null;
                var merged = Fork();
                foreach (var key in changed)
                    if (work.Owners.TryGetValue(key, out var prepared)) merged.PutOwned(key, prepared.Fork());
                    else merged.Owners.Remove(key);
                merged.Changes.AddRange(work.Changes); merged.ControlChanges.AddRange(work.ControlChanges);
                merged.WorldActions.AddRange(work.WorldActions); merged.ExternalStateOwners.UnionWith(work.ExternalStateOwners);
                merged.SkillSourceChanges.UnionWith(work.SkillSourceChanges);
                merged.InheritedChildBindings.AddRange(work.InheritedChildBindings);
                merged.DeferredChildDiagnostics.AddRange(work.DeferredChildDiagnostics);
                merged.ShieldTransitionsStart = work.ShieldTransitionsStart;
                merged.Now = work.Now;
                foreach (var pair in work.PreparedHealth) merged.PreparedHealth[pair.Key] = pair.Value;
                merged.HealthCuts.AddRange(work.HealthCuts); merged.TransferredHealth.AddRange(work.TransferredHealth);
                return CreateProposal(merged, revision, outcomes, token);
            }
            return new(Array.AsReadOnly(participants), Rebase, () =>
            {
                foreach (var key in added)
                    if (storageReservations.GetValueOrDefault(key) == token) storageReservations.Remove(key);
            });
        }
        bool Commit(object? scene, Action beforeEffects)
        {
            RequireNoBatchCommit();
            if (work.WorldActions.Count != 0 && scene is null) return false;
            if (!Current() || publishingScene is not null && !ReferenceEquals(publishingScene, scene)) return false;
            used = true;
            batchCommitInProgress = true;
            try
            {
                StampPersistentRevisions(work, changed);
                beforeEffects();
                publishingScene ??= scene;
                PublishWork(work);
                revision++;
                committedStates = preparedStates;
                return true;
            }
            catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
            {
                // The authority reports an uncommitted busy/locked transaction.
                // Preserve its detached graph for the scene's same-cut retry;
                // all other callback failures permanently consume the proposal.
                used = false;
                throw;
            }
            finally { batchCommitInProgress = false; }
        }
        return new(result, Current, Commit, () => committedStates, preparedControls, this,
            preparedStates, new ReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>(work.BaseKnownStates.ToDictionary()),
            new ReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>(work.BaseControlStates.ToDictionary()),
            Array.AsReadOnly(work.ExternalStateOwners.ToArray()))
        {
            ReserveStorage = Reserve,
            StorageReserved = storageToken is not null,
            HealthCuts = work.HealthCuts.ToArray(), TransferredHealth = work.TransferredHealth.ToArray(),
            ShieldTransitionsStart = work.ShieldTransitionsStart,
            PrepareHealthChange = (target, hp, maximum, delta, incoming) =>
            {
                if (!Current()) throw new InvalidDataException("health-effect-proposal-stale");
                var next = ForkPrepared(work);
                try { return new(ResolveHealthChange(next, target, hp, maximum, delta, incoming),
                    CreateProposal(next, expectedRevision, outcomes, storageToken)); }
                catch (Gap error) { throw new InvalidDataException(error.Message, error); }
            },
            PrepareShieldDamage = (target, damage) =>
            {
                if (!Current()) throw new InvalidDataException("shield-effect-proposal-stale");
                var next = ForkPrepared(work);
                try
                {
                    var remaining = AbsorbShieldDamage(next, target, damage);
                    return new(remaining, CreateProposal(next, expectedRevision, outcomes, storageToken));
                }
                catch (Gap error) { throw new InvalidDataException(error.Message, error); }
            },
            ReservationConflict = Blocked,
            PreparedClockGeneration = (entity, instance) => work.Owners.TryGetValue(entity, out var owner)
                ? owner.Clock.ReadGeneration(instance) : null,
            AttributeRevision = checked(expectedRevision + 1),
            // The complete graph above remains the original CAS/validation
            // boundary. Only changed producers need source projection and
            // factory publication. An effect's last removal deliberately
            // retains its owner with an empty list, clearing old sources.
            // First scene binding must also publish pre-existing standalone
            // owner effects, even if this proposal itself only binds them.
            ProposedAttributeSources = new ReadOnlyDictionary<CombatEffectEntity, IReadOnlyList<CombatBuffAttributeState>>(
                attributeOwners.ToDictionary(owner => owner,
                    owner => work.Owners.TryGetValue(owner, out var next) ? AttributeSources(next) : (IReadOnlyList<CombatBuffAttributeState>)[]))
        };
    }

    // Registration after scene binding is detached, like effect execution.
    // The supplied baselines must match the actual scene before publication.
    public CandidateEffectBatchProposal PrepareOwnerRegistrations(IEnumerable<CandidateEffectOwnerRegistration> registrations)
    {
        RequireNoBatchCommit();
        ArgumentNullException.ThrowIfNull(registrations);
        var inputs = registrations.ToArray();
        if (inputs.Any(input => input is null)) throw new ArgumentException("Owner registrations cannot contain null.", nameof(registrations));
        var work = Fork();
        var expectedRevision = revision;
        foreach (var input in inputs)
        {
            ArgumentNullException.ThrowIfNull(input.ExternalEnchants);
            ArgumentNullException.ThrowIfNull(input.ExternalControls);
            if (work.Owners.Keys.Any(owner => owner.ActorId == input.Owner.ActorId))
                return RejectedProposal("effect-owner-actor-already-registered");
            var owner = new Owner(input.Owner, input.ExternalEnchants) { ExternalControls = input.ExternalControls.Freeze() };
            work.PutOwned(input.Owner, owner);
            work.BaseKnownStates.Add(input.Owner, Combine(owner, owner.Effects.KnownState));
            work.BaseControlStates.Add(input.Owner, ControlState(owner));
        }
        return CreateProposal(work, expectedRevision, []);
    }

    // Replaces only qualified external contributions. Runtime effect/clock
    // ledgers stay intact, including contributions to the same control channel.
    public CandidateEffectBatchProposal PrepareExternalStateUpdate(CombatEffectEntity entity,
        SceneKnownEnchantState externalEnchants, CandidateEffectControlSnapshot externalControls)
    {
        RequireNoBatchCommit();
        ArgumentNullException.ThrowIfNull(externalEnchants);
        ArgumentNullException.ThrowIfNull(externalControls);
        var work = Fork();
        var expectedRevision = revision;
        if (!work.Owners.TryGetValue(entity, out var owner)) return RejectedProposal("effect-target-incarnation-unavailable");
        try
        {
            owner = work.Write(entity);
            var before = ControlState(owner);
            owner.External = new(externalEnchants.IsComplete,
                new ReadOnlyDictionary<uint, ushort>(externalEnchants.Stacks.ToDictionary()));
            owner.ExternalControls = externalControls.Freeze();
            var after = ControlState(owner);
            foreach (var control in Enum.GetValues<CandidateEffectControl>())
            {
                var previous = before.Counts.GetValueOrDefault(control);
                var next = after.Counts.GetValueOrDefault(control);
                if (previous != next) work.ControlChanges.Add(new(entity, control, previous, next));
            }
            work.ExternalStateOwners.Add(entity);
            return CreateProposal(work, expectedRevision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    public CandidateEffectRuntimeResult RemoveIds(CombatEffectEntity target, IEnumerable<uint> ids)
    {
        RequireStandaloneWrite();
        var work = Fork();
        if (!work.Owners.TryGetValue(target, out var owner)) return new(false, false, [], "effect-target-incarnation-unavailable");
        owner = work.Write(target);
        Cleanup(work, target, owner, owner.Effects.RemoveIds(ids));
        if (InheritedChildLifetimeFailure(work) is { } childFailure) return new(false, false, [], childFailure);
        PublishWork(work);
        revision++;
        return new(true, false, work.Changes.AsReadOnly()) { ControlChanges = work.ControlChanges.AsReadOnly() };
    }

    // Dispel/explicit removal is detached like a grant. It captures the actual
    // contribution ledger; the scene validates identity and publishes marker,
    // counter and movement changes together. No caller can edit live owners.
    public CandidateEffectBatchProposal PrepareRemoval(CombatEffectEntity target, IEnumerable<uint> ids, TimeSpan? now = null)
        => PrepareRemovals([(target, ids.ToArray())], now);

    public CandidateEffectBatchProposal PrepareRemovals(IEnumerable<(CombatEffectEntity Target, uint[] Ids)> removals, TimeSpan? now = null)
    {
        RequireNoBatchCommit();
        var work = Fork();
        work.Now = now ?? lastObservedTime;
        var expectedRevision = revision;
        try
        {
            foreach (var (target, ids) in removals)
            {
                if (!work.Owners.ContainsKey(target)) return RejectedProposal("effect-target-incarnation-unavailable");
                var owner = work.Write(target);
                Cleanup(work, target, owner, owner.Effects.RemoveIds(ids));
            }
            return CreateProposal(work, expectedRevision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    private static bool SameOwner(Owner left, Owner right)
    {
        if (ReferenceEquals(left, right)) return true;
        static bool Same<K, V>(IReadOnlyDictionary<K, V> a, IReadOnlyDictionary<K, V> b) where K : notnull
            => a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var value) && EqualityComparer<V>.Default.Equals(p.Value, value));
        return left.ProfessionMask == right.ProfessionMask && left.ActorLevel == right.ActorLevel && left.Grudge == right.Grudge && Same(left.Forms, right.Forms)
            && left.Resonance == right.Resonance
            && left.DualPistol == right.DualPistol && Same(left.TransientEffectScopes, right.TransientEffectScopes)
            && Same(left.InheritedChildLifetimes, right.InheritedChildLifetimes)
            && left.DragonPuppet == right.DragonPuppet
            && left.BloodEnergy == right.BloodEnergy && left.BloodSoulConsumptionSequence == right.BloodSoulConsumptionSequence
            && left.DragonPower == right.DragonPower
            && left.DestinyPoints == right.DestinyPoints && left.DestinyGain == right.DestinyGain
            && left.DestinyPeriodTenths == right.DestinyPeriodTenths && left.NextDestinyAt == right.NextDestinyAt
            && left.DestinyBlockedUntil == right.DestinyBlockedUntil
            && left.PetModifierSequence == right.PetModifierSequence && Same(left.PetModifiers, right.PetModifiers)
            && left.PassiveMarkers.SetEquals(right.PassiveMarkers)
            && left.ScenePassiveEvents.SetEquals(right.ScenePassiveEvents)
            && Same(left.EventCooldowns, right.EventCooldowns) && Same(left.HurtCounts, right.HurtCounts)
            && Same(left.ActivityChecks, right.ActivityChecks)
            && Same(left.LimitedSkillUses, right.LimitedSkillUses) && left.SkillUseReceipts.SetEquals(right.SkillUseReceipts)
            && left.LimitedSkillVersion == right.LimitedSkillVersion
            && Same(left.TemporarySkillGrants, right.TemporarySkillGrants)
            && Same(left.TemporarySkillSwaps, right.TemporarySkillSwaps)
            && left.SkillUseReceiptOrder.SequenceEqual(right.SkillUseReceiptOrder)
            && left.Effects.Snapshot.OrderBy(e => e.InstanceId).SequenceEqual(right.Effects.Snapshot.OrderBy(e => e.InstanceId))
            && left.Clock.SameSchedule(right.Clock) && left.PersistentInstances.SetEquals(right.PersistentInstances)
            && left.PersistentRevision == right.PersistentRevision
            && left.External.IsComplete == right.External.IsComplete && Same(left.External.Stacks, right.External.Stacks)
            && left.ExternalControls.IsComplete == right.ExternalControls.IsComplete && Same(left.ExternalControls.Counts, right.ExternalControls.Counts)
            && Same(left.Contributions, right.Contributions) && Same(left.ControlContributions, right.ControlContributions)
            && left.AttributeQualification == right.AttributeQualification && left.AttributeSequence == right.AttributeSequence
            && Same(left.AttributeContributions, right.AttributeContributions) && Same(left.Generated, right.Generated)
            && Same(left.SpellGroupContributions, right.SpellGroupContributions) && Same(left.PeriodicSpells, right.PeriodicSpells)
            && Same(left.TriggeringAttacks, right.TriggeringAttacks) && Same(left.SkillOrigins, right.SkillOrigins)
            && Same(left.PassiveRoots, right.PassiveRoots) && Same(left.PassiveOrigins, right.PassiveOrigins)
            && Same(left.Shields, right.Shields) && Same(left.DeathProtections, right.DeathProtections)
            && left.DeathProtectionSequence == right.DeathProtectionSequence
            && left.HealthFloorInstances.SetEquals(right.HealthFloorInstances)
            && left.DamageTransferInstances.SetEquals(right.DamageTransferInstances)
            && left.LinearBlockInstances.SetEquals(right.LinearBlockInstances);
    }

    private Work Fork() => new(owners.ToDictionary(), owners.ToDictionary(),
        owners.ToDictionary(pair => pair.Key, pair => Combine(pair.Value, pair.Value.Effects.KnownState)))
        { Now = lastObservedTime };

    // Rebase a qualified consumption onto the current graph. Instances granted
    // after capture have another identity and must survive the durable wait.
    public CandidateEffectBatchProposal PrepareInstanceRemoval(CombatEffectEntity target, IEnumerable<Guid> instances)
    {
        RequireNoBatchCommit();
        ArgumentNullException.ThrowIfNull(instances);
        var work = Fork();
        if (!work.Owners.TryGetValue(target, out var owner)) return RejectedProposal("effect-target-incarnation-unavailable");
        try
        {
            owner = work.Write(target);
            foreach (var instance in instances.Distinct()) Cleanup(work, target, owner, owner.Effects.RemoveInstance(instance));
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    private CandidateEffectMutation ApplyRoot(Work work, CandidateCombatEffectApplication application, TimeSpan now)
    {
        var previous = work.AttackContext;
        var previousSpell = work.SpellSource;
        var previousOrigin = work.SkillOrigin;
        var previousCommandOrigin = work.CommandOrigin;
        var previousPersistent = work.PersistSelfEffect;
        var previousPassive = work.PassiveOrigin;
        var previousAreaSource = work.AreaSource;
        work.AttackContext = application.AttackContext;
        work.CommandOrigin = application.CommandOrigin;
        work.AreaSource = application.AreaSource ?? previousAreaSource;
        work.PassiveOrigin = 0;
        try { return ApplyRootCore(work, application, now); }
        finally
        {
            work.AttackContext = previous; work.SpellSource = previousSpell;
            work.SkillOrigin = previousOrigin; work.PersistSelfEffect = previousPersistent;
            work.CommandOrigin = previousCommandOrigin;
            work.PassiveOrigin = previousPassive;
            work.AreaSource = previousAreaSource;
        }
    }

    private CandidateEffectMutation ApplyRootCore(Work work, CandidateCombatEffectApplication application, TimeSpan now)
    {
        work.PersistSelfEffect = application.PersistSelfEffect || application.RestoreWithoutOnce;
        work.SpellSource = application.SpellSource;
        work.SkillOrigin = application.SkillOrigin ?? CandidateEffectSkillOrigin.From(application.SpellSource);
        var duration = application.DurationTenths;
        if (application.RootAdmission is { } admission)
        {
            if (admission.Eligibility is not { } eligibility || string.IsNullOrWhiteSpace(eligibility.Provenance)
                || string.IsNullOrWhiteSpace(admission.Provenance)) throw new Gap("spell-root-admission-owner-unavailable");
            // Keep refused roots as outcomes so the full spell vector remains
            // auditable. A native admission refusal is not an unknown graph.
            if (!eligibility.BeforeRollEligible) return new(false, false, 0, [], "spell-root-refused-before-roll");
            if (admission.ProbabilityPercent <= Draw(100)) return new(false, false, 0, [], "spell-root-probability-not-passed");
            if (!eligibility.AfterRollEligible) return new(false, false, 0, [], "spell-root-refused-after-roll");
            if (admission.DurationModifiers is { } modifiers)
            {
                try
                {
                    duration = CandidateSpellRootDuration.Resolve(new(unchecked((byte)admission.ProbabilityPercent),
                        unchecked((uint)duration), admission.Provenance), modifiers);
                }
                catch (InvalidDataException error) { throw new Gap(error.Message); }
            }
        }
        if (application.RootAdmission is not null && work.SkillOrigin is { CastOwner: null } rootOrigin)
            work.SkillOrigin = rootOrigin with { CastOwner = application.Caster };
        if (application.BirthClockOrigin is { } born && (born < TimeSpan.Zero || born > now))
            throw new Gap("finite-emitter-birth-clock-origin-unqualified");
        var mutation = Apply(work, application.EffectId, application.Caster, application.Target,
            application.Level, application.StackDelta, duration, application.BirthClockOrigin ?? now, application.RestoreWithoutOnce, application.ProgramOverride,
            application.EquippedRideQualified);
        work.Now = now;
        if (application.RootAdmission is not null && !application.RestoreWithoutOnce && mutation.Accepted && !mutation.Suppressed
            && mutation.Changes.Any(c => c.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed)
            && work.SkillOrigin is { ExclusivePartyBuff: true } origin)
            ReplacePartyBuffSources(work, application.Caster, origin);
        return mutation;
    }

    private CandidateEffectMutation Apply(Work work, uint id, CombatEffectEntity caster, CombatEffectEntity target,
        ushort level, int stackDelta, int duration, TimeSpan now, bool restoreWithoutOnce = false,
        CandidateCombatEffectProgram? programOverride = null, bool equippedRideQualified = false,
        TimeSpan? inheritedChildDeadline = null)
    {
        work.Now = now;
        if (++work.Operations > 128) throw new Gap("immediate-effect-graph-budget-exceeded");
        if (!work.Owners.TryGetValue(caster, out var source) || !work.Owners.TryGetValue(target, out var owner))
            throw new Gap("effect-participant-incarnation-unavailable");
        var lookup = programs(id);
        var program = programOverride ?? lookup.Program ?? throw new Gap(lookup.Reason ?? "effect-program-unavailable");
        if (program.LimitedSkillGrants.Count != 0 && (duration == -1 || work.PersistSelfEffect))
            throw new Gap(duration == -1 ? "limited-skill-grant-instance-lifetime-required" : "limited-skill-grant-durable-budget-unavailable");
        if (program.SwappedSkills.Count != 0 && duration == -1)
            throw new Gap("temporary-skill-replacement-instance-lifetime-required");
        if (program.Definition.EffectId != id || programOverride is not null && program.Definition.RuntimeProgram is null)
            throw new Gap("effect-event-program-identity-unqualified");
        if (CandidateEffectEventCapabilities.IsQualifiedDirectCarrier(program.Definition) && duration != -1)
            throw new Gap("effect-command-only-event-requires-direct-duration");
        var finiteOwnerModifier = program.Definition.Kind == 0
            && CandidateFiniteOwnerModifierCapabilities.IsQualified(program.Definition, programs);
        if (finiteOwnerModifier && (duration <= 0 || caster != target || restoreWithoutOnce || work.PersistSelfEffect))
            throw new Gap("effect-finite-owner-modifier-requires-transient-self-instance");
        if (program.Rides.Count != 0 && (!equippedRideQualified || caster != target || duration == -1
            || program.Rides.Count != 1 || work.PersistSelfEffect))
            throw new Gap("ride-requires-owned-equipped-transient-admission");
        // These references remain stable through recursive Once/End commands.
        // The caster is a semantic reader that can become a writer in those
        // commands; capture its detached identity before any child executes.
        source = work.Write(caster);
        owner = work.Write(target);
        var bloodGate = QualifyBloodEnergyProgram(work, program, caster, target, owner, restoreWithoutOnce);
        if (bloodGate is not null) return bloodGate;
        if (program.Forms.Any(f => f.Form == 3))
        {
            if ((owner.ProfessionMask & 1024) == 0) throw new Gap("grudge-form-profession-owner-unavailable");
            if (!restoreWithoutOnce && owner.Effects.Snapshot.Any(i => i.Definition.EffectId == id))
            {
                var removed = owner.Effects.RemoveIds([id]);
                Cleanup(work, target, owner, removed);
                return new(true, false, 0, Array.AsReadOnly(removed.ToArray()), "form-toggle-off");
            }
            if (owner.Grudge == 0) return new(true, true, 0, [], "grudge-form-empty-resource");
        }
        if (program.PeriodicHealth.Count != 0)
        {
            if (program.PeriodicHealth.Any(c => c.MinimumAttackRate != 0 || c.MaximumAttackRate != 0)
                && work.SpellSource is null)
                throw new Gap("periodic-health-attack-spell-context-unavailable");
            if (work.PersistSelfEffect && work.SpellSource is not null && program.PeriodicHealth.Any(command =>
                !command.UsesTargetMaxHp || command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0
                || command.CasterRecoveryRate is not null))
                throw new Gap("periodic-health-spell-context-persistence-unavailable");
            try { if (program.PeriodicHealth.Any(c => !c.UsesTargetMaxHp)) _ = program.PeriodicHealthBasis?.Invoke(level) ?? throw new InvalidDataException("missing-basis-owner"); }
            catch (Exception error) when (error is ArgumentException or InvalidDataException or FormatException or OverflowException)
            { throw new Gap("periodic-health-level-formula-unavailable: " + error.Message); }
        }
        var qualification = qualifyDefinition(program.Definition, caster, target);
        if (qualification is not null) throw new Gap(qualification);
        if (!restoreWithoutOnce)
            foreach (var condition in program.ActorConditions)
            {
                if (publishingScene is not SharedSceneInstance scene
                    || scene.EvaluateEffectActorCondition(target, condition,
                        work.AttackContext?.Target == target ? work.AttackContext.HpAfter : null, level) is not { } matched)
                    throw new Gap("effect-actor-condition-owner-unavailable");
                if (!matched) return new(true, true, 0, [], "effect-actor-condition-false");
            }
        var calendarResolved = (program.Definition.Flags & 0x2000400) == 0;
        // A qualified -3 child inherits an already resolved ancestor deadline;
        // ordinary2100 additions must not extend it a second time.
        duration = inheritedChildDeadline is not null ? duration
            : ResolveEffectDuration(source, caster, program.Definition, duration, restoreWithoutOnce);
        if (!calendarResolved && duration != -1 && calendarNow is not null)
        {
            duration = CandidateItemEffectDuration.ResolveCalendar(program.Definition.Flags, duration, calendarNow());
            calendarResolved = true;
        }
        var currentControls = ControlState(owner);
        var buffControl = program.Definition.Kind == 1 ? CandidateEffectControl.NoBuff : CandidateEffectControl.NoDebuff;
        if (program.Definition.Kind is 1 or 2 && currentControls.Counts.GetValueOrDefault(buffControl) > 0)
            return new(false, false, 0, [], "effect-refused-by-control-counter");
        var enabledControls = new HashSet<(int Slot, CandidateEffectControl Control)>();
        var generatedQualifications = new Dictionary<CandidateGeneratedSystemEffectCommand, CandidateGeneratedSystemEffectQualification>();
        CandidateEffectAttributeQualification? attributeQualification = null;
        bool QualifyAttributes()
        {
            if (program.AttributeOverrides.Count == 0) return true;
            attributeQualification = qualifyAttributeOverride?.Invoke(program.Definition, caster, target);
            if (attributeQualification is not { OwnsOverrideSlot: true } qualified
                || qualified.Policy != CandidateEffectAttributePolicy.LatestActiveApplication
                || string.IsNullOrWhiteSpace(qualified.Provenance)
                || qualified.BaselineOverride > 6 && qualified.BaselineOverride != ushort.MaxValue)
                throw new Gap("effect-attribute-override-qualification-unavailable");
            if (owner.AttributeQualification is { } baseline && baseline.BaselineOverride != qualified.BaselineOverride)
                throw new Gap("effect-attribute-override-baseline-changed");
            if (program.AttributeOverrides.Any(command => command.NativeCode > 6 || command.SourceSlot is < 1 or > 4))
                throw new Gap("effect-attribute-override-command-invalid");
            if (stackDelta < 0 && program.Definition.MaximumStack > 1)
                throw new Gap("effect-attribute-override-negative-stack-unavailable");
            return qualified.CanExecute;
        }
        bool QualifyControls(bool executeCounters)
        {
            foreach (var command in program.Controls)
            {
                var eligibility = qualifyControl?.Invoke(program.Definition, command, caster, target);
                if (eligibility is null || string.IsNullOrWhiteSpace(eligibility.Provenance))
                    throw new Gap("effect-control-command-qualification-unavailable");
                if (!eligibility.CanExecute) return false;
                if (eligibility.ExecuteCounter)
                {
                    if (executeCounters && !owner.ExternalControls.IsComplete) throw new Gap("effect-external-control-owner-unavailable");
                    enabledControls.Add((command.SourceSlot, command.Control));
                }
            }
            return true;
        }
        void QualifyGenerated()
        {
            foreach (var command in program.GeneratedStart)
            {
                var qualified = qualifyGenerated?.Invoke(command, caster, target);
                if (command.Kind != CandidateGeneratedSystemEffectKind.AntiStun || command.SourceSlot is < 1 or > 4
                    || qualified is null || string.IsNullOrWhiteSpace(qualified.Provenance))
                    throw new Gap("effect-generated-system-participant-qualification-unavailable");
                generatedQualifications[command] = qualified;
            }
        }
        if (restoreWithoutOnce && duration == -1) throw new Gap("direct-effect-cannot-be-restored");
        if (program.FiniteAttributeEventLifecycle && (duration <= 0
            || !CandidateEffectEventCapabilities.IsFiniteAttributeOnlyEvent(program)))
            throw new Gap("finite-attribute-event-requires-complete-finite-instance");
        if (program.ConsumeOnOutgoingCritical && (duration <= 0
            || !CandidateEffectEventCapabilities.IsCriticalConsumedAttributeStack(program)))
            throw new Gap("critical-consumed-attribute-stack-requires-complete-finite-instance");
        if (duration != -1 && program.LevelAttributeBasis is { } readBasis)
        {
            try { _ = readBasis(level); }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { throw new Gap(error.Message); }
        }
        if (duration == -1)
        {
            if (program.Shields.Count != 0) throw new Gap("times-shield-lifetime-required");
            // V15 FactoryEffectToLife 45FD30 preflights Start, but never
            // executes Start or creates an instance on the direct branch.
            // Registered exact incarnations satisfy the mapped attribute
            // commands' target-pointer CanExecute. Conditions see the live
            // staged indices, including an existing effect with the same ID.
            if (stackDelta == 0) return new(false, false, 0, [], "effect-direct-zero-stack-refused");
            if (program.Definition.EffectId is 0 or > int.MaxValue || level > short.MaxValue
                || program.Definition.SourceSha256.Length != 64 || program.Definition.RawFields.Count != 63)
                throw new ArgumentException("A current effect definition and signed level are required.");
            var targetState = PredicateState(owner, owner.Effects.KnownState);
            var casterState = caster == target ? targetState : PredicateState(source, source.Effects.KnownState);
            foreach (var condition in program.Conditions)
            {
                if (!EvaluateCondition(work, condition, target, targetState, casterState, out var satisfied))
                    throw new Gap("effect-direct-condition-state-unknown");
                if (!satisfied) return new(true, true, 0, [], "effect-direct-condition-false");
            }
            if (!QualifyControls(false)) return new(true, true, 0, [], "effect-direct-control-canexecute-false");
            if (!QualifyAttributes()) return new(true, true, 0, [], "effect-direct-attribute-canexecute-false");
            var gaps = program.DirectGaps ?? program.Gaps;
            if (gaps.Count != 0) throw new Gap($"effect{id}: {string.Join(';', gaps)}");
            if (program.PetModifiers.Count != 0) throw new Gap("direct-summon-modifier-lifetime-owner-unavailable");
            if (program.DeathProtections.Count != 0) throw new Gap("direct-death-protection-lifetime-owner-unavailable");
            if (program.DamageTransfers.Count != 0) throw new Gap("direct-damage-transfer-lifetime-owner-unavailable");
            if (program.LinearBlocks.Count != 0) throw new Gap("direct-linear-block-lifetime-owner-unavailable");
            if (program.SkillBlocks.Count != 0) throw new Gap("direct-skill-block-lifetime-owner-unavailable");
            var previousDirectProgram = work.DirectOnceProgram;
            work.DirectOnceProgram = program;
            try { ExecuteProgramOnce(work, program, caster, target, level, now, diagnosticOrigin: work.CommandOrigin); }
            finally { work.DirectOnceProgram = previousDirectProgram; }
            // Native success still returns null: it has executed commands,
            // not added/refreshed an enchant. Only child/removal transitions
            // enter the receipt; no parent ledger, clock or conflict cleanup.
            return new(true, false, 0, []);
        }
        var mutation = owner.Effects.ApplyInExecution(program.Definition, caster, level, stackDelta, duration, now, (gate, state) =>
        {
            if (!QualifyAttributes()) return CandidateEffectConditionResult.Suppressed;
            if (gate is CandidateEffectGate.RefreshCondition or CandidateEffectGate.Start or CandidateEffectGate.StartAndOnce
                or CandidateEffectGate.StartPeriodicAndOnce)
            {
                var targetState = PredicateState(owner, state);
                var casterState = caster == target ? targetState : PredicateState(source, source.Effects.KnownState);
                foreach (var condition in restoreWithoutOnce ? [] : program.Conditions)
                {
                    if (!EvaluateCondition(work, condition, target, targetState, casterState, out var satisfied))
                        return CandidateEffectConditionResult.Unknown;
                    if (!satisfied) return CandidateEffectConditionResult.Suppressed;
                }
            }
            if (gate is CandidateEffectGate.Start or CandidateEffectGate.StartAndOnce or CandidateEffectGate.StartPeriodicAndOnce)
            {
                if (!QualifyControls(true)) return CandidateEffectConditionResult.Suppressed;
                QualifyGenerated();
                if (gate == CandidateEffectGate.Start && program.Definition.MaximumStack > 1 && program.Controls.Count != 0)
                    throw new Gap("nonlinear-control-negative-stack-adaptation-unavailable");
            }
            if (program.Gaps.Count != 0) throw new Gap($"effect{id}: {string.Join(';', program.Gaps)}");
            if (gate == CandidateEffectGate.Start && program.Definition.MaximumStack > 1
                && program.Start.Any(c => !c.MultiplyStackDelta))
                throw new Gap("nonlinear-start-negative-stack-adaptation-unavailable");
            return CandidateEffectConditionResult.Satisfied;
        }, program.PreventRepeat, calendarResolved);
        if (!mutation.Accepted)
        {
            if (mutation.Reason is "effect-level-below-existing" or "effect-definition-rejects-repeat"
                or "effect-conflict-has-higher-priority-or-level") return mutation;
            throw new Gap(mutation.Reason ?? "effect-admission-unavailable");
        }
        Cleanup(work, target, owner, mutation.Changes.Where(c => c.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired));
        var registration = mutation.Changes.LastOrDefault(c => c.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed);
        if (registration is null) return mutation;
        var instance = registration.After ?? registration.Before;
        if (restoreWithoutOnce)
            foreach (var activity in program.Once.OfType<CandidateEffectActivityChildCommand>())
                RegisterActivityCheck(work, target, instance, activity, now);
        if (program.GrantedSkills.Count != 0) owner.TemporarySkillGrants[instance.InstanceId] = program.GrantedSkills;
        if (program.SceneSkillBar.Count != 0) _ = SceneSkillBar(owner);
        if (program.SwappedSkills.Count != 0)
        {
            owner.TemporarySkillSwaps[instance.InstanceId] = program.SwappedSkills;
            _ = TemporarySkillReplacements(owner); // Reject conflicting simultaneous sources before publication.
        }
        foreach (var grant in program.LimitedSkillGrants)
            owner.LimitedSkillUses[(instance.InstanceId, grant.SourceSlot)] = (grant.SkillId, grant.Uses, checked(++owner.LimitedSkillVersion));
        RegisterShields(owner, instance, program);
        RegisterDeathProtections(owner, instance, program);
        if (program.HealthFloors.Count != 0) owner.HealthFloorInstances.Add(instance.InstanceId);
        if (program.DamageTransfers.Count != 0) owner.DamageTransferInstances.Add(instance.InstanceId);
        if (program.LinearBlocks.Count != 0) owner.LinearBlockInstances.Add(instance.InstanceId);
        var periodicOnRefresh = registration.Kind == CandidateEffectChangeKind.Refreshed && mutation.AppliedStackDelta > 0;
        // A new parent is absent. Reset retains the old stack for exact-ID
        // conditions, but remains absent from type-based conditions.
        instance = owner.Effects.Detach(instance.InstanceId);
        owner.Clock.Remove(instance.InstanceId);
        // Explicit local policy for a pure one-interval percentage-HP wrapper:
        // execute its one payment/recovery at admission and retain only expiry.
        // A relationship child then shares this actual HP proposal, rather than
        // relying on which independent owner clock happens to advance first.
        var singleHealthTick = !restoreWithoutOnce && !work.PersistSelfEffect && program.Definition.Kind == 1 && duration > 0
            && program.Definition.CandidatePeriodTenths >= duration
            && program.PeriodicHealth.Count > 0 && program.PeriodicHealth.All(command => command.UsesTargetMaxHp)
            && program.PeriodicCommands.Count == 0 && program.BasicAttributes.Count == 0 && program.Controls.Count == 0
            && program.Start.Count == 0 && program.End.Count == 0 && program.Forms.Count == 0 && program.PetModifiers.Count == 0
            && program.Shields.Count == 0 && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.Once.All(command => command is CandidateEffectTargetChildCommand { TargetMode: 7 });
        if (singleHealthTick && !restoreWithoutOnce)
        {
            owner.PeriodicSpells[instance.InstanceId] = work.SpellSource;
            EmitPeriodicHealth(work, owner, target, instance, program);
        }
        if (registration.Kind == CandidateEffectChangeKind.Refreshed)
            owner.ResetConditionInstances.Add(instance.InstanceId, registration.Before);
        try
        {
            if (mutation.AppliedStackDelta >= 0 && !restoreWithoutOnce)
            {
                ExecuteProgramOnce(work, program, caster, target, instance.Level, now, instance, work.CommandOrigin);
                // Set this before attaching/scheduling the new admission. A
                // periodic dispatch only reads it, preserving the exact live
                // instance reference and clock generation during final cleanup.
                instance = CandidateShortOwnerResourceCapabilities.RecordOnceAttempts(instance, program);
            }
        }
        finally { owner.ResetConditionInstances.Remove(instance.InstanceId); }
        foreach (var command in program.Forms)
        {
            if (owner.ProfessionMask == 0) throw new Gap("effect-form-character-owner-unavailable");
            if ((command.Form != 3 || owner.Grudge != 0) && (command.Form != 8 || owner.BloodEnergy != 0))
                owner.Forms[(instance.InstanceId, command.SourceSlot)] = command.Form;
        }
        foreach (var command in program.PetModifiers)
            owner.PetModifiers[(instance.InstanceId, command.SourceSlot)] = (command, checked(++owner.PetModifierSequence));
        if (program.Forms.Any(f => f.Form == 3) && owner.Grudge == 0)
        {
            Cleanup(work, target, owner, [new(CandidateEffectChangeKind.Removed, instance, null)]);
            return new(true, false, 0, mutation.Changes, "grudge-exhausted-before-registration");
        }
        if (program.Forms.Any(f => f.Form == 8) && owner.BloodEnergy == 0)
        {
            Cleanup(work, target, owner, [new(CandidateEffectChangeKind.Removed, instance, null)]);
            return new(true, false, 0, mutation.Changes, "blood-energy-exhausted-before-registration");
        }
        if (mutation.AppliedStackDelta != 0)
        {
            foreach (var command in program.Start)
            {
                var amount = command.MultiplyStackDelta ? (long)command.Value * mutation.AppliedStackDelta : command.Value;
                var key = (instance.InstanceId, command.SourceSlot, command.Field, command.Element);
                owner.Contributions[key] = checked(owner.Contributions.GetValueOrDefault(key) + amount);
            }
            CompileElements(owner);
            try
            {
                foreach (var command in program.SpellGroups)
                {
                    var key = (instance.InstanceId, command.SourceSlot, command.Group);
                    owner.SpellGroupContributions[key] = checked(owner.SpellGroupContributions.GetValueOrDefault(key)
                        + checked(command.PercentagePoints * mutation.AppliedStackDelta));
                }
            }
            catch (OverflowException) { throw new Gap("spell-group-contribution-domain-unavailable"); }
        }
        if (work.AttackContext is { } triggeringAttack) owner.TriggeringAttacks[instance.InstanceId] = triggeringAttack;
        else owner.TriggeringAttacks.Remove(instance.InstanceId);
        if (program.PeriodicHealth.Count != 0 || program.PeriodicCommands.Count != 0)
        {
            owner.PeriodicSpells[instance.InstanceId] = work.SpellSource;
            if (periodicOnRefresh && !singleHealthTick && !restoreWithoutOnce) EmitPeriodic(work, owner, target, instance, program, now);
        }
        if (mutation.AppliedStackDelta > 0)
            foreach (var command in program.Controls)
            {
                if (enabledControls.Contains((command.SourceSlot, command.Control)))
                {
                    var before = ControlState(owner).Counts.GetValueOrDefault(command.Control);
                    var key = (instance.InstanceId, command.SourceSlot, command.Control);
                    owner.ControlContributions[key] = checked(owner.ControlContributions.GetValueOrDefault(key) + 1);
                    var after = ControlState(owner).Counts.GetValueOrDefault(command.Control);
                    work.ControlChanges.Add(new(target, command.Control, before, after));
                }
                // Decoder order: Move, Attack, Magic, generated child, NoDodge
                // no-op, then Buff/Debuff/Item. A later NoBuff must not prevent
                // the child retroactively. NextID ignores a known child refusal.
                if (!restoreWithoutOnce && command.Control == CandidateEffectControl.NoMagic)
                    foreach (var generated in program.GeneratedStart.Where(g => g.SourceSlot == command.SourceSlot))
                    {
                        _ = Draw(100); // Native probability100 still consumes its roll.
                        var qualified = generatedQualifications[generated];
                        if (qualified.CanExecute && ControlState(owner).Counts.GetValueOrDefault(CandidateEffectControl.NoBuff) == 0)
                            owner.Generated[generated.Kind] = new(generated.Kind, caster, instance.Level, now,
                                now + TimeSpan.FromMilliseconds(CandidateGeneratedSystemEffectInstance.AntiStunDurationTenths * 100L),
                                CandidateGeneratedSystemEffectInstance.AntiStunCommandValue);
                    }
            }
        if (!instance.Definition.MultipleSources && owner.Effects.Snapshot.Any(e => e.Definition.EffectId == id
            && e.Definition.IsEventProjection == instance.Definition.IsEventProjection))
            throw new Gap("child-registered-detached-parent-identity-needs-mapping");
        if (program.AttributeOverrides.Count != 0)
        {
            owner.AttributeQualification ??= attributeQualification ?? throw new Gap("effect-attribute-override-qualification-unavailable");
            foreach (var command in program.AttributeOverrides)
                owner.AttributeContributions[(instance.InstanceId, command.SourceSlot)] = (command.NativeCode, checked(++owner.AttributeSequence));
        }
        owner.Effects.Attach(instance);
        if (work.PassiveOrigin != 0) owner.PassiveOrigins[instance.InstanceId] = work.PassiveOrigin;
        else owner.PassiveOrigins.Remove(instance.InstanceId);
        if (work.SkillOrigin is { } skillOrigin)
            owner.SkillOrigins[instance.InstanceId] = skillOrigin;
        else owner.SkillOrigins.Remove(instance.InstanceId);
        if (work.PersistSelfEffect)
        {
            if (caster != target) throw new Gap("persistent-self-effect-participants-changed");
            owner.PersistentInstances.Add(instance.InstanceId);
        }
        var period = program.Definition.CandidatePeriodTenths;
        if (period != -1 && period <= 0) throw new Gap("effect-period-domain-unavailable");
        owner.Clock.Set(instance.InstanceId, duration, singleHealthTick ? -1 : period, now, inheritedChildDeadline);
        owner.Effects.SetDeadline(instance.InstanceId, owner.Clock.Deadline(instance.InstanceId));
        work.Changes.Add(new(target, registration));
        if (!restoreWithoutOnce) NotifyBuffAdded(work, target, instance, now);
        // Local post-hit adapter: a newly installed event2144 must see the
        // critical that produced it. Existing instances already ran through
        // PrepareAttackMacros; refresh must not roll a second critical proc.
        if (!restoreWithoutOnce && registration.Kind == CandidateEffectChangeKind.Added
            && program.Definition.IsEventProjection && work.AttackContext is { } eventAttack
            && owner.Effects.Snapshot.Any(active => active.InstanceId == instance.InstanceId))
            foreach (var macro in program.BasicAttributes.Where(m => m.Kind == 2144))
                ExecuteCriticalAttackBuff(work, eventAttack, macro, instance.Level, now);
        return mutation;
    }

    private void ExecuteOnce(Work work, CandidateEffectOnceCommand command, CombatEffectEntity caster,
        CombatEffectEntity target, ushort level, TimeSpan now, CandidateCombatEffectInstance? parent = null,
        CandidateLinkedCommandOrigin? diagnosticOrigin = null)
    {
        switch (command)
        {
            case CandidateEffectSayCommand:
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectResonanceSequenceCommand resonance:
                if (publishingScene is not SharedSceneInstance resonanceScene || level == 0
                    || !work.Owners.TryGetValue(caster, out var resonanceOwner) || (resonanceOwner.ProfessionMask & 32768) == 0)
                    throw new Gap("generated-resonance-scene-or-reference-owner-unavailable");
                var resonanceFrame = resonanceScene.PreviewCombatAttributes(caster, AttributeSources(resonanceOwner));
                var resonanceKnown = PredicateState(resonanceOwner, resonanceOwner.Effects.KnownState);
                if (resonance.QualifySource(resonanceKnown, resonanceFrame) is null)
                    throw new Gap("generated-resonance-source-modifiers-unqualified");
                ApplyGeneratedResonanceSequence(work, caster, resonance.Definition);
                work.ExecutedSpells.Add(new(resonance.Definition.SourceSkillId, resonance.SourceSlot, caster, caster,
                    parent?.InstanceId, parent?.Definition.EffectId));
                break;
            case CandidateEffectBloodEnergyCommand blood:
                ChangeBloodEnergy(work, caster, blood);
                break;
            case CandidateEffectDestinyGainCommand destiny:
                GainDestinyOnce(work, caster, target, destiny, parent, now);
                break;
            case CandidateEffectCooldownResetCommand { RequiredProfessionMask: not 0 } professionReset:
                if (caster != target || !work.Owners.TryGetValue(target, out var resetOwner)
                    || (resetOwner.ProfessionMask & professionReset.RequiredProfessionMask) == 0)
                    throw new Gap("profession-cooldown-reset-self-owner-unavailable");
                if (professionReset.ClearDestinyReleaseGate)
                {
                    if (professionReset.RequiredProfessionMask != StarballClassMask)
                        throw new Gap("destiny-release-reset-profession-unqualified");
                    work.Write(target).DestinyBlockedUntil = now;
                }
                // The same proposal carries the runtime gate change and the
                // existing scene cooldown reset/publication primitive.
                work.WorldActions.Add(CooldownResetWorldAction(work, professionReset, caster, target, parent, diagnosticOrigin));
                break;
            case CandidateEffectCooldownResetCommand reset:
                if (publishingScene is null) throw new Gap("world-effect-scene-owner-unavailable");
                work.WorldActions.Add(CooldownResetWorldAction(work, reset, caster, target, parent, diagnosticOrigin));
                break;
            case CandidateEffectBloodSoulCommand soul:
                ConsumeBloodSouls(work, caster, soul, now);
                break;
            case CandidateEffectMultiStrokeCommand multi:
                ExecuteMultiStroke(work, multi, caster, target, parent);
                break;
            case CandidateEffectSummonCommand { FixedEmitterProfile: not null } fixedEmitter:
                if (publishingScene is null || parent is null || fixedEmitter.LifetimeTenths <= 0
                    || fixedEmitter.SourceEffectId != parent.Definition.EffectId || work.Owners[caster].ProfessionMask == 0)
                    throw new Gap("fixed-emitter-formal-player-source-unavailable");
                work.WorldActions.Add(new(caster, target, fixedEmitter with { OwnerRuntime = this,
                    OwnedOwner = caster, LifetimeOwner = target, SourceInstanceId = parent.InstanceId }));
                break;
            case CandidateEffectRetireEmitterCommand retire:
                ExecuteEmitterRetirement(work, retire, caster, target, parent);
                break;
            case CandidateEffectSummonCommand { IsOwned: true } summon:
                if (!summon.IndependentLifetime && parent is null || summon.ResolveOwnedDefinition is null || publishingScene is null)
                    throw new Gap("owned-summon-parent-or-scene-owner-unavailable");
                // 2078 literal1 selects the current character level, independently
                // of the inherited effect/registered spell reference level.
                var summonOwner = summon.OwnedAtTarget ? target : caster;
                var basisLevel = summon.UseCharacterLevel ? work.Owners[summonOwner].ActorLevel : level;
                if (basisLevel == 0) throw new Gap("owned-summon-selected-level-unavailable");
                var summonLevel = checked((ushort)(basisLevel + summon.LevelOffset));
                var original = summon.ResolveOwnedDefinition(summonLevel, 0);
                var summonState = work.Write(summonOwner);
                var originalTemplate = checked((ushort)original.ClientId);
                if (summon.RequiredDistinctSelections > 0 && summonState.PetModifiers.Values
                    .Where(v => originalTemplate >= v.Command.FirstTemplate && originalTemplate <= v.Command.LastTemplate)
                    .Select(v => v.Command.Replacement).Distinct().Count() != summon.RequiredDistinctSelections)
                    throw new Gap($"owned-summon-selection-incomplete/group{summon.TemplateGroup}/required{summon.RequiredDistinctSelections}");
                var modified = ConsumeSummonTemplate(summonState, originalTemplate);
                var petDefinition = modified == original.ClientId ? original : summon.ResolveOwnedDefinition(summonLevel, modified);
                if ((summon.OwnedType is not (>= 11 and <= 14) || summon.RequiredDistinctSelections > 0)
                    && publishingScene is SharedSceneInstance summonScene)
                    foreach (var old in summonScene.ReadOwnedSummonSources(summonOwner, summon.OwnedType,
                        summon.RequiredDistinctSelections > 0 ? summon.TemplateGroup : null))
                    {
                        if (old.Instance == parent?.InstanceId) continue;
                        if (old.Runtime != this || !work.Owners.TryGetValue(old.Owner, out var oldOwner))
                            throw new Gap("owned-summon-replacement-source-runtime-unavailable");
                        oldOwner = work.Write(old.Owner);
                        Cleanup(work, old.Owner, oldOwner, oldOwner.Effects.RemoveInstance(old.Instance));
                    }
                var lifetime = parent?.ExpiresAt is not { } summonExpiresAt || summonExpiresAt == TimeSpan.MaxValue ? 0
                    : checked((int)Math.Max(1, Math.Ceiling((summonExpiresAt - now).TotalMilliseconds / 100)));
                var publishedSummon = summon with
                {
                    Definition = petDefinition, LifetimeTenths = summon.IndependentLifetime ? summon.LifetimeTenths : lifetime,
                    OwnerRuntime = this, OwnedOwner = summonOwner, LifetimeOwner = target,
                    SourceInstanceId = summon.IndependentLifetime ? null : parent!.InstanceId
                };
                publishedSummon = publishedSummon with
                { BirthSource = IssueOwnedSummonBirthSource(work, summon, publishedSummon, caster, target, parent, now) };
                work.WorldActions.Add(new(caster, target, publishedSummon));
                break;
            case CandidateEffectGeneratedBiologySpellCommand generatedBiology:
                ExecuteGeneratedBiologySpell(work, generatedBiology, caster, level, now, parent);
                break;
            case CandidateEffectTriggeredSpellCommand spellCommand:
                if (publishingScene is not SharedSceneInstance spellScene || level == 0)
                    throw new Gap("triggered-spell-scene-or-reference-unavailable");
                try
                {
                    var spell = spellCommand.Resolve(level);
                    if (spell.AdditionalRootEffects is { } additionalSelf)
                    {
                        if (spellCommand.AdditionalSelfRoot != additionalSelf || additionalSelf.ProbabilityPercent != 100)
                            throw new Gap("triggered-spell-additional-self-root-proof-mismatch");
                        // Explicit local caster phase, before capturing the
                        // source frame or executing this triggered spell's HP.
                        // Its complete instance expires in the ordinary clock.
                        var rider = ApplyRoot(work, new(additionalSelf.EffectId, caster, caster, level, 1,
                            additionalSelf.DurationTenths) { SpellSource = spell }, now);
                        if (!rider.Accepted && !IsExpectedTriggeredRootRefusal(rider))
                            throw new Gap(rider.Reason ?? "triggered-spell-additional-self-root-refused");
                    }
                    var sourceState = work.Write(caster);
                    var snapshot = spellScene.PreviewCombatAttributes(caster, AttributeSources(sourceState));
                    var predicateState = PredicateState(sourceState, sourceState.Effects.KnownState);
                    var qualification = spellCommand.QualifySource(predicateState, snapshot)
                        ?? throw new Gap($"triggered-spell-source-modifiers-unqualified/skill{spell.SkillId}: "
                            + (spellCommand.SourceQualificationDiagnostic?.Invoke(predicateState, snapshot) ?? "source-qualification-rejected"));
                    work.ExecutedSpells.Add(new(spell.SkillId, spellCommand.SourceSlot, caster, target,
                        parent?.InstanceId, parent?.Definition.EffectId)
                        { DirectParentEffect = parent is null ? work.DirectOnceProgram?.Definition.EffectId : null,
                            AreaSource = work.AreaSource });
                    if (spell.GroundField is not null)
                    {
                        if (sourceState.ProfessionMask == 0 || snapshot is null)
                            throw new Gap("triggered-ground-field-player-owner-unavailable");
                        var selected = spell with { RegisteredFormulaSelection = new(spell.SkillId, level, spell.Kind,
                            checked((short)level), level, qualification.Formula) };
                        work.WorldActions.Add(new(caster, target, new CandidateEffectGroundFieldCommand(spellCommand.SourceSlot,
                            selected, this, snapshot, spellCommand.QualifySource) { TriggeringAttack = work.AttackContext }));
                        break;
                    }
                    if (spell.PairedChargeEffects is { } pair)
                    {
                        if ((sourceState.ProfessionMask & spell.WeaponMask) == 0)
                            throw new Gap("triggered-paired-charge-profession-owner-unavailable");
                        ApplyPairedCharge(work, caster, pair, now);
                        break;
                    }
                    if (spell.TargetMode == 0 && spell.AreaShapeMode == 0 && spell.AreaShapeExtent > 0
                        && sourceState.ProfessionMask != 0)
                    {
                        foreach (var recipient in spellScene.ReadTriggeredAreaTargets(caster, spell.AreaShapeExtent))
                        {
                            if (!work.Owners.ContainsKey(recipient)) throw new Gap("triggered-area-recipient-owner-unavailable");
                            var areaAttack = ExecuteTriggeredPlayerAttack(work, spellScene, spell, caster, recipient,
                                spellCommand.SourceSlot, snapshot ?? throw new Gap("triggered-area-source-frame-unavailable"));
                            var areaRoots = CandidatePlayerSpellEffectRoots.Create(spell, caster, recipient, level, qualification.Duration,
                                spell.EffectIds.ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(
                                    areaAttack.HpAfter > 0 && areaAttack.Outcome != CandidateOrdinaryMeleeOutcome.Miss, true,
                                    "Current1999 centered child and exact staged recipient")), areaAttack);
                            var areaPreviousSpell = work.SpellSource;
                            var areaPreviousOrigin = work.SkillOrigin;
                            var areaPreviousPersistent = work.PersistSelfEffect;
                            try
                            {
                                foreach (var root in areaRoots)
                                {
                                    var mutation = ApplyRoot(work, root, now);
                                    if (!mutation.Accepted && !IsExpectedTriggeredRootRefusal(mutation)
                                        && !(mutation.Reason == "spell-root-refused-before-roll"
                                            && (areaAttack.HpAfter == 0 || areaAttack.Outcome == CandidateOrdinaryMeleeOutcome.Miss)))
                                        throw new Gap(mutation.Reason ?? "triggered-area-spell-root-refused");
                                }
                            }
                            finally { work.SpellSource = areaPreviousSpell; work.SkillOrigin = areaPreviousOrigin;
                                work.PersistSelfEffect = areaPreviousPersistent; }
                        }
                        break;
                    }
                    var spellTarget = spell.TargetMode == 1 ? caster : target;
                    CandidateEffectAttackContext? linkedAttack = null;
                    var hasDamage = spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0;
                    if (hasDamage && spell.TargetMode == 4 && sourceState.ProfessionMask != 0)
                        linkedAttack = ExecuteTriggeredPlayerAttack(work, spellScene, spell, caster, spellTarget,
                            spellCommand.SourceSlot, snapshot ?? throw new Gap("triggered-player-source-frame-unavailable"));
                    else if (hasDamage)
                        work.WorldActions.Add(new(caster, spellTarget, new CandidateEffectDamageOnceCommand(spellCommand.SourceSlot,
                            spell.SkillId, spell.Damage.AttackOffset, spell.Damage.Damage, spell.Damage.InaccuracyRate,
                            spell.Damage.Attribute, true, CandidateDamageOnceControl.CurrentControl0,
                            reference => spellCommand.Resolve(reference).Damage.OnceDamage)
                            { EffectLevel = level }));
                    var roots = CandidatePlayerSpellEffectRoots.Create(spell, caster, spellTarget, level, qualification.Duration,
                        spell.EffectIds.ToDictionary(id => id, _ => new CandidateSpellRootEffectEligibility(
                            linkedAttack is null || linkedAttack.HpAfter > 0 && linkedAttack.Outcome != CandidateOrdinaryMeleeOutcome.Miss, true,
                            "Current1999 explicitly linked spell; exact live self/target and staged damage; inherited effect reference")), linkedAttack);
                    var previousSpell = work.SpellSource;
                    var previousOrigin = work.SkillOrigin;
                    var previousPersistent = work.PersistSelfEffect;
                    try
                    {
                        if (linkedAttack is { HpAfter: > 0, CanReceiveDamage: true, Outcome: not CandidateOrdinaryMeleeOutcome.Miss })
                        {
                            var hits = sourceState.Effects.Snapshot.SelectMany(instance => ProgramOf(instance)?.SpellHits ?? [])
                                .Concat(snapshot!.Skills.HitEffects).Where(hit => hit.SpellGroup == spell.SpellGroup).ToArray();
                            foreach (var hit in hits)
                            {
                                var applied = ApplyRoot(work, new(hit.EffectId, caster, spellTarget, level, 1, hit.DurationTenths)
                                    { SpellSource = spell, AttackContext = linkedAttack }, now);
                                if (!applied.Accepted && !applied.Suppressed) throw new Gap(applied.Reason ?? "triggered-spell-hit-effect-refused");
                            }
                        }
                        foreach (var root in roots)
                        {
                            var mutation = ApplyRoot(work, root, now);
                            if (!mutation.Accepted && !IsExpectedTriggeredRootRefusal(mutation)
                                && !(mutation.Reason == "spell-root-refused-before-roll"
                                    && linkedAttack is { HpAfter: 0 } or { Outcome: CandidateOrdinaryMeleeOutcome.Miss }))
                                throw new Gap(mutation.Reason ?? "triggered-spell-root-refused");
                        }
                        if (spellCommand.LinkedEffectSpell is { } linkedEffect)
                            ExecuteOnce(work, linkedEffect, caster, spellTarget, level, now, parent);
                    }
                    finally { work.SpellSource = previousSpell; work.SkillOrigin = previousOrigin; work.PersistSelfEffect = previousPersistent; }
                }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { throw new Gap(error.Message); }
                break;
            case CandidateEffectTauntCommand taunt:
                if (publishingScene is null || parent is null)
                    throw new Gap("taunt-scene-or-effect-lifetime-owner-unavailable");
                work.WorldActions.Add(new(caster, target, taunt with { Runtime = this, SourceInstance = parent.InstanceId }));
                break;
            case CandidateEffectCharmCommand charm:
                if (publishingScene is null || parent is null)
                    throw new Gap("charm-scene-or-effect-lifetime-owner-unavailable");
                work.WorldActions.Add(new(caster, target, charm with { Runtime = this, SourceInstance = parent.InstanceId }));
                break;
            case CandidateEffectThreatCommand:
                if (publishingScene is null) throw new Gap("threat-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectActorPresentationCommand:
                if (publishingScene is null) throw new Gap("actor-presentation-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectPetAttributesCommand:
                if (publishingScene is null) throw new Gap("owned-summon-attribute-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectDispelCommand dispel:
                var dispelOwner = work.Write(target);
                if (!dispelOwner.External.IsComplete || dispelOwner.External.Stacks.Count != 0)
                    throw new Gap("dispel-external-instance-owner-unavailable");
                if (Draw(100) > dispel.Probability) break;
                var candidates = dispelOwner.Effects.Snapshot.Where(i => i.Definition.Kind == dispel.EffectKind
                    && (i.Definition.Flags & 0x20) == 0
                    && (dispel.FirstType == 0 || i.Definition.ConflictGroup >= dispel.FirstType)
                    && (dispel.LastType == 0 || i.Definition.ConflictGroup <= dispel.LastType)).ToList();
                for (int n = 0; n < dispel.Count && candidates.Count != 0; n++)
                {
                    var pick = Draw(candidates.Count); var removed = candidates[pick]; candidates.RemoveAt(pick);
                    Cleanup(work, target, dispelOwner, dispelOwner.Effects.RemoveInstance(removed.InstanceId));
                }
                break;
            case CandidateEffectGrudgeCommand grudge:
                var grudgeOwner = work.Write(caster);
                if ((grudgeOwner.ProfessionMask & 1024) == 0) throw new Gap("effect-grudge-profession-owner-unavailable");
                if (grudge.SkipPositiveInBurst && grudge.Delta > 0 && HasForm(grudgeOwner, 3)) break;
                grudgeOwner.Grudge = (int)Math.Clamp((long)grudgeOwner.Grudge + grudge.Delta, 0, 100);
                if (grudgeOwner.Grudge == 0 && grudge.FirstType != 0)
                    foreach (var expired in grudgeOwner.Effects.Snapshot.Where(i =>
                        i.Definition.ConflictGroup >= grudge.FirstType && i.Definition.ConflictGroup <= grudge.LastType).ToArray())
                        Cleanup(work, caster, grudgeOwner, grudgeOwner.Effects.RemoveInstance(expired.InstanceId));
                break;
            case CandidateEffectSiphonCommand siphon:
                if (publishingScene is null || work.AttackContext is not { } siphonAttack
                    || siphonAttack.Caster != caster || siphonAttack.Target != target)
                    throw new Gap("siphon-hit-context-owner-unavailable");
                if (!siphonAttack.CanReceiveDamage || siphonAttack.Outcome == CandidateOrdinaryMeleeOutcome.Miss
                    || siphonAttack.ResolvedDamage <= 0 || siphonAttack.HpAfter == 0) break;
                if (siphonAttack.ActualDamage is not { } actualSiphonDamage || actualSiphonDamage < 0)
                    throw new Gap("siphon-actual-hit-damage-unavailable");
                var siphonRate = siphon.MinimumRate + Draw(siphon.MaximumRate - siphon.MinimumRate + 1);
                var siphonBudget = checked((int)((long)actualSiphonDamage * siphonRate / 100));
                work.WorldActions.Add(new(caster, target, new CandidateEffectPeriodicHealthAction(siphon.SourceSlot,
                    siphon.EffectId, 0, 0, 0, 1, work.SpellSource)
                    { SiphonBudget = siphonBudget, SiphonTargetHpCeiling = siphonAttack.HpAfter,
                        SiphonHit = siphonAttack with { SpellSource = siphonAttack.SpellSource ?? work.SpellSource } }));
                break;
            case CandidateEffectDamageOnceCommand damage:
                CandidateDamageOnceCapabilities.Validate(damage);
                if (publishingScene is null) throw new Gap("damage-once-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, damage with { EffectLevel = level }));
                break;
            case CandidateEffectHurtCountCommand hurtCount:
                if (parent is null) throw new Gap("hurt-count-lifetime-owner-unavailable");
                work.Write(target).HurtCounts.TryAdd((parent.InstanceId, hurtCount.SourceSlot), (hurtCount, 0));
                break;
            case CandidateEffectActivityChildCommand activity:
                RegisterActivityCheck(work, target, parent, activity, now);
                break;
            case CandidateEffectFormulaHealthCommand formulaHealth:
                if (publishingScene is null) throw new Gap("formula-health-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, new CandidateEffectPeriodicHealthAction(formulaHealth.SourceSlot,
                    formulaHealth.EffectId, formulaHealth.FormulaBasis(level), formulaHealth.MinimumRate,
                    formulaHealth.MaximumRate, parent?.Stack ?? 1, work.SpellSource)
                    { EffectKind = formulaHealth.EffectKind, MinimumAttackRate = formulaHealth.MinimumAttackRate,
                        MaximumAttackRate = formulaHealth.MaximumAttackRate }));
                break;
            case CandidateEffectPeriodicHealthAction health:
                if (publishingScene is null) throw new Gap("health-once-scene-owner-unavailable");
                if (health.UsesTargetMaxHp && publishingScene is SharedSceneInstance healthScene)
                {
                    var maximum = healthScene.PreviewCombatAttributes(target, AttributeSources(work.Owners[target]))?.Core?.MaxHp;
                    if (maximum is null or 0) throw new Gap("health-once-staged-max-hp-owner-unavailable");
                    health = health with { TargetMaxHpAtExecution = maximum };
                }
                work.WorldActions.Add(new(caster, target, (health.FixedHealthAmount is not null || health.FixedDamageAmount is not null) && parent is not null
                    ? health with { Stack = parent.Stack } : health));
                break;
            case CandidateEffectFloatCommand victimFloat:
                if (publishingScene is null) throw new Gap("victim-float-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, victimFloat with { Runtime = this, SourceInstance = parent?.InstanceId }));
                break;
            case CandidateEffectTraceFloatCommand traceFloat:
                if (publishingScene is null || caster != target) throw new Gap("active-life-float-trace-self-owner-unavailable");
                work.WorldActions.Add(new(caster, target, traceFloat with { Runtime = this, SourceInstance = parent?.InstanceId }));
                break;
            case CandidateEffectActiveFloatCommand activeFloat:
                if (publishingScene is null) throw new Gap("active-float-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, activeFloat with { Runtime = this, SourceInstance = parent?.InstanceId }));
                break;
            case CandidateEffectFloatDownCommand:
                if (publishingScene is null) throw new Gap("active-float-down-scene-owner-unavailable");
                var flightOwner = work.Write(target);
                foreach (var flightEffect in flightOwner.Effects.Snapshot.Where(i =>
                    CandidateActiveAirMotion.IsFlightEffect(i.Definition)).ToArray())
                    Cleanup(work, target, flightOwner, flightOwner.Effects.RemoveInstance(flightEffect.InstanceId));
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectDisplacementCommand or CandidateEffectSceneEventCommand
                or CandidateEffectScreenMessageCommand or CandidateEffectSummonCommand
                or CandidateEffectHolySwordChargeCommand or CandidateEffectShurikenEnergyCommand or CandidateEffectCooldownShiftCommand
                or CandidateEffectForcedSkillCommand or CandidateEffectSpellPresentationCommand or CandidateEffectPetAttackCommand:
                if (publishingScene is null) throw new Gap("world-effect-scene-owner-unavailable");
                work.WorldActions.Add(new(caster, target, command));
                break;
            case CandidateEffectRemoveCommand remove:
                var removeTarget = remove.AtCaster ? caster : target;
                var owner = work.Write(removeTarget);
                Cleanup(work, removeTarget, owner, owner.Effects.RemoveIds(remove.EffectIds));
                break;
            case CandidateEffectChildCommand child:
                var index = child.RandomChoice ? Draw(child.ChildIds.Count) : 0;
                if (!child.RandomChoice && Draw(100) >= child.Probability) return;
                var childCaster = child.SwapParticipants ? target : caster;
                var childTarget = child.AtCaster ? caster : child.SwapParticipants ? caster : target;
                // AF4D25/AF4A15 copy the inherited level only when p5 is
                // zero; otherwise EDX stays literal0. B522C9/B52489 then
                // preserve that level into CEnchant WORD+84.
                var childLevel = child.ForceZeroLevel ? (ushort)0 : level;
                // An uncompiled optional NextID child has no executable
                // commands. Keep its precise gap, without randomly cancelling
                // the already qualified parent damage/debuff. Direct roots
                // and runtime transaction failures retain their strict gates.
                var lookup = programs(child.ChildIds[index]);
                var childGaps = child.DurationTenths == -1
                    ? lookup.Program?.DirectGaps ?? lookup.Program?.Gaps : lookup.Program?.Gaps;
                if (lookup.Program is null || childGaps is { Count: > 0 })
                {
                    work.DeferredChildDiagnostics.Add($"slot{child.SourceSlot}: child{child.ChildIds[index]}: "
                        + (lookup.Reason ?? string.Join(';', childGaps ?? [])));
                    break;
                }
                // A pure pet relationship relay returning to this exact
                // admitted cast owner carries that owner as its source. A
                // party recipient's1081 swap must not overwrite the relay's
                // later periodic pet selection, healing source or leave gate.
                // Without a qualified original root retain the existing path.
                if (child.SwapParticipants && work.SkillOrigin?.CastOwner is { } castOwner
                    && childTarget == castOwner && IsOwnedSummonRelationshipRelay(lookup.Program))
                    childCaster = castOwner;
                // The native NextID executor does not propagate an ordinary
                // child admission refusal as a failure of its parent command.
                ApplyChild(work, child.ChildIds[index], childCaster, childTarget, childLevel,
                    child.DurationTenths, now, child.SaveSelfEffect, parent);
                break;
            case CandidateEffectChildByTypeCommand byType:
                var conditionOwner = work.Write(caster);
                // Imported states have no instance/level/removal ownership.
                // Refuse a matching or unclassifiable external state instead
                // of undercounting layers or pretending to consume it.
                if (!conditionOwner.External.IsComplete || conditionOwner.External.Stacks.Any(pair => pair.Value != 0
                    && (conditionOwner.External.Program(pair.Key, programs) is not { } externalProgram
                        || externalProgram.Definition.ConflictGroup == byType.ConflictGroup)))
                    throw new Gap("effect-by-type-external-instance-owner-unavailable");
                var matches = conditionOwner.Effects.Snapshot.Where(instance =>
                    instance.Definition.ConflictGroup == byType.ConflictGroup && instance.Stack > 0).ToArray();
                var passiveMatches = conditionOwner.PassiveMarkers.Where(id =>
                    programs(id).Program?.Definition.ConflictGroup == byType.ConflictGroup).ToArray();
                if (matches.Length + passiveMatches.Length > 1)
                    throw new Gap("effect-by-type-multiple-instance-order-unqualified");
                if (byType.ConsumeGroup && passiveMatches.Length != 0)
                    throw new Gap("effect-by-type-passive-source-cannot-be-consumed");
                // Permanent class/expert predicates live in the source ledger,
                // not a duplicate timed Buff. They supply one owned layer for
                // non-consuming type selectors, e.g. the main-weapon type gate.
                var typeLayers = matches.FirstOrDefault()?.Stack ?? (passiveMatches.Length == 1 ? 1 : 0);
                // AF3D1D selects the first nonnull type match, draws once,
                // then expands its layers; it returns after that instance.
                if (typeLayers > 0 && Draw(100) < byType.Probability)
                    for (int layer = 0; layer < typeLayers; layer++)
                        ApplyChild(work, byType.ChildId, caster, byType.AtCaster ? caster : target,
                            level, byType.DurationTenths, now, false, parent);
                // V15 consumes the type group even when every chance roll
                // fails, through the same removal/rollback owner.
                if (byType.ConsumeGroup && matches.Length != 0)
                    foreach (var removed in conditionOwner.Effects.Snapshot.Where(candidate =>
                        candidate.Definition.ConflictGroup == byType.ConflictGroup).ToArray())
                        Cleanup(work, caster, conditionOwner, conditionOwner.Effects.RemoveInstance(removed.InstanceId));
                break;
            case CandidateEffectTargetChildCommand targetedChild:
                if (targetedChild.TargetAnchor is not null)
                { ExecuteAnchoredTargetChild(work, targetedChild, caster, target, level, now, parent); break; }
                var selectedChildDuration = targetedChild.DurationTenths;
                if (targetedChild.InheritFiniteParentLifetime)
                {
                    if (parent?.ExpiresAt is not { } expires || expires == TimeSpan.MaxValue || expires <= now)
                        throw new Gap("finite-parent-target-child-lifetime-unavailable");
                    var remaining = Math.Ceiling((expires - now).TotalMilliseconds / 100);
                    if (remaining is < 1 or > int.MaxValue)
                        throw new Gap("finite-parent-target-child-lifetime-domain");
                    selectedChildDuration = checked((int)remaining);
                }
                // Effect2TargetEx compares roll <= probability, unlike
                // NextID's strict comparison. Mode1 inherits level only for
                // Effect2Target; Effect2TargetEx passes literal level1.
                var recipients = targetedChild.TargetMode == 1 ? new[] { target }
                    : targetedChild.TargetMode is 6 or 13 ? new[] { caster }
                    : selectTargets?.Invoke(targetedChild, caster, target)
                        ?? throw new Gap("effect-target-selection-scene-owner-unavailable");
                if (targetedChild.TargetMode == 5)
                {
                    // Current mode5 descriptions name one random nearby ally
                    // or enemy. Scene selection returns qualified candidates;
                    // the runtime owns this one draw and its proposal replay.
                    var randomTargetCandidates = recipients.Distinct().OrderBy(owner => owner.ActorId)
                        .ThenBy(owner => owner.Incarnation).ToArray();
                    recipients = randomTargetCandidates.Length == 0 ? [] : [randomTargetCandidates[Draw(randomTargetCandidates.Length)]];
                }
                foreach (var recipient in recipients)
                {
                    if (targetedChild.InclusiveProbability is { } probability && Draw(100) > probability) continue;
                    if (targetedChild.TargetMode == 7 && work.CleanupDepth == 0 && publishingScene is SharedSceneInstance ownerScene)
                    {
                        var ownerChildCaster = ownerScene.ReadEffectOwnerEmitter(caster, target)
                            ?? throw new Gap("effect-owner-emitter-incarnation-unavailable");
                        if (!work.Owners.ContainsKey(ownerChildCaster) || !work.Owners.ContainsKey(recipient))
                            throw new Gap("effect-owner-child-incarnation-unregistered");
                        if (ownerScene.ReadEffectHealth(caster).Hp == 0 || ownerScene.ReadEffectHealth(target).Hp == 0
                            || ownerScene.ReadEffectHealth(recipient).Hp == 0)
                            throw new Gap("effect-owner-child-live-participants-required");
                        // A relationship child has one exact already registered
                        // owner. Keep payment and owner recovery in the same HP
                        // proposal; a lethal pet cost cannot erase its accepted
                        // recovery by failing a later dead-caster admission.
                        ApplyChild(work, targetedChild.ChildId, ownerChildCaster, recipient,
                            targetedChild.InheritLevel ? level : (ushort)1, selectedChildDuration, now, false, parent);
                        continue;
                    }
                    if (targetedChild.TargetMode is 3 or 4 or 5 or 7 or 8 && publishingScene is not null)
                    {
                        // A target-centered friendly relay can be installed by
                        // an1081 participant swap on an owned summon. Its source
                        // selector is still data: p6=false uses that exact
                        // affected target, not the hostile prior participant.
                        // Caster-centered/relationship modes retain their source.
                        var areaCaster = targetedChild.TargetMode is 3 or 5 && !targetedChild.OriginalCaster ? target : caster;
                        var application = new CandidateCombatEffectApplication(targetedChild.ChildId, areaCaster, recipient,
                            targetedChild.InheritLevel ? level : (ushort)1, 1, selectedChildDuration)
                            { PersistSelfEffect = false, SpellSource = work.SpellSource, SkillOrigin = work.SkillOrigin,
                                AreaSource = parent is null ? null : new(this, areaCaster, target,
                                    parent.InstanceId, parent.Definition.EffectId, targetedChild.SourceSlot, targetedChild.ChildId) };
                        work.WorldActions.Add(new(areaCaster, recipient, new CandidateEffectAreaChildCommand(targetedChild.SourceSlot, application)));
                        continue;
                    }
                    if (!work.Owners.ContainsKey(recipient)) throw new Gap("effect-target-incarnation-unregistered");
                    // Area/self selectors retain the original caster; legacy
                    // mode1 keeps its previously qualified victim-caster policy.
                    ApplyChild(work, targetedChild.ChildId, targetedChild.TargetMode != 1 || targetedChild.OriginalCaster ? caster : target, recipient,
                        targetedChild.InheritLevel ? level : (ushort)1, selectedChildDuration, now, false, parent);
                }
                break;
            case CandidateEffectConditionalChildrenCommand children:
                foreach (var id in children.ChildIds)
                    ApplyChild(work, id, caster, target, level, children.DurationTenths, now, null, parent);
                break;
            default: throw new Gap("once-command-consumer-unavailable");
        }
    }

    private void ApplyChild(Work work, uint id, CombatEffectEntity caster, CombatEffectEntity target,
        ushort level, int duration, TimeSpan now, bool? saveSelfEffect, CandidateCombatEffectInstance? parent)
    {
        var previous = work.PersistSelfEffect;
        var previousScope = work.InheritedChildScope;
        work.PersistSelfEffect = saveSelfEffect ?? previous;
        try
        {
            TimeSpan? deadline = null;
            if (duration == -3)
            {
                var scope = QualifyInheritedChildLifetime(work, id, caster, target, parent, now);
                duration = checked((int)((scope.Deadline - now).Ticks / TimeSpan.TicksPerMillisecond / 100));
                deadline = scope.Deadline;
                work.InheritedChildScope = scope;
            }
            var refresh = deadline is not null && work.InheritedChildScope is { } source
                ? CaptureInheritedChildRefresh(work, target, id, source) : null;
            var mutation = Apply(work, id, caster, target, level, 1, duration, now, inheritedChildDeadline: deadline);
            if (deadline is not null && work.InheritedChildScope is { } inherited)
                foreach (var change in mutation.Changes.Where(change => change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed))
                    BindInheritedChildLifetime(work, target, inherited, change, refresh);
        }
        finally { work.PersistSelfEffect = previous; work.InheritedChildScope = previousScope; }
    }

    private int Draw(int bound)
    {
        var value = activeRandomReplay is { } replay ? replay.Next(bound, random) : random(bound);
        if (value < 0 || value >= bound) throw new Gap("effect-random-provider-outside-domain");
        return value;
    }

    private SceneKnownEnchantState Combine(Owner owner, SceneKnownEnchantState state)
    {
        // Reset/condition qualification can supply a temporary instance subset;
        // only the exact canonical current lifecycle state may reuse a cache.
        var cacheable = owner.IsPublished && ReferenceEquals(state, owner.Effects.KnownState);
        if (cacheable && owner.CachedCombinedKnown is { } cached) return cached;
        var stacks = state.Stacks.ToDictionary();
        var complete = state.IsComplete && owner.External.IsComplete;
        foreach (var pair in owner.External.Stacks)
            if (!stacks.TryAdd(pair.Key, pair.Value)) complete = false;
        var result = new SceneKnownEnchantState(complete, new ReadOnlyDictionary<uint, ushort>(stacks))
        { RuntimeInstances = owner.Effects.Snapshot,
            TypesComplete = owner.External.IsComplete && owner.External.Stacks.Count == 0,
            TypeStacks = new ReadOnlyDictionary<uint, ushort>(owner.Effects.Snapshot.Where(i => i.Definition.ConflictGroup != 0)
                .GroupBy(i => i.Definition.ConflictGroup).ToDictionary(g => g.Key, g => checked((ushort)g.Sum(i => i.Stack)))),
            RuntimeShieldEffects = owner.Shields.Values.Select(s => s.EffectId).ToFrozenSet(),
            RuntimeTemporarySkillsComplete = owner.External.IsComplete && owner.External.Stacks.Count == 0,
            RuntimeTemporarySkills = TemporarySkills(owner).ToFrozenDictionary(),
            RuntimeTemporarySkillReplacements = TemporarySkillReplacements(owner).ToFrozenDictionary(),
            RuntimeSkillBlockEffects = SkillBlockSources(owner),
            RuntimeDeathProtectionEffects = owner.DeathProtections.Values.Select(s => s.EffectId).ToFrozenSet(),
            RuntimeHealthFloorEffects = owner.Effects.Snapshot.Where(instance => owner.HealthFloorInstances.Contains(instance.InstanceId))
                .Select(instance => instance.Definition.EffectId).ToFrozenSet(),
            RuntimeLinearBlockEffects = owner.Effects.Snapshot.Where(instance => owner.LinearBlockInstances.Contains(instance.InstanceId))
                .Select(instance => instance.Definition.EffectId).ToFrozenSet(),
            RuntimeDamageTransferEffects = owner.Effects.Snapshot.Where(instance => owner.DamageTransferInstances.Contains(instance.InstanceId))
                .Select(instance => instance.Definition.EffectId).ToFrozenSet(),
            RuntimeSpellGroupEffects = owner.Effects.Snapshot.Where(i => owner.SpellGroupContributions.Keys.Any(k => k.Instance == i.InstanceId))
            .Select(i => i.Definition.EffectId).ToFrozenSet(),
            EquipmentEventPrograms = owner.Effects.Snapshot.Where(i => i.Definition.RuntimeProgram is not null)
                .GroupBy(i => SceneEnchantIdentity.Key(i.Definition)).ToFrozenDictionary(g => g.Key, g => g.First().Definition.RuntimeProgram!) };
        if (cacheable) owner.CachedCombinedKnown = result;
        return result;
    }

    private void Cleanup(Work work, CombatEffectEntity entity, Owner owner, IEnumerable<CandidateEffectChange> changes)
    {
        foreach (var change in changes.ToArray())
        {
            var id = change.Before.InstanceId;
            var previousOrigin = work.SkillOrigin;
            var previousSpell = work.SpellSource;
            var previousPassive = work.PassiveOrigin;
            var previousAttack = work.AttackContext;
            work.PassiveOrigin = owner.PassiveOrigins.GetValueOrDefault(id);
            work.SkillOrigin = owner.SkillOrigins.GetValueOrDefault(id);
            work.SpellSource = work.SkillOrigin?.Definition ?? owner.PeriodicSpells.GetValueOrDefault(id);
            work.AttackContext = owner.TriggeringAttacks.GetValueOrDefault(id);
            work.CleanupDepth++;
            try
            {
                CleanupInheritedChildren(work, entity, owner, id);
                owner.SkillOrigins.Remove(id);
                owner.PassiveOrigins.Remove(id);
                if (work.PassiveOrigin == change.Before.Definition.EffectId)
                    owner.PassiveRoots.Remove(work.PassiveOrigin);
                FinishShields(work, entity, owner, change.Before);
                foreach (var key in owner.DeathProtections.Keys.Where(k => k.Instance == id).ToArray()) owner.DeathProtections.Remove(key);
                owner.HealthFloorInstances.Remove(id);
                owner.DamageTransferInstances.Remove(id);
                owner.LinearBlockInstances.Remove(id);
                owner.TemporarySkillGrants.Remove(id);
                owner.TemporarySkillSwaps.Remove(id);
                foreach (var key in owner.LimitedSkillUses.Keys.Where(k => k.Instance == id).ToArray()) owner.LimitedSkillUses.Remove(key);
                foreach (var key in owner.Forms.Keys.Where(k => k.Instance == id).ToArray()) owner.Forms.Remove(key);
                foreach (var key in owner.PetModifiers.Keys.Where(k => k.Instance == id).ToArray()) owner.PetModifiers.Remove(key);
                foreach (var key in owner.HurtCounts.Keys.Where(k => k.Instance == id).ToArray()) owner.HurtCounts.Remove(key);
                foreach (var key in owner.ActivityChecks.Keys.Where(k => k.Instance == id).ToArray()) owner.ActivityChecks.Remove(key);
                owner.Clock.Remove(id);
                owner.PersistentInstances.Remove(id);
                foreach (var key in owner.Contributions.Keys.Where(k => k.Instance == id).ToArray()) owner.Contributions.Remove(key);
                CompileElements(owner);
                foreach (var key in owner.SpellGroupContributions.Keys.Where(k => k.Instance == id).ToArray()) owner.SpellGroupContributions.Remove(key);
                owner.PeriodicSpells.Remove(id);
                owner.TriggeringAttacks.Remove(id);
                foreach (var key in owner.AttributeContributions.Keys.Where(k => k.Instance == id).ToArray()) owner.AttributeContributions.Remove(key);
                foreach (var control in owner.ControlContributions.Keys.Where(k => k.Instance == id).Select(k => k.Control).Distinct().ToArray())
                {
                    var before = ControlState(owner).Counts.GetValueOrDefault(control);
                    foreach (var key in owner.ControlContributions.Keys.Where(k => k.Instance == id && k.Control == control).ToArray())
                        owner.ControlContributions.Remove(key);
                    var after = ControlState(owner).Counts.GetValueOrDefault(control);
                    work.ControlChanges.Add(new(entity, control, before, after));
                }
                work.Changes.Add(new(entity, change));
                // Local contributions and the clock belong to the recipient and
                // always unwind. End commands need the original live incarnation;
                // leaving the scene must neither freeze cleanup nor adopt a new caster.
                if (work.Owners.ContainsKey(change.Before.Caster) && ProgramOf(change.Before) is { } removedProgram)
                    foreach (var command in removedProgram.End)
                    {
                        if (command is CandidateEffectDamageOnceCommand { NaturalExpiryOnly: true }
                            && change.Kind != CandidateEffectChangeKind.Expired) continue;
                        ExecuteOnce(work, command, change.Before.Caster, entity, change.Before.Level,
                            work.Now);
                    }
            }
            finally { work.SkillOrigin = previousOrigin; work.SpellSource = previousSpell; work.PassiveOrigin = previousPassive;
                work.AttackContext = previousAttack; work.CleanupDepth--; }
        }
    }

    // Once bound, only the owning scene advances clocks one owner at a time.
    // A new ordinary operation must not absorb an unrelated deferred deadline
    // and turn its capacity failure into another character's failed action.
    private void PrepareOperationTime(Work work, TimeSpan now)
    {
        if (publishingScene is null) { Advance(work, now); return; }
        work.Now = now; lastObservedTime = now;
    }

    private void Advance(Work work, TimeSpan now, CombatEffectEntity? clockOwner = null)
    {
        work.Now = now; lastObservedTime = now;
        var clockEntities = clockOwner is { } selected ? new[] { selected } : work.Owners.Keys.ToArray();
        foreach (var entity in clockEntities)
        {
            if (OwnerClockReserved(entity, work.Owners[entity])) continue;
            var owner = work.Write(entity);
            AdvanceDestiny(owner, now);
            AdvanceDualPistolMagazine(owner, now);
            foreach (var kind in owner.Generated.Where(p => p.Value.ExpiresAt <= now).Select(p => p.Key).ToArray())
                owner.Generated.Remove(kind);
            var dispatches = owner.Clock.TakeDue(now);
            foreach (var dispatch in dispatches)
            {
                if (!owner.Clock.IsCurrent(dispatch)) continue;
                if (AdvanceInheritedExpiryGroup(work, entity, owner, dispatch, dispatches, now)) continue;
                if (dispatch.ExecutePeriodic)
                {
                    var instance = owner.Effects.Snapshot.SingleOrDefault(i => i.InstanceId == dispatch.InstanceId);
                    if (instance is not null)
                    {
                        var program = ProgramOf(instance) ?? throw new Gap("periodic-effect-program-unavailable");
                        EmitPeriodic(work, owner, entity, instance, program, now);
                    }
                }
                // Periodic commands can remove or refresh this very instance.
                // Only the detached generation that survived may settle/requeue.
                if (!owner.Clock.Complete(dispatch, now, true)) continue;
                if (dispatch.Final) Cleanup(work, entity, owner,
                    owner.Effects.RemoveInstance(dispatch.InstanceId, CandidateEffectChangeKind.Expired));
                else owner.Effects.SetDeadline(dispatch.InstanceId, owner.Clock.Deadline(dispatch.InstanceId));
            }
            AdvanceActivityChecks(work, entity, now);
        }
    }

    private bool EvaluateCondition(Work work, CandidateEnchantStackCondition condition, CombatEffectEntity target,
        SceneKnownEnchantState targetState, SceneKnownEnchantState casterState, out bool satisfied)
    {
        if (condition.ActiveEventInstanceOnly)
        {
            if (condition.SubjectCaster || condition.SubjectOwner || condition.ByType || condition.RequirePresent
                || !work.Owners.TryGetValue(target, out var eventOwner))
                throw new Gap("event-active-instance-predicate-owner-unqualified");
            var groups = eventOwner.Effects.Snapshot.Where(instance => instance.Definition.IsEventProjection
                && (instance.ExpiresAt is null || instance.ExpiresAt > work.Now))
                .GroupBy(instance => instance.Definition.EffectId).ToArray();
            // This compiler-qualified guard deliberately observes only live
            // event instances. Unequal caster stacks remain unknown, never a
            // synthesized sum; ordinary/passive markers cannot satisfy it.
            var active = groups.ToDictionary(group => group.Key, group => group.First().Stack);
            targetState = new(groups.All(group => group.Select(instance => instance.Stack).Distinct().Count() == 1), active);
        }
        SceneKnownEnchantState? bossState = null;
        if (condition.SubjectOwner && publishingScene is SharedSceneInstance scene
            && scene.ReadEffectPetOwner(target) is { } boss)
        {
            if (!work.Owners.TryGetValue(boss, out var owner))
                throw new Gap("effect-pet-owner-condition-state-unavailable");
            bossState = PredicateState(owner, owner.Effects.KnownState);
        }
        return condition.TryEvaluate(targetState, casterState, bossState, out satisfied);
    }

    private void EmitPeriodic(Work work, Owner owner, CombatEffectEntity target,
        CandidateCombatEffectInstance instance, CandidateCombatEffectProgram program, TimeSpan now)
    {
        if (publishingScene is SharedSceneInstance residualScene
            && residualScene.ReadRetiredOwnedPeriodicSource(this, target, instance,
                owner.Clock.ReadGeneration(instance.InstanceId), now) is { } residual)
        {
            // The registered capability covers only the complete periodic
            // health phase. Once/Start was committed before source retirement;
            // neither those commands nor a dead caster's conditions run here.
            EmitPeriodicHealth(work, owner, target, instance, program, residual);
            return;
        }
        // A source can leave while its timed effect remains on another actor.
        // No qualified source state/HP transaction exists after departure, but
        // the recipient's duration, other effects and final cleanup still advance.
        if (mapRetirementClocks.Contains(instance.Caster) || !work.Owners.TryGetValue(instance.Caster, out var source)) return;
        var targetState = PredicateState(owner, owner.Effects.KnownState);
        var casterState = instance.Caster == target ? targetState : PredicateState(source, source.Effects.KnownState);
        foreach (var condition in program.ActorConditions)
        {
            if (publishingScene is not SharedSceneInstance scene
                || scene.EvaluateEffectActorCondition(target, condition,
                    work.PreparedHealth.TryGetValue(target, out var hp) ? hp : null, instance.Level) is not { } matched)
                throw new Gap("periodic-effect-actor-condition-owner-unavailable");
            if (!matched) return;
        }
        foreach (var condition in program.Conditions)
        {
            if (!EvaluateCondition(work, condition, target, targetState, casterState, out var satisfied))
                throw new Gap("periodic-effect-condition-state-unknown");
            if (!satisfied) return;
        }
        var previousSpell = work.SpellSource;
        var previousOrigin = work.SkillOrigin;
        var previousPersistent = work.PersistSelfEffect;
        var previousAttack = work.AttackContext;
        work.SpellSource = owner.PeriodicSpells.GetValueOrDefault(instance.InstanceId);
        work.SkillOrigin = owner.SkillOrigins.GetValueOrDefault(instance.InstanceId);
        work.AttackContext = owner.TriggeringAttacks.GetValueOrDefault(instance.InstanceId);
        work.PersistSelfEffect = false;
        try
        {
            foreach (var command in program.PeriodicCommands)
                if (!CandidateShortOwnerResourceCapabilities.IsRepeatedFinalAttempt(instance, program, command, now)
                    && (publishingScene is not SharedSceneInstance finiteScene || finiteScene.CanDispatchFixedEmitterPeriodic(target, command)))
                    ExecuteOnce(work, command, instance.Caster, target, instance.Level, now, instance);
            EmitPeriodicHealth(work, owner, target, instance, program);
        }
        finally { work.SpellSource = previousSpell; work.SkillOrigin = previousOrigin; work.PersistSelfEffect = previousPersistent;
            work.AttackContext = previousAttack; }
    }

    private void EmitPeriodicHealth(Work work, Owner owner, CombatEffectEntity target,
        CandidateCombatEffectInstance instance, CandidateCombatEffectProgram program,
        CandidateRetiredOwnedPeriodicSource? retiredSource = null)
    {
        if (program.PeriodicHealth.Count == 0) return;
        if (publishingScene is null) throw new Gap("periodic-health-scene-owner-required");
        if (program.PeriodicHealthBasis is null) throw new Gap("periodic-health-level-formula-unavailable");
        int basis;
        try { basis = program.PeriodicHealth.All(c => c.UsesTargetMaxHp) ? 0 : program.PeriodicHealthBasis(instance.Level); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or FormatException or OverflowException)
        { throw new Gap("periodic-health-level-formula-unavailable: " + error.Message); }
        foreach (var command in program.PeriodicHealth)
            work.WorldActions.Add(new(instance.Caster, target, new CandidateEffectPeriodicHealthAction(command.SourceSlot,
                instance.Definition.EffectId, basis, command.MinimumRate, command.MaximumRate, instance.Stack,
                owner.PeriodicSpells.GetValueOrDefault(instance.InstanceId))
                { EffectKind = instance.Definition.Kind, MinimumAttackRate = command.MinimumAttackRate,
                    MaximumAttackRate = command.MaximumAttackRate, UsesTargetMaxHp = command.UsesTargetMaxHp,
                    CasterRecoveryRate = command.CasterRecoveryRate, RetiredOwnedSource = retiredSource }));
    }
}
