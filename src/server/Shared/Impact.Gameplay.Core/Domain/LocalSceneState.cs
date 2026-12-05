namespace Impact.Server.Domain;

public readonly record struct ScenePoint(float X, float Y);

public sealed record LocalScenePlacement(uint PlacementId, uint BiologyId, ScenePoint Position,
    IReadOnlyList<ScenePoint>? PatrolPoints = null, bool IsOffensiveTarget = false, uint? InitialMaxHp = null,
    byte? InitialLevel = null, bool PatrolEnabled = false, ScenePatrolRoute? PatrolRoute = null,
    float? WalkSpeed = null, float? RunSpeed = null, SceneOrdinaryAiProfile? AiProfile = null,
    SceneBiologyDeathCleanupProfile? DeathCleanupProfile = null,
    SceneAutomaticOrdinaryAttackProfile? AutomaticCombatProfile = null,
    SceneGeneratorProfile? GeneratorProfile = null, float? BodyRadius = null,
    SceneBiologyCombatClassification? CombatClassification = null,
    CurrentBiologyTemplateAttribute? TargetTemplateAttribute = null)
{
    public bool Gatherable { get; init; }
    public SceneGeneratorLifecycle? GeneratorLifecycle { get; init; }
    public SceneMonsterSkillProfile? MonsterSkills { get; init; }
    public SceneBiologyPlayerCombatProfile? TargetCombatProfile { get; init; }
    public int? AgainstTargetAttribute => TargetTemplateAttribute is { NativeCode: <= 6 } template
        && template.BiologyClientId == BiologyId ? template.NativeCode : null;
}

// Visibility limits and fallback speed are local policies. Rest defaults are explicitly
// V15 candidates; current C_Parameter has no key70 SleepTime value.
public sealed record LocalScenePolicy(float SpawnRadius = 100, float DespawnRadius = 140,
    int MaximumVisibleActors = 128, float PatrolSpeed = 3, float MovementEpsilon = .05f, int TickMilliseconds = 500,
    int ReentryDelayMilliseconds = 2000, int PatrolRestSeconds = 2, int SameGoalRestExtraSeconds = 5,
    float PlayerAiRadius = 1.5f, int BiologyDeathDelayMilliseconds = 500, int BossCorpseSeconds = 30,
    int AutomaticCombatTickMilliseconds = 100, int CombatExitDelayMilliseconds = 5000,
    float EidolonRecallDistance = 30);

public sealed record LocalSceneActor(uint ActorId, uint PlacementId, uint BiologyId, ScenePoint Position,
    ushort Level = 1, uint CurrentHp = 1, uint MaxHp = 1, ScenePatrolMotion? PatrolMotion = null)
{
    public uint OwnerActorId { get; init; }
    public bool IsEidolon { get; init; }
    public uint EidolonPartnerClientId { get; init; }
}

public sealed record LocalSceneChanges(IReadOnlyList<LocalSceneActor> Spawned,
    IReadOnlyList<uint> Removed, IReadOnlyList<LocalSceneActor> Moved);

// A connection owns only its interest view. SharedSceneInstance owns entity IDs, HP and patrol time.
// The native fade delay below delays visibility re-entry, not authoritative monster respawn.
public sealed class LocalSceneState
{
    private readonly LocalScenePolicy policy;
    private readonly uint ownActorId;
    private readonly Dictionary<uint, LocalSceneActor> visible = new();
    private readonly Dictionary<uint, TimeSpan> reentryAfter = new();
    private TimeSpan lastTime;

    public LocalSceneState(uint ownActorId, LocalScenePolicy? policy = null)
    {
        this.policy = policy ?? new LocalScenePolicy();
        this.ownActorId = ownActorId;
        if (!float.IsFinite(this.policy.SpawnRadius) || this.policy.SpawnRadius <= 0
            || !float.IsFinite(this.policy.DespawnRadius) || this.policy.DespawnRadius < this.policy.SpawnRadius
            || this.policy.MaximumVisibleActors <= 0 || this.policy.MaximumVisibleActors > 4096
            || !float.IsFinite(this.policy.PatrolSpeed) || this.policy.PatrolSpeed <= 0
            || !float.IsFinite(this.policy.MovementEpsilon) || this.policy.MovementEpsilon <= 0
            || this.policy.TickMilliseconds is < 20 or > 10000
            || this.policy.ReentryDelayMilliseconds is < 0 or > 60000
            || this.policy.PatrolRestSeconds is < 0 or > 3600
            || this.policy.SameGoalRestExtraSeconds is < 1 or > 3600
            || !float.IsFinite(this.policy.PlayerAiRadius) || this.policy.PlayerAiRadius < 0
            || this.policy.BiologyDeathDelayMilliseconds is < 0 or > 60000
            || this.policy.BossCorpseSeconds is < 1 or > 3600)
            throw new ArgumentOutOfRangeException(nameof(policy));

    }

