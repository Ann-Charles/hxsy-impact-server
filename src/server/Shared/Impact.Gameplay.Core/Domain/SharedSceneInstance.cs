using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public enum SceneActorKind { Biology, Player }
public sealed record SceneActorBirthMotion(ushort ActionId, TimeSpan EndsAt);

public sealed record SharedSceneActor(uint ActorId, SceneActorKind Kind, uint PlacementId, uint BiologyId,
    ScenePoint Position, ushort Level, uint CurrentHp, uint MaxHp, bool IsOffensiveTarget,
    ScenePatrolMotion? PatrolMotion = null, SceneOrdinaryAiState? AiState = null,
    PlayerCombatCacheSnapshot? CombatCache = null, long CombatCacheRevision = 0,
    PlayerOffensiveCacheSnapshot? OffensiveCache = null, long OffensiveCacheRevision = 0,
    long MovementStopSequence = 0, SceneDeathEvent? Death = null)
{
    public bool IsAlive => CurrentHp > 0;
    public long PlayerReviveSequence { get; init; }
    public uint MovementEpoch { get; init; }
    public PlayerBattleAttributeSnapshot? Attributes { get; init; }
    public bool GmGodMode { get; init; }
    public uint OwnerActorId { get; init; }
    public float? BaseMovementSpeed { get; init; }
    public float? MovementSpeed { get; init; }
    public bool IsEidolon { get; init; }
    public SceneMountState? Mount { get; init; }
    public bool IsSitting { get; init; }
    public float? ScriptHeading { get; init; }
    public ushort EidolonTeamSlot { get; init; }
    public uint EidolonPartnerClientId { get; init; }
    public SceneActorBirthMotion? BirthMotion { get; init; }
    // Persistence/resource qualification retains the equipment/level cache.
    // MaxHp is the live compiled limit, including temporary sources.
    public uint? CommittedMaxHp { get; init; }
}

public sealed record SharedSceneSnapshot(TimeSpan Elapsed, long Version, IReadOnlyList<SharedSceneActor> Actors,
    IReadOnlyList<SharedSceneActor>? RetiredBiology = null,
    IReadOnlyList<SceneOrdinaryCombatEvent>? CombatEvents = null, long LastCombatSequence = 0,
    IReadOnlyList<ScenePlayerOrdinaryCombatEvent>? PlayerOrdinaryEvents = null,
    long LastPlayerOrdinarySequence = 0,
    IReadOnlyList<ScenePlayerTargetSkillEvent>? PlayerSkillEvents = null, long LastPlayerSkillSequence = 0,
    IReadOnlyList<ScenePlayerEffectDamageEvent>? PlayerEffectDamageEvents = null, long LastPlayerEffectDamageSequence = 0,
    IReadOnlyList<ScenePlayerFuryEvent>? PlayerFuryEvents = null, long LastPlayerFurySequence = 0,
    IReadOnlyList<ScenePlayerFurySnapshot>? PlayerFurySnapshots = null,
    IReadOnlyList<SceneActorPatrolSnapshot>? PatrolStates = null)
{
    public IReadOnlyList<SceneBiologyDeathRecord> BiologyDeaths { get; init; } = [];
    public SceneCombatBuffSnapshot? CombatBuffs { get; init; }
    public SceneCombatAttributeSnapshot? CombatAttributes { get; init; }
    public IReadOnlyList<SceneGeneratorActionEvent> GeneratorActions { get; init; } = [];
    public long LastGeneratorActionSequence { get; init; }
    public IReadOnlyDictionary<uint, Guid> GeneratorActionOwners { get; init; } = new Dictionary<uint, Guid>();
    public IReadOnlyList<SceneMonsterSkillEvent> MonsterSkillEvents { get; init; } = [];
    public long LastMonsterSkillSequence { get; init; }
    public IReadOnlyList<SceneWorldEffectEvent> WorldEffectEvents { get; init; } = [];
    public IReadOnlyList<SceneWorldVisualState> ScriptWorldVisuals { get; init; } = [];
    public long LastWorldEffectSequence { get; init; }
    public IReadOnlyList<SceneGroundFieldPresentation> GroundFields { get; init; } = [];
    public IReadOnlyList<ScenePlayerHolySwordSnapshot> PlayerHolySword { get; init; } = [];
    public IReadOnlyList<ScenePlayerShurikenSnapshot> PlayerShuriken { get; init; } = [];
    public IReadOnlyList<ScenePlayerProfessionSnapshot> PlayerProfessions { get; init; } = [];
    public IReadOnlyList<ScenePlayerSkillCooldownPublication> PlayerSkillCooldownPublications { get; init; } = [];
    public IReadOnlyList<SceneActorAirMotionSnapshot> ActiveAirMotions { get; init; } = [];
    public IReadOnlyList<SceneHealthLimitChange> HealthLimitChanges { get; init; } = [];
}
public sealed record SharedSceneObservation(SharedSceneSnapshot Scene, SharedSceneActor Player)
{
    // Null preserves the view's last published state while a common root owns
    // the actor. An installed, unreleased result must not escape as a flag.
    public bool? InCombat { get; init; }
}
public sealed record ScenePlayerMenuExitState(TimeSpan Elapsed, bool IsAlive, bool InCombat);
public sealed record SceneDeathEvent(long Sequence, uint ActorId, uint? KillerActorId);
// Attribute-limit transitions are neither damage hits nor healing. Keep the
// exact incarnation and both limits for diagnostics without triggering combat
// rewards, proc counters or a second HP publication path.
public enum SceneHealthLimitChangeKind { MaximumChanged, MaximumClamped }
public sealed record SceneHealthLimitChange(long Sequence, TimeSpan Elapsed, CombatEffectEntity Owner,
    uint BeforeHp, uint AfterHp, uint BeforeMaximum, uint AfterMaximum, SceneHealthLimitChangeKind Kind);
public sealed record SceneHealthChange(uint ActorId, uint BeforeHp, uint AfterHp, uint MaxHp,
    uint ActualDamage, uint ActualHealing, long Version, SceneDeathEvent? Death)
{
    public uint? ResolvedIncomingDamage { get; init; }
}
public sealed record ScenePersistedHealth<T>(T Result, uint CurrentHp, uint MaxHp,
    CharacterInitialProfile? CommittedProfile = null);
public sealed record SceneHealthCommit<T>(T Result, SceneHealthChange Change)
{
    public CharacterInitialProfile? AppliedProfile { get; init; }
    public SceneMemoryCommitReceipt? CommonCommit { get; init; }
    public bool ScenePublished { get; init; } = true;
}

public enum SceneDamageError { StaleSource, SourceDead, UnknownTarget, TargetNotOffensive, TargetDead, InvalidRange, OutOfRange, RewardBackpressure, ParticipantReserved }
public sealed record SceneDamageResult(SceneDamageError? Error, SceneHealthChange? Change)
{
    public bool Accepted => Error is null;
}

// One authoritative registry per map instance. AOI membership and transport belong to independent session views.
public sealed partial class SharedSceneInstance
{
    private sealed record SceneForcedTarget(CombatEffectEntity Target, CombatEffectEntity Owner,
        CandidateCombatEffectRuntime Runtime, Guid Instance);
    // Current .58 routes negative IDs to the biology cache. IDs are stable across view entry/exit.
    private const uint FirstBiologyActorId = 0xC0000000;
    private readonly object gate = new();
    private readonly Dictionary<uint, Entry> actors = new();
    private readonly TimeProvider timeProvider;
    private readonly LocalScenePolicy policy;
    private readonly HashSet<uint> actorPlacementDefinitions = [];
    private readonly Func<LocalScenePolicy>? runtimePolicy;
    private readonly long epoch;
    private readonly DateTimeOffset epochUtc;
    private TimeSpan elapsed;
    private bool scheduledSnapshots;
    private long version;
    private long deathSequence;
    private readonly Queue<SceneHealthLimitChange> healthLimitChanges = new();
    private readonly EventSnapshot<SceneHealthLimitChange> healthLimitSnapshot = new();
    private long healthLimitSequence;
    private ulong nextBiologyActorId = FirstBiologyActorId;
    private bool healthTransactionInProgress;
    // Presence-only index for lossy chat. Reuses the actor record; never advances
    // AI, enters scene/health gates or authorizes an asset/combat operation.
    private readonly ConcurrentDictionary<uint, Entry> chatPlayers = new();

