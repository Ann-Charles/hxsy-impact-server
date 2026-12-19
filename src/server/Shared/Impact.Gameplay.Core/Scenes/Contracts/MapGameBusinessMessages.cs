using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// An original Map input, not a client-supplied owner, snapshot or transaction.
// The real reservation and all callbacks remain inside Map.
public enum MapGameBusinessSourceKind { NativeInput = 1, RecoveryTick = 2, ItemCastCompletion = 3, SceneEventStep = 4, SceneEventProduction = 5, ManagementPresentation = 6 }
public enum MapGameBusinessSourceAccess { Exclusive = 0, AssetObservation = 1 }
public sealed record MapGameNpcFact(SharedSceneActor Actor, SceneNpcInteractionContext Authority);
public sealed record MapGameBusinessFacts(uint CurrentHp, uint MaxHp, uint CommittedMaxHp,
    ushort Level, float FuryPercent, long CapturedUtcMs, int RandomSeed, ScenePoint Position,
    SceneKnownEnchantState Enchants, IReadOnlyList<MapGameNpcFact> Npcs)
{
    public double QuestExperienceBonus { get; init; }
    public bool GodMode { get; init; }
    public bool InCombat { get; init; }
    public SceneDeathEvent? PlayerDeath { get; init; }
    public long PlayerReviveSequence { get; init; }
    public long MovementStopSequence { get; init; }
    public uint MovementEpoch { get; init; }
    public long BeforeAssetRevision { get; init; }
    public int SceneEventProductionOutstanding { get; init; }
    public MapGameItemCast? CompletedItemCast { get; init; }
    public ToolTargetAuthority? ToolTarget { get; init; }
    public uint GmTargetActorId { get; init; }
    public Guid GmTargetIncarnation { get; init; }
    public bool CharacterProgressAllowed { get; init; }
    public bool ItemsAllowed { get; init; }
    public MapGameSelfItemFact? SelfItem { get; init; }
    public SceneEidolonState? Eidolon { get; init; }
    public uint EidolonComboCooldownTenths { get; init; }
    public IReadOnlyList<SceneEidolonRetirement> EidolonRetirements { get; init; } = [];
    public MapGameWeaponClassReset? WeaponClassReset { get; init; }
    public MapGameTransferIntent? Transfer { get; init; }
    public SceneTransportDestination? TransferDestination { get; init; }
}
public sealed record MapGameBusinessRequest(Guid OperationId, MapRouteBinding Binding, long ReceiveSequence,
    byte[] Plaintext, MapGameBusinessFacts Facts)
{
    public long SourceSequence { get; init; }
    public MapGameBusinessSourceAccess SourceAccess { get; init; }
    public MapGameBusinessSourceKind Kind { get; init; } = MapGameBusinessSourceKind.NativeInput;
    public MapSceneEventStep? EventStep { get; init; }
    public MapSceneEventProduction? Production { get; init; }
    public LocalGmPresentation? Presentation { get; init; }
}
// The original full request remains frozen in its real Map action. A Game
// proposal refers to that exact source; it cannot create or replace one.
public sealed record MapGameBusinessSourceReference(Guid OperationId, MapRouteBinding Binding,
    long SourceSequence, long BeforeAssetRevision, ServicePayloadIdentity FixedProposal);
