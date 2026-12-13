using System.Text.Json;

namespace Impact.Persistence.Contracts;

// This is a closed business vocabulary, not SQL, a transaction handle, or a
// method/type name supplied by the caller. Both hosts must implement its version.
public enum ArchiveBusinessOperation
{
    AccountRegister, AccountAuthenticate, AccountResetPassword, AccountChangePassword,
    LocalAccount, CharacterCreate, CharacterDelete, CharacterList, CharacterNameExists,
    ProfileLoad, CharacterListProgress, CharacterSecondaryClass,
    InventoryLoad, InventoryInitialize, InventoryEnsureContainer, InventoryRepairDurability,
    LocationLoad, LocationSave, FinalHealthCheckpoint,
    RuntimeConfigurationRead, RuntimeConfigurationUpdate, StrengtheningConfigurationUpdate,
    MallConfigurationRead, MallTreeUpdate, MallActivitiesUpdate, MallCatalogRead,
    MallProductSave, MallProductDelete, MallCatalogImport, MallPacketArchive,
    MallArchiveRead, MallHistoryRead, MallLimitsRead,
    MallBalance, MallPending, MallPurchase, MallClaimPrepared, MallAccountCatalog,
    GroundRead, GroundExpire, SceneEffectsRead, ProducedEventsRead,
    EidolonRead, EidolonAcquirePrepared, EidolonTeam, EidolonSummon, EidolonRecall,
    EidolonRenew, EidolonWashPrepared, EidolonFinishWash, EidolonRelease,
    GmAccountList, GmCharacterList, GmCharacterDetail, GmGrantReplay, GmGrantHistory,
    GmGrantPrepared, GuildCurrencySnapshot,
    QuestRead, QuestActiveRead, QuestFactsRead, QuestObjectivesRead,
    QuestEventRead, QuestEventComplete,
    CharacterBuffRead, HotbarRead, CurrencyRead,
    MallArchivedActivitiesImport, RuntimeLegacyMallImport,
    HotbarSave, CurrencySet, SceneBuffSave, SceneBuffRemove,
    PersistentItemEffectsSave, SceneEffectTransitions, ProducedEventsSave, ProducedEventComplete,
    GroundExpiryCandidates, QuestInventoryGoalsRead, QuestItemTransfersRead,
    SessionInitialize, StrengtheningInitialGold,
    GmQuestRetestPreview, GmQuestRetestApply,
    GmOfflineMapMovePreview, GmOfflineMapMoveApply,
    AccountBankRead, AccountBankTransferPrepared,
    AccountCardRead, AccountCardLearn, AccountCardEdit,
    GuardianRead, GuardianChange,
    GuildRead, GuildCreate,
    PlayerMailPending, PlayerMailSend, PlayerMailImport, GuildUpdate, PlayerMailClaim
}

public enum ArchiveStoreKind { Business, Mall }
public enum ArchiveBusinessStatus { Read, Committed, Rejected, Processing, CommitUnknown, Conflict }

public sealed record ArchiveBusinessCall(ArchiveBusinessOperation Operation, ArchiveStoreKind Store,
    JsonElement Arguments, Guid OperationId, string CanonicalPayloadHash,
    ArchiveOwnerIdentity[] Participants)
{
    public Guid ProducerGameInstanceId { get; init; }
    public long AccountId { get; init; }
    public long CharacterId { get; init; }
    public ArchiveBusinessBaseline[] Baselines { get; init; } = [];
    public ArchiveBusinessCallMode Mode { get; init; }
    public int PayloadSchemaVersion { get; init; } = ArchiveProtocol.CurrentPayloadSchemaVersion;
}
public enum ArchiveBusinessCallMode { Execute, Resolve, Confirm, RejectUncommitted }
public sealed record ArchiveBusinessBaseline(ArchiveOwnerIdentity Owner, long AssetVersion, long SavedSequence);

public sealed record ArchiveBusinessResult(ArchiveBusinessOperation Operation, Guid OperationId,
    string CanonicalPayloadHash, ArchiveBusinessStatus Status, JsonElement Value,
    string? FailureKind = null, string? Diagnostic = null)
{
    // Optional for historical receipts. This proof and Value are persisted in
    // the same transaction as the order and inventory, before any reply.
    public ArchiveInventoryCommit? InventoryCommit { get; init; }
}
public sealed record ArchiveInventoryCommit(ArchiveBusinessBaseline Before, long AssetVersion,
    long SavedSequence, string? BeforeInventoryHash, string? AfterInventoryHash);

public sealed record ArchiveBusinessResolve(ArchiveBusinessOperation Operation, ArchiveStoreKind Store,
    Guid OperationId, string CanonicalPayloadHash, ArchiveOwnerIdentity[] Participants);