    private sealed class Entry(SharedSceneActor actor, LocalScenePlacement? placement = null,
        long? characterId = null, Guid? token = null, Guid? incarnation = null)
    {
        private SharedSceneActor currentActor = actor;
        public SharedSceneActor Actor
        {
            get => Volatile.Read(ref currentActor);
            set
            {
                if (currentActor.Position != value.Position) MovementActivitySequence = checked(MovementActivitySequence + 1);
                Volatile.Write(ref currentActor, value);
            }
        }
        public long MovementActivitySequence { get; private set; }
        public long ActionActivitySequence { get; set; }
        public LocalScenePlacement? Placement { get; } = placement;
        public ScenePatrolController? Patrol { get; set; }
        public SceneOrdinaryAiController? Ai { get; init; }
        public Dictionary<SceneOrdinaryAiTargetIdentity, long> Threats { get; } = new();
        public List<SceneForcedTarget> ForcedTargets { get; } = [];
        public long? CharacterId { get; } = characterId;
        public Guid? Token { get; } = token;
        public Guid Incarnation { get; } = incarnation ?? Guid.NewGuid();
        public volatile bool MemoryCommitFaulted;
        public SceneMemoryCommitReceipt? LastMemoryCommit { get; set; }
        public long? RewardOwnerCharacterId { get; set; }
        public TimeSpan? SummonExpiresAt { get; set; }
        public OwnedSummon? Summon { get; set; }
        public FixedEffectEmitter? FixedEmitter { get; set; }
        public Entry? EidolonPet { get; set; }
        public Entry? ProgressFollower { get; set; }
        public ScenePlayerLease? EidolonOwner { get; set; }
        public Guid EidolonSummonOperation { get; set; }
        public ushort EidolonSlot { get; set; }
        public Dictionary<ushort, EidolonCommandControl> EidolonControls { get; } = [];
        public uint EidolonPartner { get; set; }
        public TimeSpan EidolonMotionAt { get; set; }
        public TimeSpan EidolonComboCooldownUntil { get; set; }
        // Every enchant producer must update this authoritative collection.
        // A newly created local actor has no registered effects.
        public SceneKnownEnchantState KnownEnchants { get; set; } = SceneKnownEnchantState.KnownEmpty;
        public SceneMountSource? MountSource { get; set; }
        public TimeSpan MountInputReadyAt { get; set; }
        public CandidateEffectControlSnapshot CombatControls { get; set; } = CandidateEffectControlSnapshot.KnownEmpty;
        public TimeSpan NativeFloatUntil { get; set; }
        public SceneVictimFloatTrajectory? VictimFloatTrajectory { get; set; }
        public long VictimFloatGeneration { get; set; }
        public CandidateActiveAirMotion? ActiveAirMotion { get; set; }
        public float ReportedAirHeight { get; set; }
        public TimeSpan? AirHeightReportedAt { get; set; }
        public TimeSpan ForcedMoveUntil { get; set; }
        public TimeSpan CombatUntil { get; set; }
        public TimeSpan? NaturalRecoveryAt { get; set; }
        public bool NaturalRecoveryWasInCombat { get; set; }
        public ScenePoint FacingDirection { get; set; } = new(0, -1);
        // Explicit movement effects and mode4 patrol retain separate ownership.
        public bool MovingInvulnerable { get; set; }
        public bool IsMovingInvulnerable => MovingInvulnerable
            || GeneratorActionInvincible
            || Ai?.PatrolState?.OneMoveInvulnerable == true || Patrol?.State.OneMoveInvulnerable == true;
        public PendingOrdinaryAttack? PendingAttack { get; set; }
        public PendingBiologyCleanup? PendingCleanup { get; set; }
        public ScenePlayerCombatAuthority? CombatAuthority { get; init; }
        public PlayerAttributeFactory? AttributeFactory { get; set; }
        public PlayerBattleAttributeSnapshot? FactoryFrame { get; set; }
        public BuffAttributeContributionBridge? BuffAttributes { get; set; }
        public bool OwnsAttributeCore { get; set; }
        public PlayerAttributeBuildPlan? AttributeBuildPlan { get; set; }
        public PlayerOffensiveCacheSnapshot? FactoryCommittedOffense { get; set; }
        public bool CombatAuthorityFaulted { get; set; }
        public AutomaticOrdinaryAttack? AutomaticAttack { get; set; }
        public TimeSpan NextAutomaticAttackAt { get; set; }
        public PendingMonsterSkill? MonsterSkill { get; set; }
        public Dictionary<ushort, TimeSpan> MonsterCooldowns { get; } = new();
        public Dictionary<ushort, TimeSpan> MonsterGroupCooldowns { get; } = new();
        public CandidateMonsterSkillSchedule MonsterSkillSchedule { get; } = new();
        public TimeSpan NextMonsterDecisionAt { get; set; }
        public TimeSpan BornAt { get; init; }
        public SceneGeneratorTicket? GeneratorTicket { get; init; }
        public long GeneratorPatrolCursor { get; set; }
        public IReadOnlyDictionary<uint, SceneGeneratorEventGraph>? ScriptedPatrolEvents { get; set; }
        public TimeSpan GeneratorActionUntil { get; set; }
        public bool GeneratorActionInvincible { get; set; }
    }

    public SceneInstanceKey Key { get; }
    public int TemplateHpFallbackPlacementCount { get; }
    public int TemplateLevelFallbackPlacementCount { get; }
    public int PatrolSpeedFallbackPlacementCount { get; }
    public int CandidateAiPlacementCount { get; }
    public int CandidateDeathCleanupPlacementCount { get; }
    public int CandidateAutomaticCombatPlacementCount { get; }

    public SharedSceneInstance(SceneInstanceKey key, IEnumerable<LocalScenePlacement> placements,
        TimeProvider? timeProvider = null, LocalScenePolicy? policy = null,
        ICandidateOrdinaryMeleeRandom? combatRandom = null, SceneCollisionMap? collision = null,
        string? collisionIssue = null, Func<LocalScenePolicy>? runtimePolicy = null)
    {
        ArgumentNullException.ThrowIfNull(placements);
        if (string.IsNullOrWhiteSpace(key.MapId) || key.InstanceId < 0)
            throw new ArgumentOutOfRangeException(nameof(key));
        Key = key;
        sceneCollision = collision;
        sceneCollisionIssue = collisionIssue ?? "collision-map-not-bound";
        this.policy = policy ?? new LocalScenePolicy();
        this.runtimePolicy = runtimePolicy;
        ValidatePolicy(this.policy);
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.combatRandom = combatRandom ?? new SystemCombatRandom();
        epoch = this.timeProvider.GetTimestamp();
        epochUtc = this.timeProvider.GetUtcNow();
        var ordered = placements.OrderBy(placement => placement.PlacementId).ToArray();
        if (ordered.Select(placement => placement.PlacementId).Distinct().Count() != ordered.Length)
            throw new InvalidDataException("Scene placement IDs must be unique within an instance.");
        foreach (var source in ordered)
        {
            actorPlacementDefinitions.Add(source.PlacementId);
            if (source.BiologyId == 0 || !Finite(source.Position)
                || source.PatrolPoints?.Any(point => !Finite(point)) == true
                || source.PatrolRoute?.Slots.Any(slot => !Finite(slot.Position)) == true)
                throw new InvalidDataException("Scene placement requires a definition and finite coordinates.");
            var placement = source with
            {
                PatrolPoints = source.PatrolPoints is { } points ? Array.AsReadOnly(points.ToArray()) : null,
                PatrolRoute = source.PatrolRoute is { } route
                    ? route with { Slots = Array.AsReadOnly(route.Slots.ToArray()) } : null
            };
            // Current .58 C_Biology column 21 provides the initial HP baseline only.
            // Missing/invalid HP uses local 1. AOI re-entry never reruns this.
            var initialMaxHp = placement.InitialMaxHp is > 0 ? placement.InitialMaxHp.Value : 1u;
            if (placement.InitialMaxHp is null or 0) TemplateHpFallbackPlacementCount++;
            // .58 0x14045E0FF initializes ordinary actorData+12 from column 9. The two special
            // templates skip it; reject their direct typed overrides here as well as in the catalog.
            var usesTemplateLevel = SceneBiologyDefinition.SupportsTemplateLevel(placement.BiologyId)
                && placement.InitialLevel is > 0;
            var initialLevel = usesTemplateLevel ? (ushort)placement.InitialLevel.GetValueOrDefault() : (ushort)1;
            if (!usesTemplateLevel) TemplateLevelFallbackPlacementCount++;
            var ai = placement.AiProfile is { } profile ? new SceneOrdinaryAiController(placement, profile, this.policy) : null;
            var patrol = ai is null && placement.PatrolEnabled ? new ScenePatrolController(placement, this.policy) : null;
            if (ai is not null) CandidateAiPlacementCount++;
            if (placement.DeathCleanupProfile is not null) CandidateDeathCleanupPlacementCount++;
            if (ai is not null && placement.AutomaticCombatProfile is not null) CandidateAutomaticCombatPlacementCount++;
            if (patrol is not null && (placement.WalkSpeed is null || placement.RunSpeed is null))
                PatrolSpeedFallbackPlacementCount++;
            if (placement.GeneratorProfile is not null)
                InitializeGenerator(placement);
            else
                AddBiology(placement, initialLevel, initialMaxHp, ai, patrol);
        }
    }

