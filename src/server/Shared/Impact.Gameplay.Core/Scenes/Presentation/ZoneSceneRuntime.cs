using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Collections.Frozen;
using System.Threading.Channels;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSceneRuntime : IAsyncDisposable
{
    private readonly Channel<bool> keepingRefresh = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.DropWrite,
        AllowSynchronousContinuations = false
    });

    private void SignalKeepingPresentation(ScenePlayerLease source)
    {
        if (source == observerLease) keepingRefresh.Writer.TryWrite(true);
    }

    private readonly LocalSceneState state;
    private readonly ZoneSceneDefinition scene;
    private readonly ScenePlayerLease observerLease;
    private readonly LocalScenePolicy policy;
    private readonly BuffStatePublisher buffPublisher;
    private readonly Func<uint, string?>? effectNames;
    private readonly Func<bool>? publicationAllowed;
    private readonly Dictionary<uint, ScenePoint> sentPositions = new();
    private readonly Dictionary<uint, CombatEffectEntity> sentActorIdentities = new();
    private IReadOnlySet<CombatEffectEntity> publishedActorInterest = FrozenSet<CombatEffectEntity>.Empty;
    private readonly Dictionary<uint, uint> sentHp = new();
    private readonly Dictionary<uint, uint> sentMaxHp = new();
    private readonly Dictionary<uint, long> sentMotionRevision = new();
    private readonly Dictionary<uint, long> sentMovementStopSequence = new();
    private readonly Dictionary<uint, float> sentSpeeds = new();
    private readonly HashSet<uint> sentMoving = new();
    private readonly Dictionary<uint, TimeSpan> sentDeathAt = new();
    private readonly HashSet<uint> pendingTerminalRemoval = new();
    private readonly SemaphoreSlim updateGate = new(1, 1);
    internal Action<SharedSceneSnapshot>? BeforeDeathPublication { get; set; }
    private CancellationTokenSource? shutdown;
    private Task? ticking;
    private bool disposed;
    private bool stoppingForMenuExit;
    private static readonly TimeSpan MenuExitDrainTimeout = TimeSpan.FromSeconds(3);
    private uint? sentPlayerHp;
    private IReadOnlyList<ushort> sentSceneSkillBar = [];
    private ushort? observedEidolonSlot;
    private long sentPlayerMovementStopSequence;
    private long combatCursor;
    private long monsterSkillCursor;
    private long worldEffectCursor;
    private long generatorActionCursor;
    private long playerOrdinaryCursor;
    private long playerSkillCursor;
    private long playerEffectDamageCursor;
    private long playerFuryCursor;
    private bool furyInitialized;
    private int sentFuryValue;
    private uint? sentFuryTierEffectId;
    private CharacterInitialProfile? sentFuryProfile;
    private readonly Dictionary<CombatEffectEntity, ushort> sentCombatAttributes = new();
    private float? sentOwnMovementSpeed;
    private PlayerBattleAttributeSnapshot? sentOwnPanelFrame;
    private readonly Dictionary<ushort, uint> sentOwnPanelValues = new();
    private readonly Dictionary<PlayerSkillModifierKey, int> sentOwnSkillModifiers = new();
    private readonly Func<PlayerBattleAttributeSnapshot, IReadOnlyDictionary<ushort, ushort>>? skillLevels;
    private IReadOnlyDictionary<ushort, ushort> sentOwnSkillLevels = new Dictionary<ushort, ushort>();
    private readonly Dictionary<uint, CombatEffectEntity> nativeCombatAttributeOwners = new();
    private readonly HashSet<CombatEffectEntity> retiredPeriodicSourceInterest = new();
    private readonly Func<uint, ItemDefinition?>? itemDefinitions;

    public int PlacementCount => scene.PlacementCount;
    public int SkippedPlacementCount => scene.SkippedPlacementCount;
    public int OffensiveTargetPlacementCount => scene.OffensiveTargetPlacementCount;
    public int DeferredPlacementCount => scene.DeferredPlacementCount;
    public int PatrolPlacementCount => scene.PatrolPlacementCount;
    public int TemplateHpFallbackPlacementCount => scene.World.TemplateHpFallbackPlacementCount;
    public int TemplateLevelFallbackPlacementCount => scene.World.TemplateLevelFallbackPlacementCount;

    public ZoneSceneRuntime(ZoneSceneDefinition scene, ScenePlayerLease observerLease,
        Func<byte>? nextBuffRevision = null, Func<uint, ItemDefinition?>? itemDefinitions = null,
        uint readyActorFlags = 0, BuffStatePublisher? buffPublisher = null,
        Func<uint, string?>? effectNames = null, Func<bool>? publicationAllowed = null,
        Func<PlayerBattleAttributeSnapshot, IReadOnlyDictionary<ushort, ushort>>? skillLevels = null)
    {
        this.scene = scene ?? throw new ArgumentNullException(nameof(scene));
        this.observerLease = observerLease;
        this.buffPublisher = buffPublisher ?? new(nextBuffRevision);
        this.itemDefinitions = itemDefinitions;
        this.effectNames = effectNames;
        this.publicationAllowed = publicationAllowed;
        this.skillLevels = skillLevels;
        playerAliveFlags = readyActorFlags & ~(ActorStatePackets.DeadActorFlag | ActorStatePackets.RidingFlag
            | ActorStatePackets.SittingFlag | ActorStatePackets.InCombatFlag);
        policy = scene.Policy;
        state = new LocalSceneState(observerLease.ActorId, policy);
        // ZoneSession sends this registered HP in the initial player packet.
        // A replacement lease must never inherit the previous connection baseline.
        if (scene.World.TrySnapshot(observerLease, out var initial))
        {
            sentPlayerHp = initial.Player.CurrentHp;
            combatCursor = initial.Scene.LastCombatSequence;
            monsterSkillCursor = initial.Scene.LastMonsterSkillSequence;
            worldEffectCursor = initial.Scene.LastWorldEffectSequence;
            generatorActionCursor = initial.Scene.LastGeneratorActionSequence;
            playerOrdinaryCursor = initial.Scene.LastPlayerOrdinarySequence;
            playerSkillCursor = initial.Scene.LastPlayerSkillSequence;
            playerEffectDamageCursor = initial.Scene.LastPlayerEffectDamageSequence;
            playerFuryCursor = initial.Scene.LastPlayerFurySequence;
            // Native location fields have a definition-owned lifetime; a late
            // connection must not restart existing fields for another full lifetime.
            sentGroundFields.UnionWith(initial.Scene.GroundFields.Select(field => field.Key));
        }
    }

    public static ZoneSceneDefinition CreateSharedScene(SceneMapData? map, TimeProvider? timeProvider = null,
        LocalScenePolicy? policy = null, ICandidateOrdinaryMeleeRandom? combatRandom = null,
        SceneActivityPolicy? activities = null, Func<SceneBiologyDefinition, SceneMonsterSkillProfile?>? monsterSkills = null,
        Func<LocalScenePolicy>? runtimePolicy = null, long instanceId = 0)
        => SceneDefinitionFactory.CreateSharedScene(map, timeProvider, policy, combatRandom, activities,
            monsterSkills, runtimePolicy, instanceId);

    public IReadOnlyList<SharedSceneActor> SpawnTemporaryBiology(SceneBiologyDefinition definition, int count,
        SceneMonsterSkillProfile? skills = null) => scene.SpawnTemporaryBiology(observerLease, definition, count, skills);

    public IReadOnlyDictionary<uint, SceneBiologyPlayerCombatProfile> CombatProfiles => scene.CombatProfiles;

    public float DespawnRadius => scene.RuntimePolicy.DespawnRadius;

    public async Task<bool> IsVisibleBiologyAsync(uint actorId, CancellationToken token)
    {
        await updateGate.WaitAsync(token);
        try { return !disposed && sentHp.ContainsKey(actorId); }
        finally { updateGate.Release(); }
    }

    public SceneBiologyDefinition? GetTemporaryDefinition(uint biologyId) => scene.GetTemporaryDefinition(biologyId);

    public void Observe(ScenePoint position)
    {
        scene.World.MovePlayer(observerLease, position);
    }

    public async Task<ScenePlayerMovementObservation?> ObserveMovementAsync(IGameConnection connection,
        MovementRequest movement, CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            if (disposed || stoppingForMenuExit) return null;
            var observation = scene.World.ObservePlayerMovement(observerLease, new(movement.SourceX, movement.SourceY),
                new(movement.TargetX, movement.TargetY), movement.Field28);
            if (observation is null) return null;
            var player = observation.Player;
            // Always drain the own-player pending counter with qualified XY.
            await connection.SendAsync(movement.Field28 != player.MovementEpoch
                ? MovementPackets.PositionReset(player.Position.X, player.Position.Y, player.MovementEpoch)
                : MovementPackets.PositionAcknowledgement(observerLease.ActorId, player.Position.X, player.Position.Y), cancellationToken);
            if ((!observation.Accepted && !observation.DeferredByReservation) || player.MovementStopSequence > sentPlayerMovementStopSequence)
            {
                await connection.SendAsync(SceneEntityPackets.Stop(observerLease.ActorId,
                    player.Position.X, player.Position.Y, player.MovementEpoch), cancellationToken);
                sentPlayerMovementStopSequence = player.MovementStopSequence;
            }
            return observation;
        }
        finally { updateGate.Release(); }
    }

    // Membership becomes interactable only after its spawn has been sent to this connection.
    public async Task<bool> IsVisibleAsync(uint actorId, CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            return !disposed && !stoppingForMenuExit && sentPositions.ContainsKey(actorId)
                && scene.World.IsPublishedActorAlive(observerLease, actorId);
        }
        finally { updateGate.Release(); }
    }

    // Capture only membership actually published to this connection. The
    // business reservation subsequently qualifies fresh world identities and
    // ranges; neither a cached Actor nor an unsent interest candidate is proof.
    public async Task<IReadOnlySet<uint>> CaptureVisibleActorIdsAsync(CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return disposed || stoppingForMenuExit ? new HashSet<uint>() : sentPositions.Keys.ToHashSet();
        }
        finally { updateGate.Release(); }
    }

    // Native selection may arrive while a successful birth/removal is still
    // publishing its world interest. Wait for that complete publication, then
    // pass its immutable identities to the world's fresh eligibility check.
    public async Task<IReadOnlySet<CombatEffectEntity>> CapturePublishedActorInterestAsync(
        CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return disposed || stoppingForMenuExit ? FrozenSet<CombatEffectEntity>.Empty
                : Volatile.Read(ref publishedActorInterest);
        }
        finally { updateGate.Release(); }
    }

    // Immutable membership contains only successful native births, with the
    // precise world identity captured before that send. Scene execution reads
    // this atomically without reentering the presentation/update lock.
    public IReadOnlySet<CombatEffectEntity> ReadPublishedActorInterest()
        => disposed || stoppingForMenuExit ? System.Collections.Frozen.FrozenSet<CombatEffectEntity>.Empty
            : Volatile.Read(ref publishedActorInterest);

    private void PublishActorInterest()
    {
        var published = disposed || stoppingForMenuExit ? FrozenSet<CombatEffectEntity>.Empty
            : sentActorIdentities.Values.ToFrozenSet();
        Volatile.Write(ref publishedActorInterest, published);
        scene.World.UpdatePlayerSelectedTargetInterest(observerLease, published);
    }

    // S9190 publishes absolute current HP. Serialize that notification with the
    // view's HP deltas and advance its sent baseline only after successful send.
    // The callback must not reenter this view (Refresh/IsVisible/etc.).
    internal async Task PublishLevelUpAsync(uint currentHp, Func<CancellationToken, Task> publish,
        CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            await publish(cancellationToken);
            sentPlayerHp = currentHp;
        }
        finally { updateGate.Release(); }
    }

    // The same view gate orders absolute level-up HP and later relative HP
    // updates. Enqueue must admit the complete group locally and must not wait
    // for a socket, storage, or reenter this view. Its Buff publisher may take
    // its own gate here, preserving RefreshAsync's view -> Buff gate order.
    public async Task EnqueueCommittedResultAsync(CharacterInitialProfile actualMapProfile, IReadOnlyList<byte[]> frames,
        Action<IReadOnlyList<byte[]>> enqueue, IReadOnlyList<ItemRecoveryTick>? recoveryTicks = null,
        PlayerBattleAttributeSnapshot? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(actualMapProfile);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(enqueue);
        if (actualMapProfile.Level == 0 || actualMapProfile.MaxHp == 0
            || actualMapProfile.CurrentHp > actualMapProfile.MaxHp)
            throw new InvalidDataException("Committed publication requires the final qualified Map health profile.");
        // Resolve names and prepare immutable presentation outside the view
        // gate. The values are actual capped Game/Map committed recovery, never
        // nominal potion strength or inferred positive HP differences.
        var recoveryFrames = new List<byte[]>();
        foreach (var tick in recoveryTicks ?? [])
        {
            var remaining = (ulong)tick.RestoredHp;
            while (remaining > 0)
            {
                var amount = (uint)Math.Min(remaining, int.MaxValue);
                recoveryFrames.Add(HealingPackets.HpRecovery(observerLease.ActorId, amount));
                remaining -= amount;
            }
            if (PlayerNotificationPublisher.PrepareRecovery(tick.EffectId, tick.RestoredHp, effectNames) is { } notification)
                recoveryFrames.Add(notification);
        }
        await updateGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var fixedFrames = new byte[frames.Count][];
            var ownsLevelUp = false;
            for (var index = 0; index < frames.Count; index++)
            {
                var original = frames[index] ?? throw new InvalidDataException("A committed native frame is missing.");
                if (CharacterExperiencePackets.TryNormalizeLevelUp(original, observerLease.ActorId,
                    actualMapProfile.Level, actualMapProfile.CurrentHp, out var normalized))
                { fixedFrames[index] = normalized!; ownsLevelUp = true; }
                else fixedFrames[index] = original.ToArray();
            }
            var ownsRecoveryHealth = recoveryTicks is { Count: > 0 };
            var group = new List<byte[]>();
            if (ownsRecoveryHealth && !ownsLevelUp)
            {
                var remaining = (long)actualMapProfile.CurrentHp - (sentPlayerHp
                    ?? throw new InvalidDataException("Recovery publication lacks its original registered HP baseline."));
                while (remaining != 0)
                {
                    var delta = (int)Math.Clamp(remaining, int.MinValue, int.MaxValue);
                    group.Add(ActorStatePackets.CurrentHpDelta(observerLease.ActorId, delta));
                    remaining -= delta;
                }
            }
            var publication = attributes is not null ? PrepareOwnAttributes(actualMapProfile, attributes, fixedFrames) : null;
            var trailingUiRefreshFrames = new List<byte[]>();
            foreach (var frame in fixedFrames)
            {
                if (publication is not null && frame.Length >= 2
                    && System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(frame) is
                        EquipmentPresetPackets.SwitchReplyMessage
                        or InventoryPackets.SlotUpdateMessage
                        or InventoryPackets.RemoveItemMessage
                        or InventoryPackets.MoveReplyMessage)
                    trailingUiRefreshFrames.Add(frame);
                else group.Add(frame);
            }
            group.AddRange(recoveryFrames);
            if (publication is not null) group.AddRange(publication.Frames);
            group.AddRange(trailingUiRefreshFrames);
            enqueue(group);
            if (publication is not null) AcceptOwnAttributes(attributes!, publication);
            // Failed local admission must leave the previous sent baseline.
            // Socket acknowledgement is deliberately outside this operation.
            if (ownsLevelUp || ownsRecoveryHealth) sentPlayerHp = actualMapProfile.CurrentHp;
        }
        finally { updateGate.Release(); }
    }

    public async Task StartAsync(IGameConnection connection, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (shutdown is not null) throw new InvalidOperationException("The scene runtime has already started.");
        shutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (!await RefreshAsync(connection, shutdown.Token)) return;
        scene.World.KeepingPresentationAvailable += SignalKeepingPresentation;
        ticking = Impact.Server.Runtime.CharacterCommandExecution.StartDetached(() => TickAsync(connection, shutdown.Token));
    }

    private async Task TickAsync(IGameConnection connection, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(scene.RuntimePolicy.TickMilliseconds));
        try
        {
            var scheduled = timer.WaitForNextTickAsync(cancellationToken).AsTask();
            var signaled = keepingRefresh.Reader.ReadAsync(cancellationToken).AsTask();
            while (true)
            {
                await Task.WhenAny(scheduled, signaled);
                var timed = scheduled.IsCompleted;
                var woken = signaled.IsCompleted;
                if (timed && !await scheduled) break;
                if (woken) await signaled;
                if (!await RefreshAsync(connection, cancellationToken)) break;
                if (timed)
                {
                    timer.Period = TimeSpan.FromMilliseconds(scene.RuntimePolicy.TickMilliseconds);
                    scheduled = timer.WaitForNextTickAsync(cancellationToken).AsTask();
                }
                if (woken) signaled = keepingRefresh.Reader.ReadAsync(cancellationToken).AsTask();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or SocketException)
        {
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local scene transport stopped: {error.GetType().Name}");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // This task owns observer presentation only. A failed view must
            // retire its original transport, not leave a connected client
            // receiving an incomplete scene or veto the owner's real final
            // capture forever when StopObserving joins this task.
            Console.Error.WriteLine($"[{DateTimeOffset.Now:O}] local scene observer failed: actor={observerLease.ActorId}; "
                + $"lease={observerLease.Token:N}; type={error.GetType().FullName}.{Environment.NewLine}{error.StackTrace}");
            connection.Abort(error);
        }
        finally { scene.World.KeepingPresentationAvailable -= SignalKeepingPresentation; }
    }

    public async Task<bool> RefreshAsync(IGameConnection connection, CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            if (stoppingForMenuExit) return false;
            var refreshPolicy = scene.RuntimePolicy;
            ObjectDisposedException.ThrowIf(disposed, this);
            if (publicationAllowed is not null && !publicationAllowed()) return true;
            if (!scene.World.TrySnapshot(observerLease, out var observation)) return false;
            var sceneBar = scene.World.ReadMapSceneSkillBar(observerLease);
            if (!sentSceneSkillBar.SequenceEqual(sceneBar))
            {
                await connection.SendAsync(SceneSkillBarPackets.State(sceneBar), cancellationToken);
                sentSceneSkillBar = sceneBar.ToArray();
            }
            RefreshBusinessPlayerInterest();
            // This lookup belongs only to this fresh publication observation.
            // Never reuse it for authority, later HP or a common before-image.
            var actorsById = observation.Scene.Actors.ToDictionary(actor => actor.ActorId);
            // Ordinary deaths are accepted in memory; terminal publication has
            // no local fsync barrier. Background saving owns durable completion.
            BeforeDeathPublication?.Invoke(observation.Scene);
            var own = new CombatEffectEntity(observerLease.ActorId, observerLease.Token);
            var worldJournal = observation.Scene.WorldEffectEvents;
            var worldHistoryLost = worldJournal.Count > 0 && worldEffectCursor < worldJournal[0].Sequence - 1;
            var pendingWorldMoves = (worldHistoryLost ? [] : worldJournal)
                .Where(item => item.Sequence > worldEffectCursor && item.FloatDuration is null && item.ScreenMessage is null && item.ActorPresentation is null && item.SpellPresentation is null && item.ScriptPresentation is null && item.ActorDialogue is null
                    && (item.Owner == own || sentPositions.ContainsKey(item.Owner.ActorId))
                    && (item.Source == own || sentPositions.ContainsKey(item.Source.ActorId))
                    && scene.World.OwnsWorldEffect(item))
                .Select(item => item.Owner.ActorId).ToHashSet();
            if (observation.Player.MovementStopSequence > sentPlayerMovementStopSequence)
            {
                if (!pendingWorldMoves.Contains(observerLease.ActorId))
                    await connection.SendAsync(SceneEntityPackets.Stop(observerLease.ActorId,
                        observation.Player.Position.X, observation.Player.Position.Y, observation.Player.MovementEpoch), cancellationToken);
                sentPlayerMovementStopSequence = observation.Player.MovementStopSequence;
            }
            await PublishPlayerFuryAsync(connection, observation.Scene, cancellationToken);
            await PublishPlayerSkillCooldownsAsync(connection, observation, cancellationToken);
            var tachi = observation.Scene.PlayerProfessions.SingleOrDefault(s => s.Lease == observerLease);
            if (tachi?.Resource.DualPistol is { Definition: not null } magazine
                && sentDualPistolRevision != magazine.Revision)
            {
                await connection.SendAsync(CharacterResourcePackets.DualPistol(magazine.Loaded,
                    magazine.FillElapsedSeconds(observation.Scene.Elapsed)), cancellationToken);
                sentDualPistolRevision = magazine.Revision;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 32768) != 0
                && sentResonanceRevision != tachi.Resource.Resonance.Revision)
            {
                await connection.SendAsync(CharacterResourcePackets.Resonance(tachi.Resource.Resonance.Notes), cancellationToken);
                sentResonanceRevision = tachi.Resource.Resonance.Revision;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 65536) != 0
                && sentDragonPuppetRevision != tachi.Resource.DragonPuppet.Revision)
            {
                var puppet = tachi.Resource.DragonPuppet;
                var wings = new[] { puppet.FirstWing, puppet.SecondWing }.Where(wing => wing != 0).ToArray();
                await connection.SendAsync(CharacterResourcePackets.DragonPuppet(wings, puppet.HammerEnergy, puppet.CannonEnergy), cancellationToken);
                sentDragonPuppetRevision = puppet.Revision;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 64) != 0
                && sentBookVoidRevision != tachi.Resource.BookVoid.Revision)
            {
                await connection.SendAsync(CharacterResourcePackets.BookVoid(tachi.Resource.BookVoid.Energy,
                    tachi.Resource.BookVoid.Skills), cancellationToken);
                sentBookVoidRevision = tachi.Resource.BookVoid.Revision;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 524288) != 0 && sentDestiny != tachi.Resource.DestinyPoints)
            {
                await connection.SendAsync(CharacterResourcePackets.Destiny(tachi.Resource.DestinyPoints), cancellationToken);
                sentDestiny = tachi.Resource.DestinyPoints;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 1024) != 0 && sentGrudgeValue != tachi.Resource.Grudge)
            {
                await connection.SendAsync(CharacterResourcePackets.Grudge(tachi.Resource.Grudge), cancellationToken);
                sentGrudgeValue = tachi.Resource.Grudge;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 262144) != 0 && sentDragonPower != tachi.Resource.DragonPower)
            {
                await connection.SendAsync(CharacterResourcePackets.DragonPower(tachi.Resource.DragonPower), cancellationToken);
                sentDragonPower = tachi.Resource.DragonPower;
            }
            if (tachi is not null && (tachi.Resource.ClassMask & 131072) != 0)
            {
                var consumed = sentBloodSoulSequence is { } prior && prior != tachi.Resource.BloodSoulConsumptionSequence;
                if (consumed) await connection.SendAsync(CharacterResourcePackets.BloodEnergy(-1), cancellationToken);
                if (consumed || sentBloodEnergy != tachi.Resource.BloodEnergy)
                    await connection.SendAsync(CharacterResourcePackets.BloodEnergy(tachi.Resource.BloodEnergy), cancellationToken);
                sentBloodEnergy = tachi.Resource.BloodEnergy;
                sentBloodSoulSequence = tachi.Resource.BloodSoulConsumptionSequence;
            }
            foreach (var form in observation.Scene.PlayerProfessions.Where(s => s.Lease == observerLease || sentPositions.ContainsKey(s.Lease.ActorId)))
            {
                if (sentProfessionForms.GetValueOrDefault(form.Lease) == form.Resource.Forms && sentProfessionForms.ContainsKey(form.Lease)) continue;
                await connection.SendAsync(ActorStatePackets.FormFlags(form.Lease.ActorId, form.Resource.Forms), cancellationToken);
                sentProfessionForms[form.Lease] = form.Resource.Forms;
            }
            var holy = observation.Scene.PlayerHolySword.SingleOrDefault(s => s.Lease == observerLease);
            var shuriken = observation.Scene.PlayerShuriken.SingleOrDefault(s => s.Lease == observerLease);
            if (shuriken is not null && sentShurikenEnergy != shuriken.Energy)
            {
                await connection.SendAsync(CharacterResourcePackets.Shuriken(shuriken.Energy), cancellationToken);
                sentShurikenEnergy = shuriken.Energy;
            }
            if (holy is not null && sentHolySwordValue != holy.Value)
            {
                await connection.SendAsync(CharacterResourcePackets.HolySword(holy.Value), cancellationToken);
                sentHolySwordValue = holy.Value;
            }
            var previouslyKnown = sentPositions.Keys.ToHashSet();
            // Consume the same published snapshot as AOI, never an installed
            // but unreleased common actor. Death cleanup needs no PG lease tick.
            var ownEidolon = observation.Scene.Actors.SingleOrDefault(actor => actor.IsEidolon
                && actor.OwnerActorId == observerLease.ActorId && actor.IsAlive);
            if (ownEidolon is null && observedEidolonSlot is { } departedSlot)
            {
                await connection.SendAsync(EidolonPackets.Status(departedSlot, false), cancellationToken);
                await connection.SendAsync(EidolonPackets.State(false, departedSlot), cancellationToken);
            }
            observedEidolonSlot = ownEidolon?.EidolonTeamSlot;
            // Existing observers retain qualified corpses until the shared
            // lifecycle retires them. A new view never spawns a dead actor.
            var retainedCorpses = observation.Scene.Actors.Where(actor => actor.Kind == SceneActorKind.Biology
                    && !actor.IsAlive && scene.AppearanceByPlacement.TryGetValue(actor.PlacementId, out var appearance) && appearance.DeathCleanupQualified)
                .Select(actor => actor.ActorId).ToHashSet();
            var changes = state.Advance(observation.Scene, observation.Player.Position, retainedCorpses, refreshPolicy);
            var visibleActors = state.VisibleActors;
            // .58 S53742 routes existing signed-negative IDs to biology HP. Publish actual final-minus-sent
            // deltas before removal; raw skill damage could underflow the client's cached spawn HP.
            var terminalActors = observation.Scene.RetiredBiology ?? [];
            var activeTargets = visibleActors.Select(actor => actor.ActorId).ToHashSet();
            var terminalTargets = observation.Scene.Actors.Where(actor => actor.Kind == SceneActorKind.Biology && !actor.IsAlive)
                .Concat(terminalActors).Select(actor => actor.ActorId).ToHashSet();
            // Current S45144 applies its native HP delta before queuing the
            // effect's numeric/reaction result. Replay qualified own-source
            // effects before final HP synchronization, correcting any unseen
            // intervening damage/recovery to each event's actual BeforeHp.
            var effectJournal = observation.Scene.PlayerEffectDamageEvents ?? [];
            var effectHistoryLost = effectJournal.Count > 0
                && playerEffectDamageCursor < effectJournal[0].Sequence - 1;
            foreach (var item in effectHistoryLost ? [] : effectJournal)
            {
                if (item.Sequence <= playerEffectDamageCursor) continue;
                var ownTarget = item.TargetActorId == observerLease.ActorId && item.TargetIncarnation == observerLease.Token;
                uint? baseline = ownTarget ? sentPlayerHp : sentHp.TryGetValue(item.TargetActorId, out var sent) ? sent : null;
                // A friendly player's committed recovery also belongs to its
                // exact recipient view. That view already initialized its own
                // actor/HP; recovery uses native source0 and does not require a
                // fictional peer biology spawn or expose incoming damage.
                if ((item.Source == observerLease || item.SummonOwner == observerLease && previouslyKnown.Contains(item.Source.ActorId)
                        || retiredPeriodicSourceInterest.Contains(new(item.Source.ActorId, item.Source.Token))
                            && scene.World.OwnsCommittedRetiredPeriodicSource(item, observerLease)
                        || IsOwnCommittedRecovery(observerLease, item))
                    && (ownTarget || previouslyKnown.Contains(item.TargetActorId))
                    && (ownTarget || activeTargets.Contains(item.TargetActorId) || terminalTargets.Contains(item.TargetActorId))
                    && scene.World.OwnsPlayerEffectDamageSource(item)
                    && scene.World.OwnsPlayerEffectDamageTarget(item)
                    && baseline is { } beforeSentHp)
                {
                    var correction = (long)item.HealthChange.BeforeHp - beforeSentHp;
                    while (correction != 0)
                    {
                        var delta = (int)Math.Clamp(correction, int.MinValue, int.MaxValue);
                        await connection.SendAsync(ActorStatePackets.CurrentHpDelta(item.TargetActorId, delta), cancellationToken);
                        if (!ownTarget && delta > 0)
                            Console.WriteLine($"[{DateTimeOffset.Now:O}] biology hp publication correction: observer=0x{observerLease.ActorId:X8}/{observerLease.Token:N}, "
                                + $"actor=0x{item.TargetActorId:X8}/{item.TargetIncarnation:N}, beforeSent={beforeSentHp}, delta={delta}, "
                                + $"effectBefore={item.HealthChange.BeforeHp}, effectSequence={item.Sequence}, "
                                + $"effect={item.Presentation.EffectId}, snapshotVersion={observation.Scene.Version}, elapsed={observation.Scene.Elapsed}");
                        beforeSentHp = checked((uint)((long)beforeSentHp + delta));
                        if (ownTarget) sentPlayerHp = beforeSentHp;
                        else sentHp[item.TargetActorId] = beforeSentHp;
                        correction -= delta;
                    }
                    foreach (var packet in EffectDamagePackets.CommittedHealth(item.Source.ActorId,
                                 item.TargetActorId, item.HealthChange, item.Presentation))
                        await connection.SendAsync(packet, cancellationToken);
                    if (ownTarget) sentPlayerHp = item.HealthChange.AfterHp;
                    else sentHp[item.TargetActorId] = item.HealthChange.AfterHp;
                    if (ownTarget && item.HealthChange.ActualHealing > 0)
                        await PlayerNotificationPublisher.RecoveryAsync(connection, checked((uint)item.Presentation.EffectId),
                            item.HealthChange.ActualHealing, effectNames, cancellationToken);
                }
                playerEffectDamageCursor = item.Sequence;
            }
            playerEffectDamageCursor = observation.Scene.LastPlayerEffectDamageSequence;
            // This view owns its player's HP synchronization, including persisted
            // damage and item recovery. AdvanceRecovery does not publish a second delta.
            var playerRemaining = (long)observation.Player.CurrentHp - (sentPlayerHp ?? observation.Player.CurrentHp);
            while (playerRemaining != 0)
            {
                var delta = (int)Math.Clamp(playerRemaining, int.MinValue, int.MaxValue);
                await connection.SendAsync(ActorStatePackets.CurrentHpDelta(observerLease.ActorId, delta), cancellationToken);
                sentPlayerHp = checked((uint)((long)sentPlayerHp!.Value + delta));
                playerRemaining -= delta;
            }
            sentPlayerHp = observation.Player.CurrentHp;
            foreach (var actor in observation.Scene.Actors.Where(actor => actor.Kind == SceneActorKind.Biology).Concat(terminalActors)
                         .OrderBy(actor => actor.ActorId))
            {
                if (!sentHp.TryGetValue(actor.ActorId, out var previousHp)) continue;
                // Current integer key6 changes the already registered biology's
                // maximum. It does not apply another damage result or recreate
                // the actor. Publish its limit before the matching HP correction.
                if (sentMaxHp.TryGetValue(actor.ActorId, out var previousMaximum))
                {
                    var maximumRemaining = (long)actor.MaxHp - previousMaximum;
                    while (maximumRemaining != 0)
                    {
                        var delta = (int)Math.Clamp(maximumRemaining, int.MinValue, int.MaxValue);
                        await connection.SendAsync(ActorStatePackets.MaximumHpDelta(actor.ActorId, delta), cancellationToken);
                        previousMaximum = checked((uint)((long)previousMaximum + delta));
                        sentMaxHp[actor.ActorId] = previousMaximum;
                        maximumRemaining -= delta;
                    }
                }
                var remaining = (long)actor.CurrentHp - previousHp;
                while (remaining != 0)
                {
                    var delta = (int)Math.Clamp(remaining, int.MinValue, int.MaxValue);
                    await connection.SendAsync(ActorStatePackets.CurrentHpDelta(actor.ActorId, delta), cancellationToken);
                    if (delta > 0)
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] biology hp snapshot advance: observer=0x{observerLease.ActorId:X8}/{observerLease.Token:N}, "
                            + $"actor=0x{actor.ActorId:X8}, beforeSent={previousHp}, delta={delta}, snapshotHp={actor.CurrentHp}, "
                            + $"maximum={actor.MaxHp}, snapshotVersion={observation.Scene.Version}, elapsed={observation.Scene.Elapsed}");
                    previousHp = checked((uint)((long)previousHp + delta));
                    sentHp[actor.ActorId] = previousHp;
                    remaining -= delta;
                }
            }
            // Player attack starts/cuts share the same snapshot as these HP deltas.
            // Publish before terminal target removal so the last lethal direct result
            // still names a registered biology. A new appearance never replays history.
            var playerJournal = observation.Scene.PlayerOrdinaryEvents ?? [];
            var playerHistoryLost = playerJournal.Count > 0 && playerOrdinaryCursor < playerJournal[0].Sequence - 1;
            foreach (var item in playerHistoryLost ? [] : playerJournal)
            {
                if (item.Sequence <= playerOrdinaryCursor) continue;
                // Other-player appearances are not registered in this view yet.
                // Never display an attack by another or replaced source lease.
                if (item.Source == observerLease && previouslyKnown.Contains(item.TargetActorId)
                    && (activeTargets.Contains(item.TargetActorId) || terminalTargets.Contains(item.TargetActorId))
                    && scene.World.OwnsPlayerOrdinaryCombatTarget(item))
                {
                    await connection.SendAsync(OrdinaryMeleePackets.FromEvent(item), cancellationToken);
                    await PlayerNotificationPublisher.DamageAsync(connection, DamageNotificationSource.OrdinaryMelee,
                        PlayerNotificationCategory.DamageDealt, item.Kind, item.HealthChange, cancellationToken);
                }
                playerOrdinaryCursor = item.Sequence;
            }
            playerOrdinaryCursor = observation.Scene.LastPlayerOrdinarySequence;
            // Skill journals have their own cursor. Like ordinary attacks, only
            // this exact source lease can use the current own-player action
            // bridge. Publish final cuts while a terminal biology is still known.
            // HP was already synchronized from this same snapshot above.
            var skillJournal = observation.Scene.PlayerSkillEvents ?? [];
            var earlyWorldEffects = new HashSet<long>();
            var skillHistoryLost = skillJournal.Count > 0 && playerSkillCursor < skillJournal[0].Sequence - 1;
            // Charge modifiers must exist in the native actor before its action
            // reads the skill context. A full charge can be added and started in
            // the same snapshot; the usual post-action buff publication is late.
            if (!skillHistoryLost && skillJournal.Any(item => item.Sequence > playerSkillCursor
                && item.Plan.Source == observerLease && item.Kind == SceneOrdinaryCombatEventKind.Started
                && item.Plan.ChargeStage > 0))
                await PublishCombatBuffsAsync(connection, observation.Scene, actorsById, cancellationToken);
            foreach (var item in skillHistoryLost ? [] : skillJournal)
            {
                if (item.Sequence <= playerSkillCursor) continue;
                if (item.Plan.Source == observerLease && item.WeaponResources is { } resources)
                {
                    if (resources.DurabilityChanged && itemDefinitions is null)
                        throw new InvalidDataException("A skill weapon resource journal requires its current item codec catalog.");
                    if (itemDefinitions is not null)
                        await InventoryStatePublisher.PublishAsync(connection, resources.Before, resources.After, itemDefinitions, cancellationToken);
                    if (resources.AttributesChanged)
                    {
                        var latest = observation.Scene.PlayerFurySnapshots?
                            .SingleOrDefault(item => item.OwnLease == observerLease)?.Profile ?? resources.Profile;
                        if (latest != sentFuryProfile)
                        {
                            await PublishFinalOwnAttributesAsync(connection, latest, cancellationToken);
                            sentFuryProfile = latest;
                        }
                    }
                }
                if (item.Plan.Source == observerLease && (item.Kind is SceneOrdinaryCombatEventKind.Cancelled or SceneOrdinaryCombatEventKind.Completed
                    || (item.Plan.TargetActorId == observerLease.ActorId
                    || previouslyKnown.Contains(item.Plan.TargetActorId)
                    && (activeTargets.Contains(item.Plan.TargetActorId) || terminalTargets.Contains(item.Plan.TargetActorId))
                    || scene.World.OwnsFriendlyPlayerSkillAction(observerLease, item, refreshPolicy))
                    && scene.World.OwnsPlayerTargetSkillTarget(item)))
                {
                    // V15 ExecuteMoveCmds precedes NotifyBlast. Separate
                    // journals must not reverse that order on this connection.
                    var movementOwnsAction = item.Kind == SceneOrdinaryCombatEventKind.Started
                        && item.Plan.Profile.Movement?.ConcurrentActionVisual is not null;
                    if (movementOwnsAction)
                        foreach (var packet in TargetedSkillEventPackets.FromEvent(item))
                            await connection.SendAsync(packet, cancellationToken);
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.Plan.ChainPrevious is null && !worldHistoryLost)
                        foreach (var move in worldJournal.Where(m => m.Sequence > worldEffectCursor
                            && m.PlayerSkillCastId == item.Plan.CastId && m.Source == own && m.Owner == own
                            && scene.World.OwnsWorldEffect(m)))
                        {
                            if (!earlyWorldEffects.Add(move.Sequence)) continue;
                            await connection.SendAsync(WorldEffectPackets.FromEvent(move, observation.Scene.Elapsed,
                                observation.Player.MovementEpoch), cancellationToken);
                            if (move.MovementActionVisual is { } visual)
                                Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill concurrent movement sent: "
                                    + $"cast={item.Plan.CastId}, skill={item.Plan.Profile.Definition.SkillId}, "
                                    + $"mode={move.Action}, action={move.MovementStartAction}, visual=E{visual}");
                        }
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.Plan.ChainPrevious is { } previous
                        && (!previouslyKnown.Contains(previous.ActorId)
                            || !scene.World.OwnsPlayerTargetSkillTarget(item with
                            {
                                Plan = item.Plan with
                                { TargetActorId = previous.ActorId, TargetIncarnation = previous.Incarnation }
                            })))
                    {
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain packet skipped: cast={item.Plan.CastId}, reason=previous-target-not-visible-or-owned");
                        playerSkillCursor = item.Sequence; continue;
                    }
                    if (item.Kind is SceneOrdinaryCombatEventKind.Completed or SceneOrdinaryCombatEventKind.Cancelled
                        && item.Plan.Profile.KeepingInterval is { } keepingInterval)
                    {
                        var motionEnd = item.Plan.Profile.AnimationDuration > TimeSpan.Zero
                            ? item.Plan.Profile.AnimationDuration : keepingInterval;
                        var lastHit = item.Plan.Profile.HitOffsets[^1];
                        var endAt = item.Plan.StartedAt + (motionEnd > lastHit ? motionEnd : lastHit);
                        // Record before SendAsync so the retained own-player
                        // frame can be checked against this actual send gate,
                        // independently of client receive/animation latency.
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] local keeping terminal emitting: actor={observerLease.ActorId}, "
                            + $"skill={item.Plan.Profile.Definition.SkillId}, cast={item.Plan.CastId}, cycle={item.Plan.KeepingCycle}, "
                            + $"eventAt={item.At.TotalSeconds:F7}, endAt={endAt.TotalSeconds:F7}, "
                            + $"stopwatchAt={System.Diagnostics.Stopwatch.GetTimestamp()}, "
                            + $"stopwatchFrequency={System.Diagnostics.Stopwatch.Frequency}");
                    }
                    if (!movementOwnsAction)
                        foreach (var packet in TargetedSkillEventPackets.FromEvent(item))
                            await connection.SendAsync(packet, cancellationToken);
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.Plan.Profile.EidolonCombo is { } combo)
                    {
                        var remaining = Math.Max(0, (item.Plan.StartedAt
                            + TimeSpan.FromMilliseconds(item.Plan.Profile.CooldownTenths * 100L) - observation.Scene.Elapsed).TotalMilliseconds);
                        foreach (var skill in combo.CooldownSkills)
                            await connection.SendAsync(SkillCooldownPackets.Update(skill,
                                checked((uint)Math.Ceiling(remaining / 100))), cancellationToken);
                    }
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.Plan.Profile.KeepingInterval is not null)
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] local keeping action sent: actor={observerLease.ActorId}, "
                            + $"cast={item.Plan.CastId}, cycle={item.Plan.KeepingCycle}, "
                            + $"scheduled={item.Plan.StartedAt.TotalSeconds:F7}, observed={observation.Scene.Elapsed.TotalSeconds:F7}, "
                            + $"lagMs={(observation.Scene.Elapsed - item.Plan.StartedAt).TotalMilliseconds:F1}");
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.Plan.ChainPrevious is { } sentPrevious)
                        Console.WriteLine($"[{DateTimeOffset.Now:O}] local skill chain packet sent: cast={item.Plan.CastId}, "
                            + $"message=47988, source=0x{sentPrevious.ActorId:X8}, target=0x{item.Plan.TargetActorId:X8}");
                }
                playerSkillCursor = item.Sequence;
            }
            playerSkillCursor = observation.Scene.LastPlayerSkillSequence;
            await PublishCombatBuffsAsync(connection, observation.Scene, actorsById, cancellationToken);
            await PublishCombatAttributesAsync(connection, observation.Scene, actorsById, cancellationToken);
            await PublishZeroCooldownsAsync(connection, observation, cancellationToken);
            // Native HP, hit results and death state are independent consumers.
            // Stop the old goal before the death flag starts its native action.
            foreach (var actor in observation.Scene.Actors.Where(actor => actor.Kind == SceneActorKind.Biology && !actor.IsAlive)
                         .Concat(terminalActors).OrderBy(actor => actor.ActorId))
            {
                if (!previouslyKnown.Contains(actor.ActorId) || sentDeathAt.ContainsKey(actor.ActorId)) continue;
                if (sentMoving.Remove(actor.ActorId) || sentPositions[actor.ActorId] != actor.Position)
                    await connection.SendAsync(SceneEntityPackets.Stop(actor.ActorId,
                        actor.Position.X, actor.Position.Y), cancellationToken);
                sentPositions[actor.ActorId] = actor.Position;
                await connection.SendAsync(BiologyDeathPackets.Died(actor.ActorId), cancellationToken);
                sentDeathAt.Add(actor.ActorId, observation.Scene.Elapsed);
            }
            foreach (var actorId in changes.Removed.Concat(pendingTerminalRemoval).Distinct().Order().ToArray())
            {
                // Remove clears native action queues. A delayed observer must
                // receive the same existing death window after its first death
                // state, even if authoritative cleanup has already completed.
                if (sentDeathAt.TryGetValue(actorId, out var diedAt)
                    && observation.Scene.Elapsed < diedAt + TimeSpan.FromMilliseconds(policy.BiologyDeathDelayMilliseconds))
                {
                    pendingTerminalRemoval.Add(actorId);
                    continue;
                }
                await connection.SendAsync(SceneEntityPackets.Remove(actorId), cancellationToken);
                if (sentActorIdentities.TryGetValue(actorId, out var departedSource)
                    && scene.World.HasRetiredOwnedPeriodicSource(departedSource, observerLease))
                    retiredPeriodicSourceInterest.Add(departedSource);
                nativeCombatAttributeOwners.Remove(actorId);
                sentPositions.Remove(actorId);
                sentActorIdentities.Remove(actorId); PublishActorInterest();
                sentHp.Remove(actorId);
                sentMaxHp.Remove(actorId);
                sentMotionRevision.Remove(actorId);
                sentMovementStopSequence.Remove(actorId);
                sentSpeeds.Remove(actorId);
                sentMoving.Remove(actorId);
                sentDeathAt.Remove(actorId);
                pendingTerminalRemoval.Remove(actorId);
            }
            foreach (var actor in changes.Spawned)
            {
                var sentIdentity = scene.World.ReadPublishedActorIdentity(observerLease, actor.ActorId);
                var appearance = scene.AppearanceByPlacement[actor.PlacementId];
                var interaction = appearance.Interaction;
                // .58 ordinary actor level comes from C_Biology column 9 at 0x14045E0FF.
                // S36124+152 is compared only for special 63499/63500 at 0x140426AFF/0x140426CC1;
                // keep its prior local wire policy 1, independent of the shared TemplateLevel.
                await connection.SendAsync(SceneEntityPackets.Spawn(actor.ActorId, checked((ushort)actor.BiologyId),
                    actor.Position.X, actor.Position.Y, appearance.PictureId, level: actor.IsEidolon ? actor.Level : (ushort)1,
                    currentHp: actor.CurrentHp, maxHp: actor.MaxHp, modelScale: appearance.ModelScale,
                    heading: actorsById.GetValueOrDefault(actor.ActorId)?.ScriptHeading ?? 0,
                    movementSpeed: actor.PatrolMotion?.Speed ?? 0,
                    interactionType: interaction.Type, interactionFlags: interaction.Flags,
                    masterActorId: actor.OwnerActorId,
                    partnerClientId: actor.EidolonPartnerClientId), cancellationToken);
                if (sentIdentity is { } identity) sentActorIdentities[actor.ActorId] = identity;
                else sentActorIdentities.Remove(actor.ActorId);
                PublishActorInterest();
                if (appearance.BirthPresentation is { } birthFx)
                    await connection.SendAsync(ActorPresentationPackets.AttachedEffect(actor.ActorId,
                        birthFx.EffectId, bone: birthFx.Bone), cancellationToken);
                // Only the new actor's active birth window plays its greeting.
                // Entering AOI later does not replay the summon or its voice.
                var birthMotion = actorsById.GetValueOrDefault(actor.ActorId)?.BirthMotion;
                if (actor.CurrentHp > 0 && birthMotion is { } greeting && observation.Scene.Elapsed < greeting.EndsAt)
                    await connection.SendAsync(SceneScriptPackets.MonsterAction(actor.ActorId, greeting.ActionId), cancellationToken);
                else if (actor.CurrentHp > 0 && actor.PatrolMotion?.IsMoving != true && actorsById.TryGetValue(actor.ActorId, out var poseOwner)
                    && poseOwner.AiState?.Phase is not (SceneOrdinaryAiPhase.Hunt or SceneOrdinaryAiPhase.CombatAwaitExecution)
                    && appearance.IdleMotion is { } idleMotion)
                    await connection.SendAsync(SceneScriptPackets.MonsterAction(actor.ActorId, idleMotion), cancellationToken);
                TrackNativeAttributeOwner(observation.Scene, actor.ActorId);
                sentPositions[actor.ActorId] = actor.Position;
                sentHp[actor.ActorId] = actor.CurrentHp;
                sentMaxHp[actor.ActorId] = actor.MaxHp;
                sentSpeeds[actor.ActorId] = actor.PatrolMotion?.Speed ?? 0;
            }
            // A new or re-entered biology must exist before its current buffs.
            // Publish riding control flag (S63709 0x200) before S38006 and ride speed
            // so ChangeRideModel resolves mount run action 101 while moving.
            await PublishPlayerAliveFlagsAsync(connection, observation.Player, observation.InCombat, cancellationToken);
            await PublishMountsAsync(connection, observation.Scene, actorsById, cancellationToken);
            await PublishCombatBuffsAsync(connection, observation.Scene, actorsById, cancellationToken);
            await PublishCombatAttributesAsync(connection, observation.Scene, actorsById, cancellationToken);
            // Native ordinary motion consumes a full goal at actor speed. Publish each new goal
            // once rather than repeatedly replacing it with tiny positions on every AOI tick.
            foreach (var actor in visibleActors)
            {
                var current = actorsById[actor.ActorId];
                if (pendingWorldMoves.Contains(actor.ActorId))
                {
                    if (current.PatrolMotion is { } forcedMotion) sentMotionRevision[actor.ActorId] = forcedMotion.Revision;
                    sentMovementStopSequence[actor.ActorId] = current.MovementStopSequence;
                    sentPositions[actor.ActorId] = current.Position;
                    sentMoving.Remove(actor.ActorId);
                    continue;
                }
                var stopRequested = current.MovementStopSequence > sentMovementStopSequence.GetValueOrDefault(actor.ActorId);
                if (actor.PatrolMotion is not { } motion)
                {
                    if (stopRequested)
                        await connection.SendAsync(SceneEntityPackets.Stop(actor.ActorId,
                            actor.Position.X, actor.Position.Y), cancellationToken);
                    sentMovementStopSequence[actor.ActorId] = current.MovementStopSequence;
                    continue;
                }
                if (!stopRequested && sentMotionRevision.TryGetValue(actor.ActorId, out var revision) && revision == motion.Revision) continue;
                if (sentSpeeds[actor.ActorId] != motion.Speed)
                {
                    await connection.SendAsync(ActorStatePackets.MovementSpeed(actor.ActorId, motion.Speed), cancellationToken);
                    sentSpeeds[actor.ActorId] = motion.Speed;
                }
                if (stopRequested)
                {
                    await connection.SendAsync(SceneEntityPackets.Stop(actor.ActorId,
                        actor.Position.X, actor.Position.Y), cancellationToken);
                    sentMoving.Remove(actor.ActorId);
                }
                // A short control can expire before this view's next refresh.
                // Preserve its actual cancellation, then publish the now-legal
                // restored goal rather than stranding the client after Stop.
                if (motion.IsMoving && LocalScenePatrol.ShouldSendMovement(actor.Position, motion.Goal))
                {
                    await connection.SendAsync(SceneEntityPackets.Move(actor.ActorId, actor.Position.X, actor.Position.Y,
                        motion.Goal.X, motion.Goal.Y), cancellationToken);
                    sentMoving.Add(actor.ActorId);
                }
                else
                {
                    // Native ordinary Start rejects a remaining distance below one unit.
                    // Cancel an old goal if a replacement is too short, and correct the final
                    // position on arrival even when a late observer never received that goal.
                    var wasMoving = sentMoving.Remove(actor.ActorId);
                    if (!stopRequested && (wasMoving || !motion.IsMoving && sentPositions[actor.ActorId] != actor.Position))
                        await connection.SendAsync(SceneEntityPackets.Stop(actor.ActorId,
                            actor.Position.X, actor.Position.Y), cancellationToken);
                }
                sentMotionRevision[actor.ActorId] = motion.Revision;
                sentMovementStopSequence[actor.ActorId] = current.MovementStopSequence;
                sentPositions[actor.ActorId] = actor.Position;
            }
            var actionJournal = observation.Scene.GeneratorActions;
            var actionHistoryLost = actionJournal.Count > 0 && generatorActionCursor < actionJournal[0].Sequence - 1;
            foreach (var item in actionHistoryLost ? [] : actionJournal)
            {
                if (item.Sequence <= generatorActionCursor) continue;
                // Births above are awaited before their journal. A newly visible
                // current incarnation can speak in this same refresh; requiring
                // the previous view would consume and permanently drop its line.
                // The constructor still starts at the existing journal boundary,
                // so late views do not replay historical performances.
                if (sentPositions.ContainsKey(item.ActorId)
                    && (item.Viewer is null || item.Viewer == observerLease)
                    && observation.Scene.GeneratorActionOwners.GetValueOrDefault(item.ActorId) == item.Incarnation
                    && actorsById.TryGetValue(item.ActorId, out var activeActor) && activeActor.IsAlive)
                {
                    if (item.ActionId != 0)
                        await connection.SendAsync(SceneScriptPackets.MonsterAction(item.ActorId, item.ActionId), cancellationToken);
                    if (item.Dialogue is not null)
                        await connection.SendAsync(SceneScriptPackets.MonsterSay(item.ActorId, item.Dialogue), cancellationToken);
                    if (item.Heading is { } heading)
                        await connection.SendAsync(SceneEntityPackets.FaceDirection(item.ActorId, heading), cancellationToken);
                }
                generatorActionCursor = item.Sequence;
            }
            generatorActionCursor = observation.Scene.LastGeneratorActionSequence;
            // Other players have no qualified appearance registration in this
            // view yet. Send only events targeting this exact own-player lease,
            // with a source known before and after this refresh. New views start
            // at the journal boundary; trimmed history only synchronizes HP.
            var journal = observation.Scene.CombatEvents ?? [];
            var historyLost = journal.Count > 0 && combatCursor < journal[0].Sequence - 1;
            foreach (var item in historyLost ? [] : journal)
            {
                if (item.Sequence <= combatCursor) continue;
                if ((item.Target == observerLease || item.TargetIsBiology && previouslyKnown.Contains(item.Target.ActorId))
                    && previouslyKnown.Contains(item.AttackerId)
                    && sentPositions.ContainsKey(item.AttackerId))
                {
                    await connection.SendAsync(OrdinaryMeleePackets.FromEvent(item), cancellationToken);
                    if (!item.TargetIsBiology)
                        await PlayerNotificationPublisher.DamageAsync(connection, DamageNotificationSource.OrdinaryMelee,
                            PlayerNotificationCategory.DamageReceived, item.Kind, item.HealthChange, cancellationToken);
                }
                combatCursor = item.Sequence;
            }
            combatCursor = observation.Scene.LastCombatSequence;
            var monsterJournal = observation.Scene.MonsterSkillEvents;
            var monsterHistoryLost = monsterJournal.Count > 0 && monsterSkillCursor < monsterJournal[0].Sequence - 1;
            foreach (var item in monsterHistoryLost ? [] : monsterJournal)
            {
                if (item.Sequence <= monsterSkillCursor) continue;
                // Birth publication above has completed. Its exact native
                // incarnation may publish fresh results in this same refresh;
                // requiring the previous view permanently consumed first hits.
                // Targets retain their prior initialized view/own-lease gate.
                if (MonsterSkillTargetInitialized(observation.Scene, actorsById, previouslyKnown, item)
                    && MonsterSkillSourcePublished(observation.Scene, actorsById, item))
                {
                    await connection.SendAsync(MonsterSkillEventPackets.FromEvent(item), cancellationToken);
                    if (item.Kind == SceneOrdinaryCombatEventKind.Started && item.SummonOwner == observerLease
                        && actorsById.GetValueOrDefault(item.SourceId)?.IsEidolon == true)
                    {
                        var remaining = Math.Max(0, (item.At + item.Action.Cooldown - observation.Scene.Elapsed).TotalMilliseconds);
                        await connection.SendAsync(SkillCooldownPackets.PartnerUpdate(checked((ushort)item.Action.Definition.SkillId),
                            checked((uint)Math.Ceiling(remaining / 100))), cancellationToken);
                    }
                }
                monsterSkillCursor = item.Sequence;
            }
            monsterSkillCursor = observation.Scene.LastMonsterSkillSequence;
            foreach (var item in worldHistoryLost ? [] : worldJournal)
            {
                if (item.Sequence <= worldEffectCursor) continue;
                if (earlyWorldEffects.Contains(item.Sequence)) { worldEffectCursor = item.Sequence; continue; }
                var visible = item.Owner == own || sentPositions.ContainsKey(item.Owner.ActorId)
                    && (item.ActorPresentation is not null || previouslyKnown.Contains(item.Owner.ActorId));
                if (visible && (item.ScreenMessage is null && item.SpellPresentation is null && item.ScriptPresentation is null || item.Owner == own) && scene.World.OwnsWorldEffect(item)
                    && (item.ActorPresentation is not null
                        ? actorsById.TryGetValue(item.Owner.ActorId, out var presentedActor) && presentedActor.IsAlive
                        : item.Source == own || previouslyKnown.Contains(item.Source.ActorId)))
                {
                    await connection.SendAsync(WorldEffectPackets.FromEvent(item, observation.Scene.Elapsed,
                        item.Owner == own ? observation.Player.MovementEpoch : 0), cancellationToken);
                    RememberAirMotion(item);
                }
                worldEffectCursor = item.Sequence;
            }
            worldEffectCursor = observation.Scene.LastWorldEffectSequence;
            await PublishActiveAirMotionsAsync(connection, observation.Scene, cancellationToken);
            await PublishGroundFieldsAsync(connection, observation, cancellationToken);
            await PublishScriptWorldVisualsAsync(connection, observation.Scene, cancellationToken);
            await PublishMapMarkersAsync(connection, observation.Scene, cancellationToken);
            await PublishPlayerDeathAsync(connection, observation.Player, observation.InCombat, cancellationToken);
            await buffPublisher.FlushAsync(connection, owner => BuffOwnerVisible(observation.Scene, actorsById, owner), cancellationToken);
            retiredPeriodicSourceInterest.RemoveWhere(source => !scene.World.HasRetiredOwnedPeriodicSource(source, observerLease));
            if (changes.Spawned.Count != 0 || changes.Removed.Count != 0)
                Console.WriteLine($"[{DateTimeOffset.Now:O}] local scene interest: spawned={changes.Spawned.Count}, removed={changes.Removed.Count}, visible={visibleActors.Count}");
            return true;
        }
        finally { updateGate.Release(); }
    }

    internal static bool IsOwnCommittedRecovery(ScenePlayerLease observer, ScenePlayerEffectDamageEvent item)
        => item.TargetActorId == observer.ActorId && item.TargetIncarnation == observer.Token
            && item.HealthChange.ActualHealing > 0;

    private async Task PublishCombatBuffsAsync(IGameConnection connection, SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, CancellationToken cancellationToken)
    {
        if (snapshot.CombatBuffs is not { } current) return;
        var visibleFrames = current.Active.Where(frame => BuffOwnerVisible(snapshot, actorsById, frame.Owner)
            && CombatBuffPresentationPolicy.RequiresNativeView(frame.Instance)).ToArray();
        // Preserve the actual runtime instances when a Combat-only group
        // would fail the same native identity gate as the shared publisher.
        // This is bounded diagnostic data, not another presentation policy.
        foreach (var collision in visibleFrames.GroupBy(frame => (frame.Owner, frame.WireEffectId))
            .Where(group => group.Count() > 1 && (!group.All(frame => frame.Instance.Definition.MultipleSources)
                || group.Select(frame => frame.Binding.SourceKey).Distinct().Count() != group.Count())).Take(16))
            foreach (var frame in collision.Take(32))
            {
                var instance = frame.Instance;
                Console.Error.WriteLine($"Combat Buff native collision instance: observer={observerLease.ActorId}; "
                    + $"actor={frame.Owner.ActorId}; incarnation={frame.Owner.Incarnation:N}; effect={instance.Definition.EffectId}; "
                    + $"instance={instance.InstanceId:N}; caster={instance.Caster.ActorId}/{instance.Caster.Incarnation:N}; "
                    + $"eventProjection={instance.Definition.IsEventProjection}; wireEffect={unchecked((int)frame.WireEffectId)}; level={instance.Level}; stack={instance.Stack}; "
                    + $"appliedTicks={instance.AppliedAt.Ticks}; expiresTicks={instance.ExpiresAt?.Ticks}; "
                    + $"multipleSources={instance.Definition.MultipleSources}; sourceKey={frame.Binding.SourceKey}; groupCount={collision.Count()}.");
            }
        var desired = visibleFrames
            .Select(frame => new BuffDisplayState(
                new(BuffSourceKind.Combat, frame.Owner, frame.Instance.InstanceId.ToString("N")),
                frame.WireEffectId, frame.Binding.SourceKey, frame.Binding.Presentation,
                BuffClockDomain.Scene, frame.Instance.ExpiresAt?.Ticks, frame.Instance.Definition.MultipleSources,
                frame.Instance.AppliedAt.Ticks)
            { Periodic = frame.Instance.Definition.CandidatePeriodTenths > 0 }).ToArray();
        await buffPublisher.SynchronizeAsync(connection, BuffSourceKind.Combat, desired,
            BuffDisplayTime.FromUtcMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), snapshot.Elapsed),
            owner => BuffOwnerVisible(snapshot, actorsById, owner), cancellationToken);
    }

    private bool BuffOwnerVisible(SharedSceneSnapshot snapshot, IReadOnlyDictionary<uint, SharedSceneActor> actorsById,
        CombatEffectEntity owner)
        => owner == new CombatEffectEntity(observerLease.ActorId, observerLease.Token)
            || snapshot.CombatBuffs is { } current && current.Owners.Contains(owner)
                && sentPositions.ContainsKey(owner.ActorId)
                && nativeCombatAttributeOwners.TryGetValue(owner.ActorId, out var registered) && registered == owner
                && actorsById.TryGetValue(owner.ActorId, out var actor) && actor.Kind == SceneActorKind.Biology;

    private async Task PublishCombatAttributesAsync(IGameConnection connection, SharedSceneSnapshot snapshot,
        IReadOnlyDictionary<uint, SharedSceneActor> actorsById, CancellationToken cancellationToken)
    {
        var own = actorsById.GetValueOrDefault(observerLease.ActorId);
        if (own?.Attributes is { } frame && !ReferenceEquals(frame, sentOwnPanelFrame))
        {
            var profile = frame.Core?.PanelProfile;
            var publication = PrepareOwnAttributes(profile is not null ? profile with { CurrentHp = own.CurrentHp }
                : null, frame);
            await connection.SendBatchAsync(publication.Frames, cancellationToken);
            AcceptOwnAttributes(frame, publication);
        }
        if (own?.MovementSpeed is { } speed && sentOwnMovementSpeed != speed)
        {
            await connection.SendAsync(ActorStatePackets.MovementSpeed(own.ActorId, speed), cancellationToken);
            sentOwnMovementSpeed = speed;
        }
        if (snapshot.CombatAttributes is not { } current) return;
        bool Eligible(CombatEffectEntity owner) => current.Owners.Contains(owner)
            && (owner == new CombatEffectEntity(observerLease.ActorId, observerLease.Token)
                || sentPositions.ContainsKey(owner.ActorId)
                    && nativeCombatAttributeOwners.TryGetValue(owner.ActorId, out var registered) && registered == owner);
        foreach (var owner in sentCombatAttributes.Keys.Where(owner => !Eligible(owner)).ToArray())
            sentCombatAttributes.Remove(owner);
        foreach (var (owner, attribute) in current.Overrides)
        {
            if (!Eligible(owner) || !attribute.Qualified) continue;
            var code = attribute.NativeOverride!.Value;
            if (sentCombatAttributes.TryGetValue(owner, out var previous) && previous == code) continue;
            await connection.SendAsync(ActorAttributePackets.SetOverride(owner.ActorId, code), cancellationToken);
            sentCombatAttributes[owner] = code;
        }
    }

    private PlayerAttributePublication PrepareOwnAttributes(CharacterInitialProfile? profile,
        PlayerBattleAttributeSnapshot frame, IReadOnlyList<byte[]>? preceding = null)
    {
        if (frame.ActorId != observerLease.ActorId)
            throw new InvalidDataException("Own attribute publication changed the observing actor.");
        return PlayerAttributePublication.Prepare(profile, frame, sentOwnPanelValues, sentOwnSkillModifiers,
            sentOwnSkillLevels, skillLevels?.Invoke(frame), preceding);
    }

    private async Task PublishFinalOwnAttributesAsync(IGameConnection connection, CharacterInitialProfile profile,
        CancellationToken cancellationToken, bool force = false)
    {
        // Fury/resource profiles describe permanent equipment plus that resource.
        // Publishing one after a common result must not replace other live Buffs
        // or leave the view cache believing their final values are still installed.
        var frame = scene.World.ReadPlayerAttributes(observerLease);
        if (frame?.Core?.PanelProfile is null)
        {
            await PlayerDerivedStatsPublisher.PublishAsync(connection, observerLease.ActorId, profile, cancellationToken, force: force);
            return;
        }
        var publication = PrepareOwnAttributes(profile, frame);
        await connection.SendBatchAsync(publication.Frames, cancellationToken);
        AcceptOwnAttributes(frame, publication);
    }

    private void AcceptOwnAttributes(PlayerBattleAttributeSnapshot frame, PlayerAttributePublication publication)
    {
        sentOwnPanelValues.Clear();
        foreach (var pair in publication.PanelValues) sentOwnPanelValues.Add(pair.Key, pair.Value);
        sentOwnSkillModifiers.Clear();
        foreach (var pair in publication.SkillModifiers) sentOwnSkillModifiers.Add(pair.Key, pair.Value);
        if (publication.SkillLevels is not null) sentOwnSkillLevels = publication.SkillLevels;
        if (publication.MovementSpeed is not null) sentOwnMovementSpeed = publication.MovementSpeed;
        sentOwnPanelFrame = frame;
    }

    private void TrackNativeAttributeOwner(SharedSceneSnapshot snapshot, uint actorId)
    {
        foreach (var owner in sentCombatAttributes.Keys.Where(owner => owner.ActorId == actorId).ToArray())
            sentCombatAttributes.Remove(owner);
        if (snapshot.CombatAttributes is not { } current) return;
        var identities = current.Owners.Where(owner => owner.ActorId == actorId).ToArray();
        if (identities.Length == 1) nativeCombatAttributeOwners[actorId] = identities[0];
        else nativeCombatAttributeOwners.Remove(actorId);
    }

    private int? sentHolySwordValue;
    private int? sentGrudgeValue;
    private int? sentDragonPower;
    private long? sentBookVoidRevision;
    private long? sentResonanceRevision;
    private long? sentDragonPuppetRevision;
    private long? sentDualPistolRevision;
    private readonly Dictionary<ushort, long> sentPlayerSkillCooldownPublications = new();
    private int? sentBloodEnergy;
    private int? sentDestiny;
    private long? sentBloodSoulSequence;
    private ushort? sentShurikenEnergy;
    private readonly Dictionary<ScenePlayerLease, ushort> sentProfessionForms = new();
    private async Task PublishPlayerFuryAsync(IGameConnection connection, SharedSceneSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        // The client creates its own Fury display with value0. A first view
        // restores current state instead of replaying old permanent tiers.
        // Journal and recovery state must come from this same world snapshot.
        var current = snapshot.PlayerFurySnapshots?.SingleOrDefault(item => item.OwnLease == observerLease);
        var journal = snapshot.PlayerFuryEvents ?? [];
        var historyLost = journal.Count > 0 && playerFuryCursor < journal[0].Sequence - 1;
        if (!furyInitialized || historyLost)
        {
            await RebuildPlayerFuryAsync(connection, current, historyLost, cancellationToken);
            furyInitialized = true;
            playerFuryCursor = snapshot.LastPlayerFurySequence;
            return;
        }
        foreach (var item in journal)
        {
            if (item.Sequence <= playerFuryCursor) continue;
            if (item.OwnLease == observerLease)
            {
                foreach (var command in item.Update.EffectCommands)
                    await PublishFuryEffectAsync(connection, command, cancellationToken);
                if (item.Profile is { } profile)
                {
                    var latest = current?.Profile ?? profile;
                    if (latest != sentFuryProfile)
                    {
                        await PublishFinalOwnAttributesAsync(connection, latest, cancellationToken);
                        sentFuryProfile = latest;
                    }
                }
                // Ordinary casts can change the resource before its native
                // timer notification. Do not turn every snapshot into an
                // additional value notification ahead of that candidate flow.
                if (item.Update.NotifyValue)
                {
                    await connection.SendAsync(CharacterResourcePackets.Fury(item.Update.Value), cancellationToken);
                    sentFuryValue = item.Update.Value;
                }
            }
            playerFuryCursor = item.Sequence;
        }
        playerFuryCursor = snapshot.LastPlayerFurySequence;
    }

    private async Task RebuildPlayerFuryAsync(IGameConnection connection, ScenePlayerFurySnapshot? current,
        bool forceValues, CancellationToken cancellationToken)
    {
        var currentTier = current?.ActiveTierEffectId;
        if (sentFuryTierEffectId != currentTier)
        {
            if (sentFuryTierEffectId is { } previous)
                await PublishFuryEffectAsync(connection, new(previous, false), cancellationToken);
            if (currentTier is { } next)
                await PublishFuryEffectAsync(connection, new(next, true), cancellationToken);
        }
        if (current?.Profile is { } profile && (forceValues || profile != sentFuryProfile))
        {
            // A trimmed journal explicitly reconstructs absolute state, even when
            // its terminal tier matches the last successful wire snapshot.
            await PublishFinalOwnAttributesAsync(connection, profile, cancellationToken, force: forceValues);
            sentFuryProfile = profile;
        }
        var value = current?.Value ?? 0;
        if (forceValues || value != sentFuryValue)
        {
            await connection.SendAsync(CharacterResourcePackets.Fury(value), cancellationToken);
            sentFuryValue = value;
        }
    }

    private async Task PublishFuryEffectAsync(IGameConnection connection, CandidateFuryEffectCommand command,
        CancellationToken cancellationToken)
    {
        if (!command.Add && sentFuryTierEffectId != command.EffectId) return;
        var owner = new CombatEffectEntity(observerLease.ActorId, observerLease.Token);
        BuffDisplayState[] desired = command.Add ? [new(
            new(BuffSourceKind.Fury, owner, command.EffectId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            command.EffectId, owner.ActorId, new(1, 0, 1, 10, 0), BuffClockDomain.Scene, null)] : [];
        await buffPublisher.SynchronizeAsync(connection, BuffSourceKind.Fury, desired,
            BuffDisplayTime.FromUtcMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
            candidate => candidate == owner, cancellationToken);
        sentFuryTierEffectId = command.Add ? command.EffectId : null;
    }

    // Stop periodic observation before waiting for already accepted Map work.
    // Its fixed common result still owns this view's HP/Buff publication state
    // until the actor's real retirement capture completes.
    public async ValueTask StopObservingAsync()
    {
        if (await updateGate.WaitAsync(MenuExitDrainTimeout))
        {
            try { stoppingForMenuExit = true; PublishActorInterest(); }
            finally { updateGate.Release(); }
        }
        else
            Console.WriteLine($"[{DateTimeOffset.Now:O}] local scene menu-exit drain timed out; transport abort may close Zone");
        if (shutdown is not null) await shutdown.CancelAsync();
        if (ticking is not null) await ticking;
    }

    // A successful menu exit must not cancel a write after its RC4 state has advanced.
    // Final disposal follows the owner's accepted common completions; physical
    // writer draining remains the connection's separate responsibility.
    public async ValueTask StopForMenuExitAsync()
    {
        await StopObservingAsync();
        await DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (shutdown is not null) await shutdown.CancelAsync();
        if (ticking is not null) await ticking;
        shutdown?.Dispose();
        shutdown = null;
        await updateGate.WaitAsync();
        try { disposed = true; PublishActorInterest(); BeforeDeathPublication = null; await buffPublisher.ClearAsync(); }
        finally { updateGate.Release(); }
    }

    private static bool Movable(ScenePoint point) => point.X >= 0 && point.Y >= 0
        && point.X <= ushort.MaxValue / 16f && point.Y <= ushort.MaxValue / 16f;
}
