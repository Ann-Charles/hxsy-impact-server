using Impact.Service.Contracts;
using Impact.Server.Domain;

namespace Impact.Map.Runtime;

// Values supplied only by authenticated Game. Inventory is an immutable
// qualification view; Map never owns its mutation or persistence.
public sealed record MapActorSeed(CharacterOwnerIdentity Owner, GatewayConnectionIdentity Connection,
    ushort MapClientId, long SceneInstanceId, uint ActorId, long AssetRevision,
    CharacterInitialProfile Profile, CharacterAppearance Appearance, InventorySnapshot EquipmentView,
    IReadOnlyList<PlayerAttributeSourceUpdate> AttributeSources, IReadOnlyList<EquipmentEffectEvent> EquipmentEvents,
    IReadOnlyDictionary<ushort, ushort> RegisteredSkills, ScenePoint Position, uint CurrentHp,
    string ClientSha256, string ResourceIndexSha256, long? TeamId = null)
{
    public int SceneEventProductionAllowance { get; init; } = 4096;
    public int DurabilityDecrementPercent { get; init; } = 3;
    public bool QuestTransportUnlocked { get; init; }
    public SceneKnownEnchantState Enchants { get; init; } = SceneKnownEnchantState.KnownEmpty;
    public IReadOnlyDictionary<ushort, byte[][]> InitializationFrames { get; init; } = new Dictionary<ushort, byte[][]>();
    public byte[][] ReadyFrames { get; init; } = [];
    public IReadOnlyList<ItemBuffState> PersistentItemBuffs { get; init; } = [];
    public IReadOnlyList<ScenePlayerBuff> PersistentSceneBuffs { get; init; } = [];
    public long CapturedUtcMs { get; init; }
    public string CharacterName { get; init; } = string.Empty;
    public Impact.Server.Persistence.ItemRecoveryState Recovery { get; init; } = Impact.Server.Persistence.ItemRecoveryState.Empty;
    public Impact.Server.Persistence.QuestSceneTransferAsset? PendingTransfer { get; init; }
    public IReadOnlyList<MapSceneEventRegistration> SceneEvents { get; init; } = [];
    public SceneClientTriggerPending? PendingClientTrigger { get; init; }
}

public sealed record MapActorAdmission(SceneActorIdentity Actor, CharacterOwnerIdentity Owner,
    long AssetRevision, string FixedSeedHash);

public sealed record MapActorReservationResult(MapActorAdmission? Admission, MapActorReservationRejection? Rejection)
{
    public void Validate(ServiceInstanceIdentity map, CharacterOwnerIdentity owner, Guid operation, string seedHash)
    {
        if ((Admission is null) == (Rejection is null)) throw new InvalidDataException("Map reservation needs exactly one terminal outcome.");
        if (Admission is { } admitted && (admitted.Owner != owner || admitted.Actor.Scene.Authority != map || admitted.FixedSeedHash != seedHash))
            throw new InvalidDataException("Map reservation changed its actual authority, owner or seed.");
        Rejection?.Validate(map, owner, operation, seedHash);
    }
}

public sealed record MapActorRetirement(SceneActorIdentity Actor, CharacterOwnerIdentity Owner,
    long LastAcceptedInput, long LastOutputSequence, ScenePoint Position, uint CurrentHp, uint MaxHp,
    SceneKnownEnchantState Enchants, long NaturalEventPrefix, bool Detached)
{
    public IReadOnlyList<MapSceneEventProducedSource> PendingSceneEvents { get; init; } = [];
    public IReadOnlyList<MapPersistentBuff> PersistentSceneBuffs { get; init; } = [];
    public long CapturedUtcMs { get; init; }
}
public sealed record MapPersistentBuff(uint EffectId, ushort Level, ushort Stack,
    long ExpiresUtcMs, bool RestoreWithoutOnce);

public enum MapAssetCostKind { CastItem = 1, WeaponWear = 2, PickUp = 3, Revive = 4 }
public sealed record MapAssetCostRequest(Guid OperationId, CharacterOwnerIdentity Owner,
    SceneActorIdentity Actor, long BeforeAssetRevision, MapAssetCostKind Kind,
    uint ItemTemplateId, int Quantity, long WeaponInstanceId, ushort BeforeDurability,
    int FixedDurabilityRoll, uint SkillWeaponMask, uint ObservedHp, string FixedRequestHash)
{
    public GroundTreasure? Treasure { get; init; }
    public Guid GroundIncarnation { get; init; }
    public ushort SkillId { get; init; }
    public uint TargetActorId { get; init; }
    public uint CastId { get; init; }
    public long OwnerCostSequence { get; init; }
    public PlayerRevivePoint? RevivePoint { get; init; }
    public SceneDeathEvent? Death { get; init; }
    public uint ObservedMaxHp { get; init; }
    public ushort ObservedLevel { get; init; }
    public long CapturedUtcMs { get; init; }
}
public sealed record MapAssetView(CharacterInitialProfile Profile, InventorySnapshot EquipmentView,
    IReadOnlyList<PlayerAttributeSourceUpdate> AttributeSources, IReadOnlyList<EquipmentEffectEvent> EquipmentEvents,
    long AssetRevision)
{
    // Scheduling hint from Game; Map never receives or expires ordinary bags.
    public uint NextInventoryExpiryUtcSeconds { get; init; }
    public int SceneEventProductionAllowance { get; init; } = 4096;
    public IReadOnlyList<GroundTreasure> GroundAdded { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundRemoved { get; init; } = [];
    public byte[][] QuestFrames { get; init; } = [];
    public byte[][] BusinessFrames { get; init; } = [];
    public MapGameSceneChange? SceneChange { get; init; }
    public IReadOnlyDictionary<ushort, ushort>? RegisteredSkills { get; init; }
    public CharacterAppearance? Appearance { get; init; }
}
public sealed record MapAssetCostResult(Guid OperationId, bool Accepted, string Diagnostic,
    MapAssetView? View, CommonCompletionProof? Completion)
{
    public bool RejectedBeforeAdmission { get; init; }
}

// Each method must execute the original fixed operation through the Game/Map
// common participant protocol. A transport receipt is not a success substitute.
public interface IMapGameAssets
{
    Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken);
}

public sealed record MapNaturalDeath(Guid SourceId, SceneInstanceIdentity Scene, long Sequence,
    SceneBiologyDeathRecord Death, CharacterOwnerIdentity? RewardOwner, IReadOnlyList<InventoryItem> FixedDrops)
{
    public long OwnerSequence { get; init; }
    public SceneKnownEnchantState SourceEnchants { get; init; } = new(false, new Dictionary<uint, ushort>());
    // Separate final-killer task credit (and legacy collection registrations
    // without a reward definition) retain no material roll. Qualified collection
    // now freezes its own drops and uses the common recipient settlement.
    public bool TaskOnly { get; init; }
}