public sealed record MapGameLocalCompletionRequest(MapGameBusinessSourceReference Source,
    CommonCoordinatorSnapshot Completed, MapAssetUpdate Update)
{
    public void Validate()
    {
        if (Source is null || Completed is null || Update is null) throw new InvalidDataException("Game local completion is incomplete.");
        var plan = Completed.Plan;
        var identity = plan.Identity;
        var participant = CommonParticipantIdentity.ForCharacter(identity.Owner);
        if (plan.Participants.Count != 1 || plan.Participants[0] != participant
            || plan.CapacityClass != CommonOperationCapacityClass.Data)
            throw new InvalidDataException("Game local completion changed its unique real Game participant or capacity class.");
        if (identity.Consistency != CommonConsistency.OrdinaryMemory || identity.DurableRoot is not null
            || Completed.OwnerSubmitSequence <= 0 || Completed.Progress.Identity != identity || Completed.Progress.DurableCommit is not null)
            throw new InvalidDataException("Game local completion changed its ordinary-memory identity, prefix or progress.");
        ValidateSourceUpdate(Source, identity, Update);
        if (Completed.Progress.LastCertainPhase == CommonOperationPhase.Finalized)
        {
            // This uses the same whole-chain validation as joint completion,
            // targeting the one real Game participant rather than inventing Map.
            MapCommonReleaseRequest.FromCompleted(Completed, participant).Validate();
            return;
        }
        if (Completed.Progress.LastCertainPhase != CommonOperationPhase.Aborted
            || Completed.Progress.Phase != CommonOperationPhase.Aborted || Completed.Completion is not null
            || Completed.Finalize is not null || Completed.Applied.Count != 0 || Completed.Finalized.Count != 0
            || Completed.CompletionConfirmed.Count != 0 || Completed.Decision is not { Decision: CommonDecisionKind.Abort } decision
            || decision.Plan.Identity != identity || decision.Plan.Participants.Count != 1 || decision.Plan.Participants[0] != participant
            || decision.Plan.CapacityClass != CommonOperationCapacityClass.Data || decision.DurableCommit is not null
            || Completed.Prepared.Count != decision.Prepared.Count || Completed.Prepared.Any(value => !decision.Prepared.Contains(value))
            || Completed.Aborted.Count != 1 || Completed.Aborted[0].Identity != identity
            || Completed.Aborted[0].Participant != participant || Completed.Aborted[0].DecisionId != decision.DecisionId)
            throw new InvalidDataException("Game local Abort lacks its real unique Game terminal receipt.");
    }

    // The full retained Map source and its hash remain unchanged. Game's latest
    // projection baseline can have advanced while this source awaited its turn;
    // a character-only result changes no Map facets and therefore binds its
    // expected watermark to the original captured Map source, not that later
    // Game baseline. The resulting Game watermark still advances monotonically.
    // This runs before admitting/committing a new local plan. Never use it to
    // rewrite an already frozen terminal request during transport recovery.
    public static MapAssetUpdate BindSourceWatermark(CommonOperationIdentity identity,
        MapGameBusinessRequest source, MapAssetUpdate update)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(update);
        if (update.ExpectedAssetRevision < 0)
            throw new InvalidDataException("Game local candidate has a negative original projection watermark.");
        var reference = new MapGameBusinessSourceReference(source.OperationId, source.Binding,
            source.SourceSequence, source.Facts.BeforeAssetRevision, identity.FixedProposal);
        var result = update with { ExpectedAssetRevision = source.Facts.BeforeAssetRevision };
        ValidateSourceUpdate(reference, identity, result);
        return result;
    }

    private static void ValidateSourceUpdate(MapGameBusinessSourceReference source,
        CommonOperationIdentity identity, MapAssetUpdate update)
    {
        if (source.OperationId != identity.OperationId || source.Binding.Owner != identity.Owner || source.Binding.Actor != identity.Actor
            || source.FixedProposal != identity.FixedProposal || source.SourceSequence <= 0 || source.BeforeAssetRevision < 0
            || update.OperationId != identity.OperationId || update.Owner != identity.Owner || update.Actor != identity.Actor)
            throw new InvalidDataException("Game local completion changed its exact retained Map source, actor or proposal.");
        if (update.ExpectedAssetRevision < 0 || update.ExpectedAssetRevision > source.BeforeAssetRevision
            || update.AssetRevision < source.BeforeAssetRevision)
            throw new InvalidDataException($"Game local completion asset watermarks changed: source={source.BeforeAssetRevision}; "
                + $"expected={update.ExpectedAssetRevision}; result={update.AssetRevision}.");
        if (update.ExpectedProjectionRevision < 0 || update.ProjectionRevision != update.ExpectedProjectionRevision
            || MapAssetProjection.HasProjectionChanges(update) || MapAssetProjection.HasSceneMutations(update.SceneChange)
            || update.GroundAdded.Count != 0 || update.GroundRemoved.Count != 0)
            throw new InvalidDataException("Game local completion changed its Map projection, scene or ground result.");
    }
}
public sealed record MapGameWeaponClassReset(Guid CutId, uint BeforeMainMask, uint BeforeSecondaryMask,
    uint AfterMainMask, uint AfterSecondaryMask, string FixedTraceHash);