    public IReadOnlyList<LocalSceneActor> VisibleActors => visible.Values.OrderBy(actor => actor.ActorId).ToArray();
    public int PendingReentryCount => reentryAfter.Count;

    // Caller serializes this view; elapsed belongs to the shared scene epoch, not login readiness.
    public LocalSceneChanges Advance(SharedSceneSnapshot snapshot, ScenePoint observer,
        IReadOnlySet<uint>? retainedCorpses = null, LocalScenePolicy? runtimePolicy = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!Finite(observer)) throw new ArgumentOutOfRangeException(nameof(observer));
        var elapsed = snapshot.Elapsed;
        if (elapsed < lastTime || elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        lastTime = elapsed;
        // One caller-captured view policy for this refresh; retain the existing view and fade deadlines.
        var policy = runtimePolicy ?? this.policy;
        // Retired biology IDs never become candidates again. Expiry must not
        // depend on that same ID returning, or respawns leak one entry per death.
        foreach (var actorId in reentryAfter.Where(pair => pair.Value <= elapsed).Select(pair => pair.Key).ToArray())
            reentryAfter.Remove(actorId);
        // Player appearance has a separate protocol. Do not serialize a player as a biology actor.
        var candidates = snapshot.Actors.Where(actor => actor.Kind == SceneActorKind.Biology
                && actor.ActorId != ownActorId && (actor.IsAlive
                    || visible.ContainsKey(actor.ActorId) && retainedCorpses?.Contains(actor.ActorId) == true))
            .Select(actor => new LocalSceneActor(actor.ActorId, actor.PlacementId, actor.BiologyId,
                actor.Position, actor.Level, actor.CurrentHp, actor.MaxHp, actor.PatrolMotion)
            { OwnerActorId = actor.OwnerActorId, IsEidolon = actor.IsEidolon,
                EidolonPartnerClientId = actor.EidolonPartnerClientId }).ToDictionary(actor => actor.ActorId);
        var removed = new List<uint>();
        var moved = new List<LocalSceneActor>();
        var spawned = new List<LocalSceneActor>();
        // Existing membership retains distance hysteresis, while unpublished
        // candidates still require spawn range and the native fade deadline.
        // Rank both sets together: a full old view must not permanently hide a
        // closer newly born actor. Equal distances use the same stable ID order.
        var selected = LocalSceneInterestSelection.Select(candidates.Values.Select(actor => new LocalSceneInterestCandidate(
                actor.ActorId, actor.Position, visible.ContainsKey(actor.ActorId),
                !reentryAfter.TryGetValue(actor.ActorId, out var readyAt) || elapsed >= readyAt)), observer, policy)
            .Select(actorId => candidates[actorId]).ToArray();
        var selectedIds = selected.Select(actor => actor.ActorId).ToHashSet();

        foreach (var previous in visible.Values.OrderBy(actor => actor.ActorId).ToArray())
        {
            if (!selectedIds.Contains(previous.ActorId))
            {
                visible.Remove(previous.ActorId);
                // S34024 schedules native fade cleanup. Give it time before reusing this live ID.
                // The exact cleanup duration remains a real-client validation item.
                reentryAfter[previous.ActorId] = elapsed + TimeSpan.FromMilliseconds(policy.ReentryDelayMilliseconds);
                removed.Add(previous.ActorId);
            }
            else
            {
                var candidate = candidates[previous.ActorId];
                // Refresh the view on every snapshot. Wire movement thresholds are measured from
                // the last sent position in ZoneSceneRuntime, so small steps must reach that layer.
                visible[candidate.ActorId] = candidate;
                if (previous.Position != candidate.Position)
                    moved.Add(candidate);
            }
        }
        foreach (var candidate in selected)
        {
            if (visible.ContainsKey(candidate.ActorId)) continue;
            reentryAfter.Remove(candidate.ActorId);
            visible.Add(candidate.ActorId, candidate);
            spawned.Add(candidate);
        }
        return new LocalSceneChanges(spawned.AsReadOnly(), removed.AsReadOnly(), moved.AsReadOnly());
    }

    private static bool Finite(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y);
}
