namespace Impact.Server.Domain;

// A detached effect graph and captured random decisions. Preparation changes
// no owner; the serialized scene commits its validated HP changes first,
// then publishes this graph without evaluating commands or drawing again.
// This is not a SQLite/resource transaction. The caller's commit action must
// validate before changing HP and must not mutate this runtime reentrantly.
public sealed class CandidateEffectBatchProposal
{
    private Func<bool> current;
    private Func<object?, Action, bool> commit;
    private Func<IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>?> states;

    internal CandidateEffectBatchProposal(CandidateEffectBatchResult result, Func<bool> current,
        Func<object?, Action, bool> commit, Func<IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>?> states,
        IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot> proposedControls,
        CandidateCombatEffectRuntime runtime,
        IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>? proposedKnown = null,
        IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>? baseKnown = null,
        IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>? baseControls = null,
        IReadOnlyList<CombatEffectEntity>? externalStateOwners = null)
    {
        Result = result;
        this.current = current;
        this.commit = commit;
        this.states = states;
        ProposedControlStates = proposedControls;
        Runtime = runtime;
        ProposedKnownStates = proposedKnown ?? new Dictionary<CombatEffectEntity, SceneKnownEnchantState>();
        BaseKnownStates = baseKnown ?? new Dictionary<CombatEffectEntity, SceneKnownEnchantState>();
        BaseControlStates = baseControls ?? new Dictionary<CombatEffectEntity, CandidateEffectControlSnapshot>();
        ExternalStateOwners = externalStateOwners ?? Array.Empty<CombatEffectEntity>();
    }