public sealed record MapGameSceneChange
{
    public MapGameSceneCapabilities? Capabilities { get; init; }
    public uint? CurrentHp { get; init; }
    public bool? GodMode { get; init; }
    public ScenePoint? Position { get; init; }
    public uint? PositionEpoch { get; init; }
    public ItemRecoveryState? Recovery { get; init; }
    public IReadOnlyList<ItemBuffState>? ItemBuffs { get; init; }
    public IReadOnlyList<uint> RemoveEffects { get; init; } = [];
    public SceneNpcInteractionContext? NpcAuthority { get; init; }
    public bool RequireOutOfCombat { get; init; }
    public MapGameItemCast? StartItemCast { get; init; }
    public IReadOnlyList<ItemRecoveryTick> RecoveryTicks { get; init; } = [];
    public bool ResetFury { get; init; }
    public MapGameWeaponClassReset? WeaponClassReset { get; init; }
    public MapGameToolRemoval? ToolRemoval { get; init; }
    public MapGameSelfItemInstallation? SelfItem { get; init; }
    public MapSceneEventStepResult? EventStep { get; init; }
    public MapGameTransferIntent? Transfer { get; init; }
    public MapSceneEventProduction? Production { get; init; }
    public EidolonSceneChange? Eidolon { get; init; }
}
public sealed record MapGameBusinessResult(Guid OperationId, bool Handled, bool Accepted,
    string Diagnostic, CommonCompletionProof? Completion)
{
    public bool RejectedBeforeAdmission { get; init; }
    public byte[][] RejectionFrames { get; init; } = [];
    public MapGameTransferIntent? Transfer { get; init; }
}
public sealed record MapGameTransferIntent(Guid Identity, ushort MapClientId, uint AreaId,
    uint EntryEventId, long InstanceId, bool Automatic)
{
    public CharacterLocation? Destination { get; init; }
}
public sealed record MapGameBusinessResolveRequest(MapRouteBinding Binding, Guid OperationId,
    long SourceSequence, string SourceHash);

public static class MapGameBusinessMessages
{
    // Message-only membership describes a shared transport surface. Native
    // routing must qualify the inner operation before creating business work.
    public static bool Contains(byte[] plaintext)
    {
        if (plaintext.Length < 2) return false;
        var message = new PacketReader(plaintext).U16();
        if (message != SharedWindowCommandPackets.RequestMessage) return Contains(message);
        var operation = SharedWindowCommandPackets.ReadOperation(plaintext);
        return operation == NewbieBenefitPackets.ClaimOperation || FashionAbilityPackets.Handles(operation);
    }

    // The same admitted business message must carry nearby NPC facts to Game;
    // missing facts must not be mistaken for an actually distant banker.
    public static bool RequiresNpcFacts(ushort message) => message is
        NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage
        or NpcInteractionPackets.BuyMessage or QuestPackets.OperationMessage
        or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage
        or InventoryRequests.BankOrganizeMessage;

    public static bool Contains(ushort message) => message == NewbieBenefitPackets.Request || MailboxPackets.Handles(message) || WeaponGemPackets.Handles(message)
        || message == CardCollectionPackets.EditMessage || GuardianPackets.Handles(message) || message == AchievementPackets.QueryMessage || message == GuildPackets.CreateMessage
        || message is EidolonRequests.SpaceMessage or EidolonRequests.GenericMessage or EidolonRequests.GenericCloseMessage or HotbarPackets.UpdateMessage
        or QuestTrackingPackets.UpdateMessage
        or QuestTransportPackets.RequestMessage
        or TransportPackets.RequestMessage
        or SceneGatewayActivationPackets.RequestMessage
        or SceneClientTriggerPackets.CompleteMessage
        or PlayerStatPointPackets.AllocateRequest or PlayerStatPointPackets.ResetRequest
        or AdventureRoadPackets.LearnRequest or AdventureRoadPackets.ResetRequest
        or WeaponExpertPackets.ChangeRequest or WeaponExpertPackets.LearnRequest or WeaponExpertPackets.ResetRequest
        or WeaponInfusionPackets.RequestMessage
        or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage
        or InventoryRequests.OrganizeMessage or InventoryRequests.BankOrganizeMessage or StrengtheningPackets.RequestMessage
        or ItemUseRequests.NormalMessage or ItemUseRequests.BatchMessage or QuestPackets.OperationMessage or QuestTeachingPackets.CompleteRequest
        or NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage
        or NpcInteractionPackets.BuyMessage or GmChatPackets.RequestMessage
        or PlayerChatPackets.TextRequest or PlayerChatPackets.PositionRequest
        or CharacterAppearancePackets.Request or EquipmentPresetPackets.SwitchRequestMessage
        or HudPanelPackets.RequestMessage or TreasureIndexRequests.ExchangeMessage;
}