    public ScenePlayerLease RegisterPlayer(uint actorId, long characterId, ScenePoint position,
        uint currentHp, uint maxHp, ushort level = 1, PlayerCombatCacheSnapshot? combatCache = null,
        ScenePlayerCombatAuthority? combatAuthority = null, PlayerOffensiveCacheSnapshot? offensiveCache = null,
        float? movementSpeed = null, CharacterInitialProfile? attributeProfile = null,
        Guid? preparedLeaseToken = null, Guid? preparedIncarnation = null, bool initializingMapActor = false)
    {
        if (movementSpeed is { } speed && (!float.IsFinite(speed) || speed <= 0 || speed > float.MaxValue / 5000))
            throw new ArgumentOutOfRangeException(nameof(movementSpeed));
        if (actorId == 0 || actorId > int.MaxValue || characterId <= 0 || maxHp == 0 || level == 0 || !Finite(position))
            throw new ArgumentOutOfRangeException(nameof(actorId), "Player identity, position and maximum HP must be valid.");
        if (combatCache is not null && combatCache.Level != level)
            throw new ArgumentException("The combat cache must describe the registered player level.", nameof(combatCache));
        if (offensiveCache is not null && offensiveCache.Level != level)
            throw new ArgumentException("The offensive cache must describe the registered player level.", nameof(offensiveCache));
        if (preparedLeaseToken == Guid.Empty || preparedIncarnation == Guid.Empty)
            throw new ArgumentException("A prepared Map actor identity cannot contain an empty generation.");
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (actors.TryGetValue(actorId, out var previous)
                && (previous.Actor.Kind != SceneActorKind.Player || previous.CharacterId != characterId))
                throw new InvalidOperationException("An actor ID is already owned by another scene entity.");
            if (actors.Values.Any(entry => entry.Actor.Kind == SceneActorKind.Player
                && entry.CharacterId == characterId && entry.Actor.ActorId != actorId))
                throw new InvalidOperationException("A character is already registered with a different actor ID.");
            if (previous is not null && HasMapSourceObservation(previous))
                throw new InvalidDataException("The original Map source must close before replacing its actual player entry.");
            if (previous is not null) { RetirePlayerHealth(previous); RemoveEidolon(previous); }
            var token = preparedLeaseToken ?? Guid.NewGuid();
            previous?.BuffAttributes?.Retire();
            actors[actorId] = new(new(actorId, SceneActorKind.Player, 0, 0, position, level,
                Math.Min(currentHp, maxHp), maxHp, false, CombatCache: combatCache,
                CombatCacheRevision: combatCache is null ? 0 : 1, OffensiveCache: offensiveCache,
                OffensiveCacheRevision: offensiveCache is null ? 0 : 1)
            {
                BaseMovementSpeed = movementSpeed,
                MovementSpeed = movementSpeed,
                CommittedMaxHp = maxHp,
                Attributes = PlayerBattleAttributeSnapshot.FromCore(actorId, 1,
                PlayerCombatAttributeCore.FromCaches(level, maxHp, offensiveCache, combatCache))
            }, characterId: characterId, token: token, incarnation: preparedIncarnation)
            { CombatAuthority = combatAuthority };
            if (initializingMapActor) mapInitializingPlayers.Add(new(actorId, token));
            InitializeBuffAttributes(actors[actorId]);
            if (attributeProfile?.AttributeBuildPlan is { } plan)
            {
                actors[actorId].AttributeBuildPlan = plan;
                plan.Publish(actors[actorId].AttributeFactory!);
                RefreshPlayerAttributeSnapshot(actors[actorId]);
            }
            version++;
            UpdateActors();
            chatPlayers[actorId] = actors[actorId];
            return new(actorId, token);
        }
    }

    public bool MovePlayer(ScenePlayerLease lease, ScenePoint position)
        => ObservePlayerMovement(lease, position)?.Accepted == true;

    public PlayerBattleAttributeSnapshot? ReadPlayerAttributes(ScenePlayerLease lease, bool advanceActors = true)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player)) return null;
            if (advanceActors && !scheduledSnapshots) UpdateActors();
            return player.Actor.Attributes;
        }
    }

    // The factory and scene must share the supplied TimeProvider's UTC clock.
    // Binding transfers no persistence authority: final core values must agree
    // with the already committed player profile before they can be consumed.
    public bool BindPlayerAttributeFactory(ScenePlayerLease lease, PlayerAttributeFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            UpdateActors();
            var snapshot = factory.ReadSnapshot(epochUtc + elapsed);
            if (factory.ActorId != lease.ActorId || !snapshot.CanCalculateCombat || !CoreMatches(player.Actor, snapshot.Core))
                throw new InvalidDataException("Attribute factory must match the leased actor's committed combat core.");
            var buffAttributes = player.BuffAttributes!.TransferTo(factory);
            player.AttributeFactory = factory;
            player.OwnsAttributeCore = false;
            player.AttributeBuildPlan = null;
            player.BuffAttributes = buffAttributes;
            player.FactoryFrame = null;
            RefreshPlayerAttributeSnapshot(player);
            return true;
        }
    }

    private static bool CoreMatches(SharedSceneActor actor, PlayerCombatAttributeCore? core)
        => core is not null && core.Level == actor.Level && core.MaxHp == actor.MaxHp
            && core.Offensive == actor.OffensiveCache && core.Defensive == actor.CombatCache;

    private void RefreshPlayerAttributeSnapshot(Entry player)
    {
        if (player.AttributeFactory is not { } factory) return;
        // A scheduled Map phase consumes its committed scene clock. Choosing
        // a later wall-clock expiry frame here would pair future attributes
        // with the current damage/health phase's epochUtc+elapsed timestamp.
        var frame = factory.ReadSnapshot(epochUtc + elapsed);
        bool matches = (player.AttributeBuildPlan is not null
            ? frame.Core?.Level == player.Actor.Level : CoreMatches(player.Actor, frame.Core)) && (player.AttributeBuildPlan is not null || frame.CanCalculateCombat
            || player.OwnsAttributeCore && frame.Diagnostics.All(d => d.Code is "offensive-core-unavailable" or "defensive-core-unavailable"));
        if (ReferenceEquals(player.FactoryFrame, frame)
            && (matches ? ReferenceEquals(player.Actor.Attributes, frame) : player.Actor.Attributes?.Core is null)) return;
        bool modifiersChanged = player.FactoryFrame is not { } before || before.Generation != frame.Generation
            || before.Offensive != frame.Offensive && player.Actor.OffensiveCache != frame.Offensive
            || before.Defensive != frame.Defensive && player.Actor.CombatCache != frame.Defensive
            || before.Channels.Count != frame.Channels.Count
            || before.Channels.Any(p => !frame.Channels.TryGetValue(p.Key, out var total)
                || p.Value.Value != total.Value || p.Value.Rule != total.Rule || p.Value.Definition != total.Definition)
            || !before.Diagnostics.Where(d => d.Code is not ("offensive-core-unavailable" or "defensive-core-unavailable"))
                .SequenceEqual(frame.Diagnostics.Where(d => d.Code is not ("offensive-core-unavailable" or "defensive-core-unavailable")))
            || (player.Actor.Attributes?.Core is not null) != matches;
        var previousDefensiveRevision = player.Actor.CombatCacheRevision;
        var previousOffensiveRevision = player.Actor.OffensiveCacheRevision;
        var sameSource = player.FactoryFrame?.Generation == frame.Generation
            && player.FactoryCommittedOffense == player.Actor.OffensiveCache;
        var preserveIncoming = player.FactoryFrame?.Generation == frame.Generation && matches
            && player.Actor.Attributes?.Defensive == frame.Defensive;
        player.FactoryFrame = frame;
        player.FactoryCommittedOffense = player.Actor.OffensiveCache;
        player.Actor = player.Actor with
        {
            Attributes = matches ? frame : frame.WithoutUsableCore(),
            MovementSpeed = player.AttributeBuildPlan is not null ? frame.Core?.MovementSpeed : player.Actor.BaseMovementSpeed is { } baseSpeed
                ? CandidatePlayerMovement.Speed(baseSpeed, (float)(frame.Channels.GetValueOrDefault("movement.rate")?.Value ?? 0),
                    (float)(frame.Channels.GetValueOrDefault("movement.total-rate")?.Value ?? 0),
                    frame.Channels.TryGetValue("movement.fixed-rate", out var fixedRate) ? (float)fixedRate.Value : null) : null,
            CombatCacheRevision = modifiersChanged ? checked(player.Actor.CombatCacheRevision + 1) : player.Actor.CombatCacheRevision,
            OffensiveCacheRevision = modifiersChanged ? checked(player.Actor.OffensiveCacheRevision + 1) : player.Actor.OffensiveCacheRevision
        };
        if (matches && player.AttributeBuildPlan is not null && frame.Core is { } compiledCore
            && player.Actor.MaxHp != compiledCore.MaxHp)
            CommitHealth(player, Math.Min(player.Actor.CurrentHp, compiledCore.MaxHp), compiledCore.MaxHp, null);
        if (sameSource && matches && player.Token is { } sourceToken)
        {
            var lease = new ScenePlayerLease(player.Actor.ActorId, sourceToken);
            if (playerOrdinaryAttacks.TryGetValue(lease, out var ordinary)
                && ordinary.Plan.SourceOffensiveCacheRevision == previousOffensiveRevision)
                ordinary.Plan.SourceOffensiveCacheRevision = player.Actor.OffensiveCacheRevision;
            if (playerTargetSkills.TryGetValue(lease, out var skill)
                && skill.Plan.SourceOffensiveRevision == previousOffensiveRevision
                && skill.Plan.Profile.SourceCache == player.Actor.OffensiveCache)
                skill.Plan = skill.Plan with { SourceOffensiveRevision = player.Actor.OffensiveCacheRevision };
        }
        // Covers both active producer publication and precompiled expiry before
        // a cleanup notification. Captured totals survive channel-only changes;
        // lease, factory generation and defensive core changes still cancel.
        if (preserveIncoming && player.Token is { } token)
        {
            var lease = new ScenePlayerLease(player.Actor.ActorId, token);
            foreach (var attacker in actors.Values)
                if (attacker.PendingAttack?.Plan is { } incoming && incoming.Target == lease
                    && incoming.TargetCombatCacheRevision == previousDefensiveRevision)
                    incoming.TargetCombatCacheRevision = player.Actor.CombatCacheRevision;
        }
        version++;
    }

    public ScenePlayerMovementObservation? ObservePlayerMovement(ScenePlayerLease lease, ScenePoint position,
        ScenePoint? requestedTarget = null, uint? movementEpoch = null)
    {
        if (!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return null;
            if (movementEpoch is { } epoch && epoch != player.Actor.MovementEpoch) return new(false, player.Actor);
            if (ActorReserved(player)) return new(false, player.Actor) { DeferredByReservation = true };
            if (!scheduledSnapshots) UpdateActors();
            if (!player.Actor.IsAlive || elapsed < player.NativeFloatUntil || elapsed < player.ForcedMoveUntil
                || !MovementAllowed(player.CombatControls)) return new(false, player.Actor);
            if (requestedTarget is { } target && Finite(target))
            {
                var dx = target.X - position.X; var dy = target.Y - position.Y;
                var length = MathF.Sqrt(dx * dx + dy * dy);
                if (length > 0 && float.IsFinite(length)) player.FacingDirection = new(dx / length, dy / length);
            }
            if (player.Actor.Position != position)
            {
                InterruptGather(lease.ActorId);
                if (playerTargetSkills.TryGetValue(lease, out var keeping) && keeping.Plan.Profile.KeepingInterval is not null)
                    CancelPlayerTargetSkill(lease, "skill-keeping-interrupted-by-native-movement");
                if (playerTargetSkills.TryGetValue(lease, out var skill) && !skill.ActionStarted)
                    CancelPlayerTargetSkill(lease, "skill-preparation-interrupted-by-native-movement");
                player.Actor = player.Actor with { Position = position, IsSitting = false };
                version++;
                if (!scheduledSnapshots) UpdateActors();
            }
            return new(true, player.Actor);
        }
    }

    public bool UnregisterPlayer(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || HasMapSourceObservation(player)) return false;
            UpdateActors();
            RetirePlayerHealth(player);
            RemoveEidolon(player);
            skillSourceChanges.Remove(lease);
            actors[lease.ActorId].BuffAttributes?.Retire();
            playerGathering.Remove(lease);
            CancelPlayerTargetSkill(lease);
            RetireVictimFloatTrajectory(player, "owner-detached", publish: false);
            RetirePlayerTargetSelectionOwnerCore(lease);
            actors.Remove(lease.ActorId);
            RemoveDepartedCombatEffectOwner(new(lease.ActorId, lease.Token));
            chatPlayers.TryRemove(lease.ActorId, out _);
            DiscardDurablePlayerPublication(lease);
            preparedPlayerEvents.Remove(lease); producedPlayerEvents.Remove(lease); RetireMapSceneEventProduction(lease);
            version++;
            UpdateActors();
        }
        return true;
    }

    // Connection teardown must release only its own lease even when the world
    // clock or actor update is faulted. Normal unregister keeps its update semantics.
    public bool DetachPlayer(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || HasMapSourceObservation(player)) return false;
            // Freeze this incarnation before detaching. Hosting queues its final
            // save after the scene lease has been released.
            RetirePlayerHealth(player);
            RemoveEidolon(player);
            skillSourceChanges.Remove(lease);
            actors[lease.ActorId].BuffAttributes?.Retire();
            playerGathering.Remove(lease);
            CancelPlayerTargetSkill(lease);
            RetireVictimFloatTrajectory(player, "owner-detached", publish: false);
            RetirePlayerTargetSelectionOwnerCore(lease);
            actors.Remove(lease.ActorId);
            RemoveDepartedCombatEffectOwner(new(lease.ActorId, lease.Token));
            chatPlayers.TryRemove(lease.ActorId, out _);
            DiscardDurablePlayerPublication(lease);
            preparedPlayerEvents.Remove(lease); producedPlayerEvents.Remove(lease); RetireMapSceneEventProduction(lease);
            version++;
            return true;
        }
    }

    internal void StopPlayerActions(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            playerOrdinaryAttacks.Remove(lease); CancelPlayerTargetSkill(lease); InterruptGather(lease.ActorId);
        }
    }

    // Modern Map owns a scheduled world loop. Its observers must not multiply
    // full AI/effect advancement by the number of connections and RPC reads.
    // Legacy standalone worlds retain their existing on-demand clock contract.
    public void UseScheduledSnapshots()
    { lock (gate) scheduledSnapshots = true; }

    // A role operation needs its exact leased immutable actor and scene clock,
    // not every actor, event log, Buff and patrol image in the shared scene.
    // Modern Map consumes the scheduled turn; legacy standalone worlds keep
    // their existing on-demand advancement contract.
    public bool TryReadPlayerState(ScenePlayerLease lease,
        [NotNullWhen(true)] out SharedSceneActor? player, out TimeSpan sceneElapsed)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); player = null; sceneElapsed = elapsed;
            if (!TryPlayer(lease, out var entry)) return false;
            if (!scheduledSnapshots) UpdateActors();
            player = entry.Actor; sceneElapsed = elapsed; return true;
        }
    }

    public bool IsPublishedActorAlive(ScenePlayerLease observer, uint actorId)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(observer, out _)) return false;
            if (!scheduledSnapshots) UpdateActors();
            return actors.TryGetValue(actorId, out var entry) && PublishedActor(entry) is { IsAlive: true };
        }
    }

    public TimeSpan ReadSceneElapsed()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots) UpdateActors();
            return elapsed;
        }
    }

    public SharedSceneSnapshot Snapshot()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots) UpdateActors();
            return CreateSnapshot();
        }
    }

    public bool TrySnapshot(ScenePlayerLease lease, [NotNullWhen(true)] out SharedSceneObservation? observation)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            observation = null;
            if (!TryPlayer(lease, out var player)) return false;
            if (!scheduledSnapshots) UpdateActors();
            observation = new(CreateSnapshot(), player.Actor)
            {
                InCombat = ActorClockReserved(player) ? null : PlayerInCombat(lease)
            };
            return true;
        }
    }

    // Modern Map reads its last scheduled image; standalone worlds retain
    // on-demand advancement. Neither path executes attack cuts or storage.
    public bool TryGetPlayerMenuExitState(ScenePlayerLease lease,
        [NotNullWhen(true)] out ScenePlayerMenuExitState? state)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            state = null;
            if (!TryPlayer(lease, out var player)) return false;
            if (!scheduledSnapshots && !SceneMemoryProfileCommit.IsActive) UpdateActors();
            // Gathering and friendly/self casts continue to block menu exit;
            // their busy state does not produce native enter-combat UI.
            state = new(elapsed, player.Actor.IsAlive, PlayerInCombat(lease)
                || playerGathering.ContainsKey(lease) || playerTargetSkills.ContainsKey(lease));
            return true;
        }
    }

    // The GM override belongs to the exact login lease, not a saved profile or numeric actor ID.
    public bool TrySetPlayerGodMode(ScenePlayerLease lease, bool? enabled, out bool isEnabled)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            isEnabled = false;
            if (!TryPlayer(lease, out var player)) return false;
            isEnabled = enabled ?? !player.Actor.GmGodMode;
            if (player.Actor.GmGodMode != isEnabled)
            {
                player.Actor = player.Actor with { GmGodMode = isEnabled };
                version++;
            }
            return true;
        }
    }

    // Durable callbacks commit their validated transaction before returning.
    // memoryOnly callbacks admit a pure role mutation and never perform storage I/O;
    // their bounded persistence worker owns saving, while this gate owns live HP.
    // It may only use CaptureCommittedPlayerEnchants/PlayerBuffRemoval for a read-only snapshot/capability;
    // no other scene API or transport is allowed. Validate/construct the result
    // before committing, then return it without throwing; commit-then-throw is unsupported.
    public bool TryCommitPlayerHealth<T>(ScenePlayerLease lease,
        Func<SharedSceneActor, ScenePersistedHealth<T>> persist,
        [NotNullWhen(true)] out SceneHealthCommit<T>? commit, IReadOnlyList<uint>? removeCombatEffects = null,
        bool memoryOnly = false)
    {
        ArgumentNullException.ThrowIfNull(persist);
        if (!memoryOnly)
            return TryCommitPlayerDurableState(lease, (actor, _) => persist(actor), out commit, removeCombatEffects);
        lock (gate)
        {
            RequireNoHealthTransaction();
            commit = null;
            if (PlayerResourcesPending(lease) || !TryPlayer(lease, out var player)) return false;
            UpdateActors();
            if (!PersistPlayerHealthWithBuffRemoval(player, lease, persist, removeCombatEffects, out var persisted)) return false;
            // Storage owns validation before committing. Invalid callback results are rejected, not silently clamped.
            if (persisted is null || persisted.MaxHp == 0)
                throw new InvalidDataException("A committed health result must contain valid maximum HP.");
            ApplyCommittedProfile(player, persisted.CommittedProfile, persisted.CurrentHp, persisted.MaxHp);
            var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : persisted.MaxHp;
            var change = CommitHealth(player, Math.Min(persisted.CurrentHp, maximum), maximum, null);
            UpdateActors();
            commit = new(persisted.Result, change);
            return true;
        }
    }

    // Growth persistence runs outside the scene. Recompose temporary attributes
    // at publication time; never checkpoint or acknowledge an old saved HP here.
    internal bool TryApplyCommittedGrowth(ScenePlayerLease lease,
        Func<float, CharacterInitialProfile> project, out CharacterInitialProfile? applied, out SceneHealthChange? change)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); applied = null; change = null;
            if (!TryPlayer(lease, out var player)) return false;
            UpdateActors();
            var percent = playerFury.TryGetValue(lease, out var owner) ? owner.CommittedAttackPercent : 0;
            var proposed = project(percent);
            if (proposed.MaxHp == 0 || proposed.Level < player.Actor.Level)
                throw new InvalidDataException("Committed growth is invalid or older than the live character.");
            var leveledUp = proposed.Level > player.Actor.Level;
            var hp = player.Actor.CurrentHp;
            proposed = proposed with { CurrentHp = Math.Min(hp, proposed.MaxHp) };
            ApplyCommittedProfile(player, proposed, proposed.CurrentHp, proposed.MaxHp);
            var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : proposed.MaxHp;
            var current = CharacterGrowthProcessor.HealthAfterGrowth(hp, maximum, leveledUp, runtimeDetached: false);
            change = CommitHealth(player, current, maximum, null);
            applied = proposed with { CurrentHp = current };
            UpdateActors();
            return true;
        }
    }

    private void ApplyCommittedProfile(Entry player, CharacterInitialProfile? profile, uint hp, uint maxHp,
        bool attributesPrepared = false)
    {
        if (profile is null) return; // An HP-only transaction preserves the existing cache.
        if (profile.Level == 0 || profile.CurrentHp != hp || profile.MaxHp != maxHp)
            throw new InvalidDataException("A committed profile must match the health result and have a positive level.");
        // A profile receipt rebuilds attributes; live HP and its exit snapshot
        // stay owned by the scene, never by the stored profile's HP baseline.
        player.Actor = player.Actor with { CommittedMaxHp = maxHp };
        PlayerCombatCacheSnapshot.TryCreate(profile, out var cache);
        PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offensiveCache);
        SynchronizePlayerFuryProfile(player, profile);
        if (profile.AttributeBuildPlan is { } plan && player.OwnsAttributeCore)
        {
            if (!attributesPrepared) plan.Publish(player.AttributeFactory!);
            player.AttributeBuildPlan = plan;
        }
        var combatChanged = player.Actor.Level != profile.Level || player.Actor.CombatCache != cache;
        var offensiveChanged = player.Actor.Level != profile.Level || player.Actor.OffensiveCache != offensiveCache;
        if (!combatChanged && !offensiveChanged && player.Actor.MaxHp == maxHp)
        {
            RefreshPlayerAttributeSnapshot(player);
            return;
        }
        player.Actor = player.Actor with
        {
            Level = profile.Level,
            CombatCache = cache,
            CombatCacheRevision = combatChanged ? checked(player.Actor.CombatCacheRevision + 1) : player.Actor.CombatCacheRevision,
            OffensiveCache = offensiveCache,
            OffensiveCacheRevision = offensiveChanged ? checked(player.Actor.OffensiveCacheRevision + 1) : player.Actor.OffensiveCacheRevision,
            Attributes = PlayerBattleAttributeSnapshot.FromCore(player.Actor.ActorId,
                checked((player.Actor.Attributes?.Revision ?? 0) + 1),
                PlayerCombatAttributeCore.FromCaches(profile.Level, maxHp, offensiveCache, cache), player.Actor.Attributes?.Generation)
        };
        if (!attributesPrepared)
            RefreshOwnedAttributeCore(player,
                PlayerCombatAttributeCore.FromCaches(profile.Level, maxHp, offensiveCache, cache));
        RefreshPlayerAttributeSnapshot(player);
        version++;
    }

    // Internal business entry only: amounts/range come from server definitions or calculations, not a client packet.
    // Player-vs-player faction rules, biology stats and wire combat requests are not inferred here.
    public SceneDamageResult TryDamage(ScenePlayerLease source, uint targetId,
        uint serverCalculatedDamage, float serverRange, bool useNativeFloatRange = false)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(source, out var player)) return new(SceneDamageError.StaleSource, null);
            if (!player.Actor.IsAlive) return new(SceneDamageError.SourceDead, null);
            if (!float.IsFinite(serverRange) || serverRange < 0) return new(SceneDamageError.InvalidRange, null);
            if (!actors.TryGetValue(targetId, out var target)) return new(SceneDamageError.UnknownTarget, null);
            if (target.Actor.Kind != SceneActorKind.Biology || !target.Actor.IsOffensiveTarget)
                return new(SceneDamageError.TargetNotOffensive, null);
            if (!target.Actor.IsAlive) return new(SceneDamageError.TargetDead, null);
            UpdateActors();
            if (target.IsMovingInvulnerable) return new(SceneDamageError.TargetNotOffensive, null);
            if (useNativeFloatRange
                ? !CandidateFuryAreaTargetPolicy.WithinRadius(player.Actor.Position, target.Actor.Position, serverRange)
                : LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, target.Actor.Position)
                    > (double)serverRange * serverRange)
                return new(SceneDamageError.OutOfRange, null);
            CandidateEffectBatchProposal? shieldProposal = null;
            if (DamageTransferParticipantsBlocked(target)) return new(SceneDamageError.ParticipantReserved, null);
            var damage = PrepareCombatDamage(target, serverCalculatedDamage, ref shieldProposal, new(new(source.ActorId, source.Token)));
            if (!TryReserveRewardDeaths([(targetId, damage.CurrentHp, source.ActorId)], out var rewardReservation))
                return new(SceneDamageError.RewardBackpressure, null);
            using var rewardScope = rewardReservation;
            SceneHealthChange? change = null;
            if (!TryCommitPreparedDamage(shieldProposal, () => change = CommitHealth(target, damage.CurrentHp, target.Actor.MaxHp,
                source.ActorId, resolvedIncomingDamage: damage.PreparedDamage, healthResolution: damage.Resolution),
                rewardHealth: [(targetId, damage.CurrentHp, source.ActorId)]))
                return new(SceneDamageError.TargetNotOffensive, null);
            // Explicit local threat policy: actual committed damage, not the unimplemented
            // V15 AddHateFormula. No relation is created by visibility or zero damage.
            if (change!.ActualDamage > 0 && target.Actor.IsAlive && target.Ai is not null)
            {
                var identity = new SceneOrdinaryAiTargetIdentity(source.ActorId, source.Token);
                AddCombatThreat(target, identity, change.ActualDamage);
                UpdateActors();
            }
            return new(null, change);
        }
    }

    private SceneHealthChange CommitHealth(Entry entry, uint hp, uint maxHp, uint? killer, bool triggerEquipment = true,
        uint? resolvedIncomingDamage = null, CandidateEffectHealthResolution? healthResolution = null,
        [System.Runtime.CompilerServices.CallerMemberName] string origin = "")
    {
        if (!installingJointHealth && jointHealthReceipts is not null && healthResolution is { } prepared)
        {
            if (!jointHealthReceipts.TryGetValue(prepared.StepId, out var committed) || committed.ActorId != entry.Actor.ActorId)
                throw new InvalidDataException("joint-health-receipt-does-not-match-original-step");
            return committed;
        }
        if (entry.Actor.Kind == SceneActorKind.Biology && DeferReservedTargetHealth(entry, hp, maxHp, killer) is { } deferred)
            return deferred;
        if (entry.Actor.Kind == SceneActorKind.Player && entry.AttributeBuildPlan is not null
            && entry.Actor.Attributes?.Core is { } compiled)
        {
            maxHp = compiled.MaxHp;
            hp = Math.Min(hp, maxHp);
        }
        var before = entry.Actor.CurrentHp;
        if (before > 0 && killer is { } combatSource && combatSource != entry.Actor.ActorId
            && (hp < before || resolvedIncomingDamage.HasValue)
            && actors.TryGetValue(combatSource, out var combatAttacker)
            && entry.Placement?.Gatherable != true && combatAttacker.Placement?.Gatherable != true)
        {
            // After deferred/joint-health qualification, only an actual
            // committed hostile cut extends the shared grace period. This
            // also covers absorbed cuts, periodic damage and owned summons.
            MarkCombatActivity(entry);
            MarkCombatActivity(combatAttacker);
        }
        if (hp == 0) entry.CombatUntil = TimeSpan.Zero;
        if (entry.Actor.Kind == SceneActorKind.Player && hp < before) InterruptGather(entry.Actor.ActorId);
        // Local ownership candidate: first committed damaging player, retained
        // through later hits. Capture durable character identity before death.
        if (entry.Actor.Kind == SceneActorKind.Biology && hp < before && entry.RewardOwnerCharacterId is null
            && killer is { } attacker && actors.TryGetValue(attacker, out var source)
            && source.Actor.Kind == SceneActorKind.Player)
            entry.RewardOwnerCharacterId = source.CharacterId;
        SceneDeathEvent? death = null;
        if (before != hp || entry.Actor.MaxHp != maxHp)
        {
            bool maximumChanged = entry.Actor.MaxHp != maxHp;
            entry.Actor = entry.Actor with
            {
                CurrentHp = hp,
                MaxHp = maxHp,
                Attributes = entry.Actor.Kind == SceneActorKind.Player && entry.Actor.Attributes?.Core?.MaxHp != maxHp
                    ? PlayerBattleAttributeSnapshot.FromCore(entry.Actor.ActorId, checked((entry.Actor.Attributes?.Revision ?? 0) + 1),
                        PlayerCombatAttributeCore.FromCaches(entry.Actor.Level, maxHp, entry.Actor.OffensiveCache, entry.Actor.CombatCache),
                        entry.Actor.Attributes?.Generation)
                    : entry.Actor.Attributes,
                PatrolMotion = hp == 0 && entry.Actor.PatrolMotion is { } motion
                    ? motion with { IsMoving = false } : entry.Actor.PatrolMotion
            };
            if (maximumChanged && entry.Actor.Kind == SceneActorKind.Player)
                RefreshOwnedAttributeCore(entry, PlayerCombatAttributeCore.FromCaches(entry.Actor.Level, maxHp,
                    entry.Actor.OffensiveCache, entry.Actor.CombatCache));
            version++;
            if (before > 0 && hp == 0) death = new(++deathSequence, entry.Actor.ActorId, killer);
            if (death is not null)
                deadBuffOwners.Add(new(entry.Actor.ActorId, entry.Token ?? entry.Incarnation));
            entry.Actor = entry.Actor with { Death = hp > 0 ? null : death ?? entry.Actor.Death };
            if (hp == 0 && entry.Ai is { } ai)
            {
                ai.Advance(ActorAge(entry), false, null);
                entry.Threats.Clear();
                entry.Actor = entry.Actor with { PatrolMotion = ai.Motion, AiState = ai.State };
            }
            if (hp == 0) { entry.PendingAttack = null; CancelMonsterSkill(entry); }
            if (death is not null && entry.Actor.Kind == SceneActorKind.Biology)
            {
                RecordBiologyDeath(entry, death);
                QueueBiologyKillEffects(entry, death);
            }
        }
        if (entry.Actor.Kind == SceneActorKind.Player)
            entry.CombatAuthority?.HealthChanged?.Invoke(entry.Actor);
        if (triggerEquipment) QueueEquipmentHit(entry, killer, before, hp);
        if (entry.Actor.Kind == SceneActorKind.Biology && hp > before)
            Console.WriteLine($"[{DateTimeOffset.Now:O}] biology recovery committed: actor=0x{entry.Actor.ActorId:X8}/{entry.Incarnation:N}, "
                + $"before={before}, after={hp}, maximum={maxHp}, actualHealing={hp - before}, origin={origin}, "
                + $"elapsed={elapsed}, phase={entry.Ai?.State.Phase.ToString() ?? "none"}, "
                + $"returns={entry.Ai?.State.ReturnCompletions.ToString() ?? "none"}, step={healthResolution?.StepId.ToString() ?? "none"}, version={version}");
        return new(entry.Actor.ActorId, before, hp, maxHp,
            before > hp ? before - hp : 0, hp > before ? hp - before : 0, version, death)
        { ResolvedIncomingDamage = resolvedIncomingDamage };
    }

    private bool TryPlayer(ScenePlayerLease lease, [NotNullWhen(true)] out Entry? player)
    {
        player = null;
        if (!actors.TryGetValue(lease.ActorId, out var entry) || entry.Actor.Kind != SceneActorKind.Player
            || entry.Token != lease.Token) return false;
        player = entry;
        return true;
    }

    private void UpdateActorsCore()
    {
        var now = timeProvider.GetElapsedTime(epoch, timeProvider.GetTimestamp());
        if (now < elapsed || now < TimeSpan.Zero)
            throw new InvalidOperationException("The shared scene clock must be monotonic.");
        elapsed = now;
        PruneSceneCharms();
        PrunePlayerSkillRepeatWindows();
        AdvancePlayerHolySword();
        AdvancePlayerSkillChargeCleanups();
        AdvancePlayerSkillTransientEffectCleanups();
        PrunePlayerSelectedTargetsCore();
        AdvancePlayerShuriken();
        AdvanceBiologyMovementExpiry(epochUtc + elapsed);
        AdvanceWorldEffects();
        AdvanceScriptWorldVisuals();
        ClearDeadCombatBuffAttributes();
        AdvanceCombatEffectRuntimes();
        AdvanceEquipmentEvents();
        AdvanceAreaChildEffects();
        RetryDurablePlayerPublications();
        RetryTargetHealthReplays();
        AdvanceLinkedFields();
        AdvanceActivities();
        var changed = false;
        foreach (var entry in actors.Values.ToArray())
        {
            if (ActorClockReserved(entry)) continue;
            if (elapsed >= entry.GeneratorActionUntil) entry.GeneratorActionInvincible = false;
            if (entry.Actor.Kind == SceneActorKind.Player) RefreshPlayerAttributeSnapshot(entry);
            AdvanceGeneratorPatrolEvents(entry);
            SetActorMovementBlocked(entry, !MovementAllowed(entry.CombatControls) || elapsed < entry.GeneratorActionUntil
                || scriptedNpcCombat.GetValueOrDefault(entry.Incarnation)?.Cast is not null);
            if (entry.Ai is { } ai)
            {
                var returnsBefore = ai.State.ReturnCompletions;
                var target = SelectEnemy(entry, ai.State.TargetIdentity);
                if (target is not null && (ai.State.Phase is SceneOrdinaryAiPhase.Roam or SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution)
                    && ai.State.TargetIdentity != target.Identity)
                    ai.Engage(ActorAge(entry), target);
                if (target is not null && entry.Actor.IsAlive && ai.State.TargetIdentity == target.Identity
                    && ai.State.Phase is SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution
                    && generatorCombatStarted.Add(entry.Incarnation))
                    if (generatorFirstCombatProduced.Add(entry.Incarnation)) ProduceGeneratorEvent(entry, 27);
                ai.Advance(ActorAge(entry), entry.Actor.IsAlive, target);
                if (target is not null && entry.Actor.IsAlive && !entry.IsMovingInvulnerable
                    && entry.MonsterSkill is null && entry.PendingAttack is null && !scriptedNpcMelee.ContainsKey(entry.Incarnation))
                    ai.TryKeepDistance(ActorAge(entry), target, combatRandom, sceneCollision, sceneCollisionIssue,
                        100f * entry.Actor.CurrentHp / entry.Actor.MaxHp);
                if (entry.MonsterSkill is { } cast
                    && (!MonsterCanCast(entry) || !TryPlayer(cast.Target, out var victim) || !victim.Actor.IsAlive))
                    CancelMonsterSkill(entry);
                InvalidateOrdinaryAttack(entry);
                if (ai.State.ReturnCompletions > returnsBefore)
                {
                    if (generatorCombatStarted.Remove(entry.Incarnation)) ProduceGeneratorEvent(entry, 12);
                    entry.Threats.Clear();
                    entry.RewardOwnerCharacterId = null;
                    // V15 Return recovery is a candidate business rule. Restore only the
                    // current shared HP baseline; dynamic attributes/BloodArmor are unmapped.
                    if (entry.Actor.Kind == SceneActorKind.Biology && entry.Actor.IsAlive
                        && !ai.Profile.CandidateFlags.SkipReturnRecovery)
                        CommitHealth(entry, entry.Actor.MaxHp, entry.Actor.MaxHp, null);
                }
                if (ai.Position == entry.Actor.Position && ai.Motion == entry.Actor.PatrolMotion && ai.State == entry.Actor.AiState) continue;
                entry.Actor = entry.Actor with { Position = ai.Position, PatrolMotion = ai.Motion, AiState = ai.State };
                changed = true;
            }
            else if (entry.Patrol is { } patrol && entry.Actor.IsAlive)
            {
                patrol.Advance(ActorAge(entry));
                if (patrol.Position == entry.Actor.Position && patrol.Motion == entry.Actor.PatrolMotion) continue;
                entry.Actor = entry.Actor with { Position = patrol.Position, PatrolMotion = patrol.Motion };
                changed = true;
            }
        }
        if (changed) version++;
        AdvanceGeneratorLifetimes();
        AdvanceBiologyCleanup();
        AdvanceGenerators();
        AdvanceMountLifecycles();
        AdvancePlayerNaturalRecovery();
        AdvanceGeneratorEventProducers();
        foreach (var entry in actors.Values) AdvanceGeneratorPatrolEvents(entry);
    }

    private TimeSpan ActorAge(Entry entry) => elapsed - entry.BornAt;

    private SceneOrdinaryAiTarget? SelectEnemy(Entry owner, SceneOrdinaryAiTargetIdentity? current)
    {
        if (TrySelectCharmedEnemy(owner, out var charmTarget)) return charmTarget;
        // Exact effect-instance ownership supplies expiry, dispel, source death
        // and replacement cleanup without an independent taunt timer.
        for (var index = owner.ForcedTargets.Count - 1; index >= 0; index--)
        {
            var forced = owner.ForcedTargets[index];
            if (!TryControlOwner(forced.Target, out var target) || !target!.Actor.IsAlive
                || mapRetiringPlayers.Contains(new(forced.Target.ActorId, forced.Target.Incarnation))
                || !forced.Runtime.RegisteredOwners.Contains(forced.Owner)
                || !forced.Runtime.Snapshot(forced.Owner).Any(effect => effect.InstanceId == forced.Instance
                    && (effect.ExpiresAt is null || effect.ExpiresAt > elapsed)))
            { owner.ForcedTargets.RemoveAt(index); continue; }
            return new(new(forced.Target.ActorId, forced.Target.Incarnation), target.Actor.Position,
                target.Actor.Kind == SceneActorKind.Player ? policy.PlayerAiRadius : target.Placement?.BodyRadius ?? 0);
        }
        SceneOrdinaryAiTarget? selected = null;
        var maximum = 0f;
        foreach (var identity in owner.Threats.Keys.ToArray())
        {
            if (!actors.TryGetValue(identity.ActorId, out var candidate)
                || !(candidate.Actor.Kind == SceneActorKind.Player && candidate.Token == identity.LeaseToken
                    || candidate.Actor.Kind == SceneActorKind.Biology && candidate != owner
                        && candidate.Incarnation == identity.LeaseToken)
                || !candidate.Actor.IsAlive || mapRetiringPlayers.Contains(new(identity.ActorId, identity.LeaseToken)))
            {
                owner.Threats.Remove(identity);
                continue;
            }
            if (identity != current) continue;
            selected = new(identity, candidate.Actor.Position, candidate.Actor.Kind == SceneActorKind.Player ? policy.PlayerAiRadius : candidate.Placement?.BodyRadius ?? 0);
            maximum = owner.Threats[identity];
        }
        // V15 Think uses current raw hate as the hysteresis baseline, with strict >
        // replacement and XY distance-square2 weights. Source amounts above remain local.
        foreach (var (identity, hate) in owner.Threats.OrderBy(pair => pair.Key.ActorId))
        {
            var candidate = actors[identity.ActorId];
            var weight = LocalScenePatrolPosition.DistanceSquared(owner.Actor.Position, candidate.Actor.Position) < 2 ? 1.1f : 1.3f;
            var adjusted = (float)hate / weight;
            if (adjusted <= maximum) continue;
            selected = new(identity, candidate.Actor.Position, candidate.Actor.Kind == SceneActorKind.Player ? policy.PlayerAiRadius : candidate.Placement?.BodyRadius ?? 0);
            maximum = adjusted;
        }
        return selected;
    }

    private SharedSceneActor? PublishedActor(Entry entry)
    {
        var entity = Entity(entry);
        return mapBusinessUnpublishedBirths.Contains(entity) ? null : mapBeforeImages.GetValueOrDefault(entity, entry.Actor);
    }

    private SharedSceneSnapshot CreateSnapshot() => new(elapsed, version,
        Array.AsReadOnly(actors.Values.Select(PublishedActor).Where(actor => actor is not null).Select(actor => actor!)
            .OrderBy(actor => actor.ActorId).ToArray()),
        Array.AsReadOnly(retiredBiology.Values.OrderBy(actor => actor.ActorId).ToArray()),
        combatEventSnapshot.Read(combatEvents, combatSequence), combatSequence,
        playerOrdinaryEventSnapshot.Read(playerOrdinaryEvents, playerOrdinarySequence), playerOrdinarySequence,
        playerSkillEventSnapshot.Read(playerSkillEvents, playerSkillSequence), playerSkillSequence,
        playerEffectDamageEventSnapshot.Read(playerEffectDamageEvents, playerEffectDamageSequence), playerEffectDamageSequence,
        playerFuryEventSnapshot.Read(playerFuryEvents, playerFurySequence), playerFurySequence, CurrentPlayerFurySnapshots(),
        Array.AsReadOnly(actors.Values.Where(entry => !mapBusinessUnpublishedBirths.Contains(Entity(entry))
            && (entry.Ai?.PatrolState is not null || entry.Patrol is not null))
            .OrderBy(entry => entry.Actor.ActorId).Select(entry => new SceneActorPatrolSnapshot(entry.Actor.ActorId,
                entry.Incarnation, entry.Ai?.PatrolState ?? entry.Patrol!.State,
                entry.Ai?.PendingPatrolEvents ?? entry.Patrol!.PendingEvents)).ToArray()))
    {
        BiologyDeaths = Array.AsReadOnly(biologyDeaths.Values.OrderBy(d => d.Death.Sequence).ToArray()),
        CombatBuffs = CurrentCombatBuffSnapshot(),
        CombatAttributes = CurrentCombatAttributeSnapshot(),
        GeneratorActions = generatorActionSnapshot.Read(generatorActions, generatorActionSequence),
        LastGeneratorActionSequence = generatorActionSequence,
        GeneratorActionOwners = actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology
            && !mapBusinessUnpublishedBirths.Contains(Entity(e))).ToDictionary(e => e.Actor.ActorId, e => e.Incarnation),
        MonsterSkillEvents = monsterSkillEventSnapshot.Read(monsterSkillEvents, monsterSkillSequence),
        LastMonsterSkillSequence = monsterSkillSequence,
        WorldEffectEvents = worldEffectEventSnapshot.Read(worldEffectEvents, worldEffectSequence),
        LastWorldEffectSequence = worldEffectSequence,
        ScriptWorldVisuals = scriptWorldVisuals.Values.OrderBy(value => value.Revision).ToArray(),
        GroundFields = ReadGroundFieldPresentations(),
        PlayerHolySword = Array.AsReadOnly(playerHolySword.Select(p => new ScenePlayerHolySwordSnapshot(p.Key, p.Value.Value)).ToArray()),
        PlayerShuriken = Array.AsReadOnly(playerShuriken.Select(p => new ScenePlayerShurikenSnapshot(p.Key, p.Value.Energy)).ToArray()),
        PlayerProfessions = ReadProfessionResources(),
        PlayerSkillCooldownPublications = ReadPlayerSkillCooldownPublications(),
        ActiveAirMotions = ReadActiveAirMotions(),
        HealthLimitChanges = Array.AsReadOnly(healthLimitSnapshot.Read(healthLimitChanges, healthLimitSequence)
            .Where(change => !mapBeforeImages.ContainsKey(change.Owner) && !mapBusinessUnpublishedBirths.Contains(change.Owner)).ToArray())
    };

    // Qualifications may read inventory, but must not mutate or reenter the
    // world. A read failure propagates before any combat phase is consumed.
    private bool EvaluateCombatQualification(Func<bool>? qualification)
    {
        if (qualification is null) return true;
        if (!OwnsPreparedMemoryPreflight()) RequireNoHealthTransaction();
        else if (healthTransactionInProgress)
            throw new InvalidOperationException("A combat qualification cannot reenter the shared scene.");
        healthTransactionInProgress = true;
        try { return qualification(); }
        finally { healthTransactionInProgress = false; }
    }

    private void RequireNoHealthTransaction()
    {
        if (healthTransactionInProgress || resourceCallbackThreads.ContainsKey(Environment.CurrentManagedThreadId))
            throw new InvalidOperationException("A persistence callback cannot reenter the shared scene.");
    }

    private static bool Finite(ScenePoint point) => float.IsFinite(point.X) && float.IsFinite(point.Y);

    private static void ValidatePolicy(LocalScenePolicy value)
    {
        if (!float.IsFinite(value.SpawnRadius) || value.SpawnRadius <= 0
            || !float.IsFinite(value.DespawnRadius) || value.DespawnRadius < value.SpawnRadius
            || value.MaximumVisibleActors <= 0 || value.MaximumVisibleActors > 4096
            || !float.IsFinite(value.PatrolSpeed) || value.PatrolSpeed <= 0
            || !float.IsFinite(value.MovementEpsilon) || value.MovementEpsilon <= 0
            || value.TickMilliseconds is < 20 or > 10000
            || value.ReentryDelayMilliseconds is < 0 or > 60000
            || value.PatrolRestSeconds is < 0 or > 3600
            || value.SameGoalRestExtraSeconds is < 1 or > 3600
            || !float.IsFinite(value.PlayerAiRadius) || value.PlayerAiRadius < 0
            || value.BiologyDeathDelayMilliseconds is < 0 or > 60000
            || value.BossCorpseSeconds is < 1 or > 3600
            || value.AutomaticCombatTickMilliseconds is < 20 or > 1000
            || value.CombatExitDelayMilliseconds is < 0 or > 60000)
            throw new ArgumentOutOfRangeException(nameof(value));
    }
}