    internal Func<CandidateEffectCommitReservation?>? ReserveStorage { get; set; }
    internal Func<bool>? ReservationConflict { get; set; }
    internal Func<CombatEffectEntity, uint, CandidateShieldDamagePreparation>? PrepareShieldDamage { get; set; }
    internal Func<CombatEffectEntity, uint, uint, long, CandidateIncomingDamageContext?, CandidateHealthPreparation>? PrepareHealthChange { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal Func<CombatEffectEntity, Guid, Guid?>? PreparedClockGeneration { get; set; }
    internal IReadOnlyList<CandidatePreparedHealthCut> HealthCuts { get; set; } = [];
    internal IReadOnlyList<CandidateEffectTransferredHealthChange> TransferredHealth { get; set; } = [];
    internal bool StorageReserved { get; set; }
    internal bool IsReservationBlocked => ReservationConflict?.Invoke() == true;
    internal bool DurableAccepted { get; set; }
    internal int? ShieldTransitionsStart { get; set; }

    public CandidateEffectBatchResult Result { get; private set; }
    public CandidateCombatEffectRuntime Runtime { get; }
    public long AttributeRevision { get; internal set; }
    public IReadOnlyDictionary<CombatEffectEntity, IReadOnlyList<CombatBuffAttributeState>> ProposedAttributeSources { get; internal set; }
        = new Dictionary<CombatEffectEntity, IReadOnlyList<CombatBuffAttributeState>>();
    public bool CanCommit => !DurableAccepted && Result.Accepted && current();
    public IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState>? CommittedKnownStates => states();
    public IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot> ProposedControlStates { get; private set; }
    public IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState> ProposedKnownStates { get; private set; }
    public IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState> BaseKnownStates { get; private set; }
    public IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot> BaseControlStates { get; private set; }
    public IReadOnlyList<CombatEffectEntity> ExternalStateOwners { get; private set; }

    internal uint AbsorbDamage(CombatEffectEntity target, uint damage)
    {
        if (!CanCommit || PrepareShieldDamage is null) throw new InvalidDataException("shield-effect-proposal-stale");
        var prepared = PrepareShieldDamage(target, damage);
        var next = prepared.Proposal;
        if (next.Result.Transitions.Count > Result.Transitions.Count) ShieldTransitionsStart ??= Result.Transitions.Count;
        if (!ReferenceEquals(Runtime, next.Runtime)) throw new InvalidDataException("shield-runtime-owner-mismatch");
        current = next.current; commit = next.commit; states = next.states;
        Result = next.Result; AttributeRevision = next.AttributeRevision; ProposedAttributeSources = next.ProposedAttributeSources;
        HealthCuts = next.HealthCuts; TransferredHealth = next.TransferredHealth; StorageReserved = next.StorageReserved;
        ProposedControlStates = next.ProposedControlStates; ProposedKnownStates = next.ProposedKnownStates;
        BaseKnownStates = next.BaseKnownStates; BaseControlStates = next.BaseControlStates;
        ExternalStateOwners = next.ExternalStateOwners; ReserveStorage = next.ReserveStorage;
        ReservationConflict = next.ReservationConflict; PrepareShieldDamage = next.PrepareShieldDamage; PrepareHealthChange = next.PrepareHealthChange;
        PreparedClockGeneration = next.PreparedClockGeneration;
        return prepared.Damage;
    }
    public CandidateEffectHealthResolution ResolveHealthChange(CombatEffectEntity target, uint currentHp, uint maximum, long delta,
        CandidateIncomingDamageContext? incoming = null)
    {
        if (!CanCommit || PrepareHealthChange is null) throw new InvalidDataException("health-effect-proposal-stale");
        var prepared = PrepareHealthChange(target, currentHp, maximum, delta, incoming);
        var next = prepared.Proposal;
        if (!ReferenceEquals(Runtime, next.Runtime)) throw new InvalidDataException("health-runtime-owner-mismatch");
        if (next.Result.Transitions.Count > Result.Transitions.Count) ShieldTransitionsStart ??= Result.Transitions.Count;
        current = next.current; commit = next.commit; states = next.states;
        Result = next.Result; AttributeRevision = next.AttributeRevision; ProposedAttributeSources = next.ProposedAttributeSources;
        HealthCuts = next.HealthCuts; TransferredHealth = next.TransferredHealth; StorageReserved = next.StorageReserved;
        ProposedControlStates = next.ProposedControlStates; ProposedKnownStates = next.ProposedKnownStates;
        BaseKnownStates = next.BaseKnownStates; BaseControlStates = next.BaseControlStates;
        ExternalStateOwners = next.ExternalStateOwners; ReserveStorage = next.ReserveStorage;
        ReservationConflict = next.ReservationConflict; PrepareShieldDamage = next.PrepareShieldDamage; PrepareHealthChange = next.PrepareHealthChange;
        PreparedClockGeneration = next.PreparedClockGeneration;
        return prepared.Health;
    }
    // Keep the scene's prepared-health cache and captured random decisions on
    // this proposal while binding its exact graph to the short common lease.
    internal bool BindStorageReservation(CandidateEffectBatchProposal next)
    {
        if (!ReferenceEquals(Runtime, next.Runtime) || !next.StorageReserved || !next.CanCommit
            || AttributeRevision != next.AttributeRevision) return false;
        current = next.current; commit = next.commit; states = next.states;
        Result = next.Result; ProposedAttributeSources = next.ProposedAttributeSources;
        HealthCuts = next.HealthCuts; TransferredHealth = next.TransferredHealth; StorageReserved = true;
        ProposedControlStates = next.ProposedControlStates; ProposedKnownStates = next.ProposedKnownStates;
        BaseKnownStates = next.BaseKnownStates; BaseControlStates = next.BaseControlStates;
        ExternalStateOwners = next.ExternalStateOwners; ReserveStorage = next.ReserveStorage;
        ReservationConflict = next.ReservationConflict; PrepareShieldDamage = next.PrepareShieldDamage; PrepareHealthChange = next.PrepareHealthChange;
        PreparedClockGeneration = next.PreparedClockGeneration;
        return true;
    }
    internal void AbortPreparation()
    {
        current = () => false;
        commit = (_, _) => false;
        ReserveStorage = () => null;
        PrepareShieldDamage = null;
        PrepareHealthChange = null;
        PreparedClockGeneration = null;
    }
    public IReadOnlyDictionary<CombatEffectEntity, CandidateEffectControlSnapshot>? CommittedControlStates
        => states() is null ? null : ProposedControlStates;

    public bool TryCommit(Action commitBeforeEffects)
    {
        ArgumentNullException.ThrowIfNull(commitBeforeEffects);
        return !DurableAccepted && Result.Accepted && commit(null, commitBeforeEffects);
    }

    internal bool TryCommitForScene(object scene, Action commitBeforeEffects)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(commitBeforeEffects);
        return !DurableAccepted && Result.Accepted && commit(scene, commitBeforeEffects);
    }
}
