using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// One incarnation of an online character. The queue contains state, never damage commands.
public sealed class PlayerHealthCheckpoint
{
    private readonly object gate = new();
    private readonly CharacterCombatStore store;
    private uint persistedHp;
    private SharedSceneActor? pending;
    private PlayerRuntimeHealth? liveHealth;
    private long revision;
    private long persistenceEpoch;
    private PendingHealth? saving;
    private bool commitUncertain;
    private bool retired;
    private bool finalSaved;
    internal Guid Incarnation { get; } = Guid.NewGuid();
    internal long AccountId { get; }
    internal long CharacterId { get; }
    internal object Writer { get; }
    internal object Lifecycle { get; } = new();

    internal PlayerHealthCheckpoint(CharacterCombatStore store, long accountId, long characterId, uint hp, object? writer = null,
        PlayerRuntimeHealth? initialHealth = null)
    { this.store = store; AccountId = accountId; CharacterId = characterId; persistedHp = hp; Writer = writer ?? new(); liveHealth = initialHealth; }

    public bool IsDirty { get { lock (gate) return saving is not null || liveHealth is { } health && (health.CurrentHp != persistedHp || retired && !finalSaved); } }
    internal bool IsRetired { get { lock (gate) return retired; } }
    internal bool CanRemove { get { lock (gate) return retired && saving is null && (liveHealth is null || finalSaved && liveHealth.CurrentHp == persistedHp); } }
    internal bool TryRead(out PlayerRuntimeHealth health)
    { lock (gate) { health = liveHealth!; return health is not null; } }

    public void Observe(SharedSceneActor actor)
    {
        var health = PlayerRuntimeHealth.FromActor(actor);
        lock (gate)
        {
            if (retired) throw new InvalidDataException("runtime-health-checkpoint-incarnation-retired");
            // Pure in-memory operation under the scene gate; no SQLite/writer gate.
            pending = actor;
            liveHealth = health;
            revision++;
        }
    }

    // Received only after the original Map actor has actually retired. An
    // unreachable actor cannot be replaced by an old Game profile observation.
    internal void RetireMap(PlayerRuntimeHealth captured)
    {
        if (captured.MaxHp == 0 || captured.CurrentHp > captured.MaxHp || captured.Level == 0)
            throw new InvalidDataException("map-final-health-invalid");
        lock (gate)
        {
            if (retired)
            {
                if (liveHealth != captured) throw new InvalidDataException("map-final-health-retirement-changed");
                return;
            }
            liveHealth = captured; pending = null; revision++; retired = true;
        }
    }

    public void AcceptPersisted(uint hp)
    {
        lock (gate)
        {
            if (retired) throw new InvalidDataException("runtime-health-checkpoint-incarnation-retired");
            // Compatibility publication from a profile-bearing gameplay result.
            // Online CurrentHp was filtered from SQL: update memory, never claim
            // that this value has become the durable baseline.
            if (liveHealth is { } health)
            {
                if (hp > health.MaxHp) throw new InvalidDataException("runtime-health-publication-exceeds-maximum");
                liveHealth = health with { CurrentHp = hp };
            }
            if (pending is { } actor) pending = actor with { CurrentHp = hp };
            persistenceEpoch++;
            revision++;
            saving = null; commitUncertain = false;
        }
    }

    public void Flush() => store.FlushRuntimeHealth(this);
    public Task FlushAsync() => store.FlushRuntimeHealthAsync(this);
    public void Retire() { lock (gate) retired = true; }

    internal PendingHealth? Capture(bool retiredOnly = false)
    {
        lock (gate)
        {
            if (retiredOnly && !retired) return null;
            return saving ?? (liveHealth is { } health && (health.CurrentHp != persistedHp || retired && !finalSaved)
                ? new(this, pending, persistedHp, revision, persistenceEpoch) { Health = health } : null);
        }
    }

    // Called under Writer. Scheduling observations do not freeze SQL work;
    // only an attempt about to enter persistence receives a stable identity.
    internal PendingHealth? BeginSave(PendingHealth value)
    {
        lock (gate)
        {
            if (!retired) return null;
            if (saving is not null) return saving;
            if (value.PersistenceEpoch != persistenceEpoch) return null;
            return saving = value with { OperationId = Guid.NewGuid() };
        }
    }

    internal bool IsUncertain(PendingHealth value)
    { lock (gate) return saving?.OperationId == value.OperationId && commitUncertain; }

    internal bool HasAuthority(PendingHealth value)
    { lock (gate) return retired && saving?.OperationId == value.OperationId && persistenceEpoch == value.PersistenceEpoch; }

    internal void RetainUnknown(PendingHealth value)
    { lock (gate) if (saving?.OperationId == value.OperationId) commitUncertain = true; }

    internal void AbandonUncommitted(PendingHealth value)
    {
        lock (gate) if (saving?.OperationId == value.OperationId)
        { saving = null; commitUncertain = false; }
    }

    internal void Acknowledge(PendingHealth saved)
    {
        lock (gate)
        {
            if (saving?.OperationId != saved.OperationId) return;
            saving = null; commitUncertain = false;
            if (persistenceEpoch != saved.PersistenceEpoch) return;
            persistedHp = saved.Health.CurrentHp;
            finalSaved = true;
            // An update made during SQL must survive the acknowledgement of an older snapshot.
            if (revision == saved.Revision) { pending = saved.Actor; liveHealth = saved.Health; }
        }
    }

    internal sealed record PendingHealth(PlayerHealthCheckpoint Owner, SharedSceneActor? Actor, uint PersistedHp, long Revision,
        long PersistenceEpoch = 0)
    {
        internal Guid OperationId { get; init; }
        internal PlayerRuntimeHealth Health { get; init; } = null!;
    }
}
