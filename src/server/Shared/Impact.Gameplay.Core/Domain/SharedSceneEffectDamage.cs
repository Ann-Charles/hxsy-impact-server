namespace Impact.Server.Domain;

// The actual current effect notification carries an attribute delta and also
// applies it to client HP. Its metadata is an explicit current protocol input.
public sealed record CurrentEffectDamagePresentation(int EffectId, ushort AttributeKey, uint Flags)
{
    // An actually resolved child Miss is a zero-HP result, not missing work.
    // Other generic zero deltas do not acquire native presentation authority.
    public CandidateOrdinaryMeleeOutcome? ResolvedOutcome { get; init; }
    // 1999 executes a C_Spell, whereas ordinary effect damage names a
    // C_Enchant. Keep that namespace through HP preparation/publication.
    public CurrentTargetedSkillDefinition? SpellSource { get; init; }
}
public sealed record ScenePlayerEffectDamageEvent(long Sequence, TimeSpan At, ScenePlayerLease Source,
    uint TargetActorId, Guid TargetIncarnation, SceneHealthChange HealthChange,
    CurrentEffectDamagePresentation Presentation)
{
    // Capture ownership at the actual HP commit. The summon may retire before
    // its owner's next observation; a replacement owner/actor never inherits it.
    // Source remains the real summon, not the owning player's actor.
    public ScenePlayerLease? SummonOwner { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateRetiredOwnedPeriodicSource? RetiredOwnedSource { get; init; }
}

public sealed partial class SharedSceneInstance
{
    private readonly Queue<ScenePlayerEffectDamageEvent> playerEffectDamageEvents = new();
    private long playerEffectDamageSequence;

    // Called by an already qualified server effect handler, never a packet
    // containing a client-calculated amount. Exact target incarnation survives
    // terminal cleanup so the native HP-applying result can be published once.
    public SceneDamageResult TryCommitPlayerEffectDamage(ScenePlayerLease source,
        SceneBiologyCombatTarget target, uint serverCalculatedDamage, float maximumRange,
        CurrentEffectDamagePresentation presentation, bool useNativeFloatRange = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.EffectId <= 0 || presentation.AttributeKey != 0
            || serverCalculatedDamage > int.MaxValue)
            throw new ArgumentException("A qualified current HP-delta effect presentation is required.", nameof(presentation));
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!actors.TryGetValue(target.Actor.ActorId, out var victim)
                || victim.Incarnation != target.Incarnation)
                return new(SceneDamageError.UnknownTarget, null);
            var result = TryDamage(source, target.Actor.ActorId, serverCalculatedDamage, maximumRange, useNativeFloatRange);
            if (result.Change is { } change)
                RecordPlayerEffectDamage(source, target.Actor.ActorId, target.Incarnation, change, presentation);
            return result;
        }
    }

    private void RecordPlayerEffectDamage(ScenePlayerLease source, uint targetActorId, Guid targetIncarnation,
        SceneHealthChange change, CurrentEffectDamagePresentation presentation)
    {
        if (change.ActualDamage == 0) return;
        playerEffectDamageEvents.Enqueue(new(++playerEffectDamageSequence, elapsed, source,
            targetActorId, targetIncarnation, change, presentation)
        { SummonOwner = TryControlOwner(new(source.ActorId, source.Token), out var sourceEntry) ? sourceEntry!.Summon?.Owner : null });
        while (playerEffectDamageEvents.Count > CombatJournalLimit) playerEffectDamageEvents.Dequeue();
    }

    public bool OwnsPlayerEffectDamageTarget(ScenePlayerEffectDamageEvent item)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return actors.TryGetValue(item.TargetActorId, out var actor)
                ? (actor.Token ?? actor.Incarnation) == item.TargetIncarnation
                : retiredBiology.ContainsKey(item.TargetActorId)
                    && biologyDeaths.TryGetValue(item.TargetActorId, out var death)
                    && death.Incarnation == item.TargetIncarnation;
        }
    }

    public bool OwnsPlayerEffectDamageSource(ScenePlayerEffectDamageEvent item)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            // A retired source retains its captured committed identity. If the
            // number is currently occupied, it must still be that incarnation.
            return !actors.TryGetValue(item.Source.ActorId, out var source)
                || (source.Token ?? source.Incarnation) == item.Source.Token;
        }
    }
}
