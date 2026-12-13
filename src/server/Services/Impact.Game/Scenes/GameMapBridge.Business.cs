using System.Collections.Concurrent;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private sealed class BusinessWork(MapGameBusinessRequest source, string hash, Task<MapGameBusinessResult> work, long bytes)
    {
        internal MapRouteBinding Binding { get; } = source.Binding;
        internal long SourceSequence { get; } = source.SourceSequence;
        internal string Hash { get; } = hash;
        internal Task<MapGameBusinessResult> Work { get; } = work;
        internal long Bytes { get; } = bytes;
    }
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, Character> businessCharacters = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, GameQuestBusinessSession> businessSessions = new();
    private readonly ConcurrentDictionary<Guid, BusinessWork> businessWork = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, long> businessPrefixes = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, (long Sequence, Guid Root)> businessLatestSources = new();
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, IReadOnlyDictionary<ushort, ushort>> businessSkills = new();
    private readonly Queue<Guid> businessReceiptOrder = new();
    private long businessRetainedBytes;

    private Task<MapGameBusinessResult> AdmitBusiness(MapGameBusinessRequest source)
    {
        RequireOwnerActor(source.Binding.Owner, source.Binding.Actor);
        var nativeGateway = source.Kind == MapGameBusinessSourceKind.NativeInput
            && SceneGatewayActivationPackets.IsRequest(source.Plaintext);
        var nativeClientTrigger = source.Kind == MapGameBusinessSourceKind.NativeInput
            && SceneClientTriggerPackets.IsCompletion(source.Plaintext);
        if (!routes.TryGetValue(source.Binding.Connection, out var route) || !route.Admission.IsCompletedSuccessfully
            || route.Admission.Result.Binding != source.Binding || route.Retirement is not null
            || source.OperationId == Guid.Empty || source.SourceSequence <= 0 || source.Plaintext.Length > 65536
            || !Enum.IsDefined(source.Kind) || !Enum.IsDefined(source.SourceAccess)
            || (source.Kind == MapGameBusinessSourceKind.ManagementPresentation) != (source.Presentation is not null)
            || source.Kind == MapGameBusinessSourceKind.ManagementPresentation && source.Plaintext.Length != 0
            || source.SourceAccess == MapGameBusinessSourceAccess.AssetObservation
                && (source.Kind != MapGameBusinessSourceKind.NativeInput || !MapBusinessSourcePolicy.IsAssetObservation(source.Plaintext))
            || (source.Kind == MapGameBusinessSourceKind.SceneEventStep) != (source.EventStep is not null)
            || (source.Kind == MapGameBusinessSourceKind.SceneEventProduction || nativeGateway || nativeClientTrigger) != (source.Production is not null)
            || source.Kind is MapGameBusinessSourceKind.NativeInput or MapGameBusinessSourceKind.ItemCastCompletion
                && source.Plaintext.Length < 2
            || source.Kind is MapGameBusinessSourceKind.RecoveryTick or MapGameBusinessSourceKind.SceneEventStep
                or MapGameBusinessSourceKind.SceneEventProduction && source.Plaintext.Length != 0
            || source.Kind == MapGameBusinessSourceKind.NativeInput && source.ReceiveSequence < 2)
            throw new InvalidDataException("Game business requires the original acquired ready actor route and source.");
        var hash = Hash(source);
        var bytes = businessWork.ContainsKey(source.OperationId) ? 0
            : checked(ArchiveJson.Canonicalize(ArchiveJson.ToElement(source)).LongLength * 2
                + server.MapAssets.EstimateCommonPreparationBytes(source.Binding.Owner) + 16384);
        lock (ingress)
        {
            if (businessWork.TryGetValue(source.OperationId, out var prior))
            {
                if (prior.Hash != hash) throw new InvalidDataException("Game business replay changed its original fixed body.");
                return prior.Work;
            }
            if (source.SourceSequence != businessPrefixes.GetValueOrDefault(source.Binding.Owner) + 1)
                throw new InvalidDataException("Game business is outside its actor's original next source prefix.");
            if (businessLatestSources.TryGetValue(source.Binding.Owner, out var latest) && latest.Sequence == source.SourceSequence)
                throw new InvalidDataException("The admitted original actor source cannot be replaced by a different business root.");
            TrimBusinessReceipts();
            if (businessWork.Count >= 8192 || bytes > 64L * 1024 * 1024 - businessRetainedBytes)
            {
                var rejected = Task.FromResult(new MapGameBusinessResult(source.OperationId, true, false,
                    "Game business rejected before common admission by its bounded recovery capacity.", null)
                {
                    RejectedBeforeAdmission = true,
                    RejectionFrames = source.Plaintext.Length >= 2
                        ? [RequestFailurePackets.Failure(new PacketReader(source.Plaintext).U16())] : []
                });
                // A tiny negative semantic receipt retains the original hash
                // and next source prefix, without a proposal or new random roll.
                businessWork[source.OperationId] = new(source, hash, rejected, 2048);
                businessLatestSources[source.Binding.Owner] = (source.SourceSequence, source.OperationId);
                businessRetainedBytes += 2048; businessReceiptOrder.Enqueue(source.OperationId);
                businessPrefixes[source.Binding.Owner] = source.SourceSequence;
                return rejected;
            }
            var work = BusinessCoreAsync(source);
            businessLatestSources[source.Binding.Owner] = (source.SourceSequence, source.OperationId);
            businessWork[source.OperationId] = new(source, hash, work, bytes); businessRetainedBytes += bytes;
            businessReceiptOrder.Enqueue(source.OperationId);
            return work;
        }
    }
    private MapGameBusinessResult? ResolveBusiness(MapGameBusinessResolveRequest source)
    {
        RequireOwnerActor(source.Binding.Owner, source.Binding.Actor);
        if (!businessWork.TryGetValue(source.OperationId, out var prior)) return null;
        if (prior.Hash != source.SourceHash || prior.Binding != source.Binding
            || prior.SourceSequence != source.SourceSequence)
            throw new InvalidDataException("Game business observation changed its original source.");
        return prior.Work.IsCompletedSuccessfully ? prior.Work.Result : null;
    }
    private void TrimBusinessReceipts()
    {
        if (businessReceiptOrder.Count > Math.Max(4096, businessWork.Count * 2))
        {
            var retained = businessReceiptOrder.Where(businessWork.ContainsKey).ToArray();
            businessReceiptOrder.Clear(); foreach (var root in retained) businessReceiptOrder.Enqueue(root);
        }
        // The Map FIFO submits no next source until this receipt settles. Keep
        // the most recent source of each owner even under cross-role traffic.
        var scanned = businessReceiptOrder.Count;
        while (scanned-- > 0 && (businessWork.Count >= 4096 || businessRetainedBytes >= 32L * 1024 * 1024))
        {
            var id = businessReceiptOrder.Dequeue();
            if (!businessWork.TryGetValue(id, out var value)) continue;
            if (!value.Work.IsCompletedSuccessfully
                || value.SourceSequence >= businessPrefixes.GetValueOrDefault(value.Binding.Owner))
            { businessReceiptOrder.Enqueue(id); continue; }
            if (businessWork.TryRemove(id, out _))
                businessRetainedBytes -= value.Bytes;
        }
    }

    private async Task<MapGameBusinessResult> BusinessCoreAsync(MapGameBusinessRequest source)
    {
        await Task.Yield();
        var owner = source.Binding.Owner;
        if (!businessCharacters.TryGetValue(owner, out var character))
            throw new InvalidDataException("The original selected Game character has not been retained.");
        var message = source.Kind is MapGameBusinessSourceKind.RecoveryTick or MapGameBusinessSourceKind.SceneEventStep
            or MapGameBusinessSourceKind.SceneEventProduction or MapGameBusinessSourceKind.ManagementPresentation
            ? (ushort)0 : new PacketReader(source.Plaintext).U16();
        uint? windowOperation = message == SharedWindowCommandPackets.RequestMessage
            ? SharedWindowCommandPackets.ReadOperation(source.Plaintext) : null;
        var newbieClaim = windowOperation == NewbieBenefitPackets.ClaimOperation;
        var fashion = windowOperation is { } op && FashionAbilityPackets.Handles(op);
        var nextSession = new GameQuestBusinessSession();
        var sessionUpdated = false;
        if (!server.MapAssets.TryRead(owner.Key.AccountId, owner.Key.CharacterId, out var observed) || observed is null)
            throw new InvalidDataException("The original business role memory is unavailable.");
        var skills = businessSkills.GetValueOrDefault(owner) ?? server.MapSkills?.GetLevelAbilities(
            observed.Profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue)
            ?? new Dictionary<ushort, ushort>();
        PlayerRevivePoint? gmRevivePoint = null;
        if (message == GmChatPackets.RequestMessage && source.Facts.CurrentHp == 0 && source.Facts.PlayerDeath is not null)
        {
            try
            {
                gmRevivePoint = server.MapReviveServices?.Points.Resolve(observed.Profile,
                    server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey),
                    new(source.Binding.Actor.Scene.MapKey, source.Binding.Actor.Scene.InstanceId));
            }
            catch (InvalidDataException) { /* The GM planner rejects the absent canonical capability before commit. */ }
        }
        byte[][] rejection = message == 0 ? [] : [RequestFailurePackets.Failure(message)];
        PlayerChatRequest? chat = null;
        MapAssetView? resultView = null;
        IReadOnlyDictionary<ushort, ushort>? nextTemporarySkills = null;
        var accountBankFrames = await AccountModuleBusinessAsync(source, message).ConfigureAwait(false)
            ?? await AccountBankBusinessAsync(source, message).ConfigureAwait(false);
        AccountBankSnapshot? openingBank = null;
        byte[][] openingBankFrames = [];
        if (message is NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage)
        {
            var current = businessSessions.GetValueOrDefault(owner);
            var target = message == NpcInteractionPackets.InteractMessage ? NpcInteractionPackets.ReadActor(Body(source)) : current?.NextTargetActorId;
            if (source.Facts.Npcs.Any(n => n.Actor.ActorId == target && server.MapNpcInteractions?.IsBankNpc(n.Authority.BiologyId) == true))
                openingBank = server.MapAccountBank.Read(owner.Key.AccountId, owner.Key.CharacterId);
            if (openingBank is not null) openingBankFrames = AccountBankOpeningFrames(owner, openingBank);
        }
        try
        {
            var proof = await ExecuteCommon(source.OperationId, owner, source.Binding.Actor, MapCommonKind.GameBusiness, source,
                context =>
                {
                    try
                    {
                        // Map owns a projection watermark, never Game's latest
                        // bag/currency sequence. The exact actor/source is
                        // still qualified by the retained native reservation.
                        if (source.Facts.BeforeAssetRevision < 0 || context.State.LocalSequence < source.Facts.BeforeAssetRevision
                            || context.State.OwnerEpoch != owner.Epoch)
                            throw new InvalidDataException("Original Game business asset source revision or owner epoch changed.");
                        CharacterAssetMutation<MapAssetView> planned;
                        if (accountBankFrames is not null)
                            planned = NoBusinessChange(context, accountBankFrames);
                        else if (source.Kind == MapGameBusinessSourceKind.ManagementPresentation)
                        {
                            var presentation = GameGmPresentationBusiness.Prepare(source.Presentation!, character,
                                source.Binding.Actor.ActorId, server.MapGmModelActions);
                            planned = NoBusinessChange(context, presentation.Frames);
                            planned = planned with { Result = planned.Result with { SceneChange = new() { RequireOutOfCombat = true } } };
                        }
                        else if (source.Kind == MapGameBusinessSourceKind.SceneEventProduction
                            || message is SceneGatewayActivationPackets.RequestMessage or SceneClientTriggerPackets.CompleteMessage)
                            planned = new GameSceneEventBusiness(server).Produce(context, source, character);
                        else if (source.Kind == MapGameBusinessSourceKind.SceneEventStep)
                            planned = new GameSceneEventBusiness(server).Plan(context, source, character);
                        else if (source.Kind == MapGameBusinessSourceKind.RecoveryTick)
                            planned = AddEidolonRetirementFrames(new GameEquipmentItemBusiness(server).AdvanceRecovery(context, source), source);
                        else if (newbieClaim)
                            planned = new GameNewbieBenefitBusiness(server).Plan(context, source, Body(source));
                        else if (fashion)
                            planned = new GameFashionAbilityBusiness(server).Plan(context, character, source, Body(source));
                        else if (message == CharacterAppearancePackets.Request)
                        {
                            if (server.MapCharacterAppearance is not { } appearances || !source.Facts.CharacterProgressAllowed
                                || source.Facts.InCombat || source.Facts.CurrentHp == 0)
                                throw new InvalidDataException("appearance-player-busy-or-unavailable");
                            var selection = CharacterAppearancePackets.Read(Body(source));
                            var mutation = appearances.Plan(context, character.Id, selection);
                            var accepted = mutation.Result;
                            planned = GameEquipmentItemBusiness.MapMutation(context, mutation,
                                [CharacterAppearancePackets.State(source.Binding.Actor.ActorId, accepted)],
                                new() { RequireOutOfCombat = true });
                        }
                        else if (message == EquipmentPresetPackets.SwitchRequestMessage)
                        {
                            if (!source.Facts.CharacterProgressAllowed || source.Facts.InCombat || source.Facts.CurrentHp == 0)
                                throw new InvalidDataException("equipment-preset/player-busy-or-unavailable");
                            var targetGroup = EquipmentPresetPackets.ReadGroup(Body(source));
                            var switched = context.State.Profile with { ActiveEquipmentGroup = targetGroup };
                            var rebuilt = GameEquipmentProjection.Recalculate(server.MapWeapons, switched,
                                context.State.Inventory, context.State.Inventory,
                                source.Facts.CurrentHp, source.Facts.MaxHp, source.Facts.CommittedMaxHp, source.Facts.FuryPercent);
                            var changed = targetGroup != context.State.Profile.ActiveEquipmentGroup
                                || rebuilt.PersistentProfile != context.State.Profile;
                            var mutation = new CharacterAssetMutation<ushort>(context.State.Inventory, rebuilt.PersistentProfile, targetGroup)
                            { Changed = changed };
                            planned = GameEquipmentItemBusiness.MapMutation(context, mutation,
                                [EquipmentPresetPackets.Switched(targetGroup)],
                                new() { RequireOutOfCombat = true });
                        }
                        else if (message == HudPanelPackets.RequestMessage)
                        {
                            var (mode, panelId) = HudPanelPackets.ReadRequest(Body(source));
                            var actorId = source.Binding.Actor.ActorId;
                            if (mode == 0)
                            {
                                planned = NoBusinessChange(context,
                                    [HudPanelPackets.ListSnapshot(actorId, 0, context.State.Profile.EffectiveUnlockedHudPanels)]);
                            }
                            else
                            {
                                if (panelId == 0 || server.BenefitResources.GetByClientId("C_Panel.ini", panelId).Count == 0)
                                    throw new InvalidDataException($"hud-panel/unknown-panel/id={panelId}");
                                if (!context.State.Profile.EffectiveUnlockedHudPanels.Contains(panelId))
                                    throw new InvalidDataException($"hud-panel/not-unlocked/id={panelId}");
                                var updated = context.State.Profile with { HudPanelId = panelId };
                                var mutation = new CharacterAssetMutation<ushort>(context.State.Inventory, updated, panelId)
                                { Changed = panelId != context.State.Profile.HudPanelId };
                                planned = GameEquipmentItemBusiness.MapMutation(context, mutation,
                                    [HudPanelPackets.ActiveChanged(actorId, panelId)]);
                            }
                        }
                        else if (message == QuestTrackingPackets.UpdateMessage)
                            planned = GameQuestTrackingBusiness.Plan(context, Body(source), skills);
                        else if (message == QuestTransportPackets.RequestMessage)
                            planned = PlanQuestNpcTransport(context, source);
                        else if (message == TransportPackets.RequestMessage)
                            planned = PlanWorldTransport(context, source);
                        else if (message == EidolonRequests.SpaceMessage)
                            planned = PlanEidolon(context, source);
                        else if (message == EidolonRequests.GenericMessage)
                            planned = PlanEidolonFeed(context, source);
                        else if (message == EidolonRequests.GenericCloseMessage)
                        {
                            if (EidolonRequests.ParseWord(Body(source)) != 112) throw new InvalidDataException("Unsupported partner close operation.");
                            planned = NoBusinessChange(context, []);
                        }
                        else if (GameInventoryBusiness.Handles(message))
                        {
                            var businessSession = businessSessions.GetValueOrDefault(owner);
                            var shopContext = businessSession?.ShopContext;
                            planned = new GameInventoryBusiness(server.MapInventory, server.MapWeapons, server.MapShopPurchases)
                                .Plan(message, Body(source), context, character.Id,
                                    new(source.Facts.CurrentHp, source.Facts.MaxHp, source.Facts.CommittedMaxHp, source.Facts.FuryPercent,
                                        source.Facts.RandomSeed, shopContext, source.Facts.Npcs.Select(value => value.Authority).ToArray())
                                    { BankContext = businessSession?.BankContext }).Mutation;
                        }
                        else if (GameStatPointBusiness.Handles(message))
                            planned = new GameStatPointBusiness(server.MapStatPoints)
                                .Plan(message, Body(source), context, character, source.Facts);
                        else if (GameAdventureRoadBusiness.Handles(message))
                            planned = new GameAdventureRoadBusiness(server.MapRoads)
                                .Plan(message, Body(source), context, character, source.Facts);
                        else if (WeaponGemPackets.Handles(message))
                            planned = new GameWeaponGemBusiness(server.MapInventory, server.MapWeapons, server.MapGems)
                                .Plan(message, Body(source), context, source);
                        else if (GameWeaponExpertBusiness.Handles(message))
                            planned = new GameWeaponExpertBusiness(server.MapExpert)
                                .Plan(message, Body(source), context, character, source);
                        else if (message == WeaponInfusionPackets.RequestMessage)
                            planned = PlanWeaponInfusion(context, source);
                        else if (GameEquipmentItemBusiness.Handles(message))
                            planned = new GameEquipmentItemBusiness(server).Plan(message, Body(source), context, source, character);
                        else if (message == AchievementPackets.QueryMessage)
                        {
                            Body(source).End();
                            planned = GameEquipmentItemBusiness.MapMutation(context, new CharacterAssetMutation<bool>(
                                context.State.Inventory, context.State.Profile, true) { Changed = false },
                                [AchievementPackets.State(context.State.Profile.Achievements,
                                    server.MapAchievements.Points(context.State.Profile.Achievements)),
                                    AchievementPackets.Titles(context.State.Profile.Achievements)]);
                        }
                        else if (MailboxPackets.Handles(message))
                            planned = new GameMailboxBusiness(server.MapInventory).Plan(message, Body(source), context,
                                character.Id, source.Facts.CapturedUtcMs);
                        else if (GameQuestBusiness.Handles(message))
                        {
                            var currentSession = businessSessions.GetValueOrDefault(owner) ?? new();
                            var targetId = message == NpcInteractionPackets.InteractMessage
                                ? NpcInteractionPackets.ReadActor(Body(source)) : currentSession.NextTargetActorId;
                            var npc = source.Facts.Npcs.SingleOrDefault(value => value.Actor.ActorId == targetId);
                            var quest = new GameQuestBusiness(server.MapQuestServices ?? throw new InvalidDataException("Canonical quests are unavailable."),
                                server.MapNpcInteractions ?? throw new InvalidDataException("Canonical NPC menus are unavailable."), server.MapInventory, server.MapSkills)
                                .Plan(context, character, currentSession, message, Body(source),
                                    GameQuestSceneFacts.Capture(source, npc, skills));
                            nextSession = quest.Result.NextSession;
                            sessionUpdated = true;
                            if (nextSession.BankContext is not null && openingBank is not null
                                && quest.Result.Frames.Any(frame => new PacketReader(frame).U16() == BankPackets.OpenMessage))
                            {
                                quest = quest with { Result = quest.Result with { Frames = quest.Result.Frames.SelectMany(frame =>
                                    new PacketReader(frame).U16() == BankPackets.OpenMessage
                                        ? openingBankFrames.Append(frame)
                                        : new[] { frame }).ToArray() } };
                            }
                            var transfer = (quest.Quests ?? context.State.Quests).SceneTransfers
                                .SingleOrDefault(value => !value.Completed && !context.State.Quests.SceneTransfers.Any(old => old.Identity == value.Identity));
                            var rewardFrames = QuestEidolonRewardFrames(source.Binding.Owner, context.State.Profile, quest.Profile);
                            planned = GameEquipmentItemBusiness.MapMutation(context, quest, [.. rewardFrames, .. quest.Result.Frames], new()
                            {
                                NpcAuthority = quest.Result.NpcAuthority,
                                RemoveEffects = quest.Result.RemoveEffects,
                                Transfer = transfer is null ? null : new(transfer.Identity, transfer.MapId, transfer.AreaId,
                                    transfer.EntryEventId, transfer.InstanceId, true)
                                { Destination = transfer.Destination },
                                Capabilities = new()
                                {
                                    QuestEvents = quest.Result.SceneEvents,
                                    QuestStatuses = (quest.Quests ?? context.State.Quests).Progress.ToDictionary(pair => pair.Key, pair => pair.Value.Status),
                                    BodyType = context.State.Appearance?.BodyType
                                }
                            });
                        }
                        else if (message == GmChatPackets.RequestMessage)
                        {
                            var words = GameChatBusiness.ReadGmWords(Body(source));
                            if (GameChatBusiness.IsHelp(words)) planned = NoBusinessChange(context, GameChatBusiness.HelpFrames());
                            else if (GameGmPresentationBusiness.Handles(words))
                                planned = NoBusinessChange(context, GameGmPresentationBusiness.PrepareChat(words, character,
                                    source.Binding.Actor.ActorId, server.MapGmModelActions)) with
                                {
                                    Result = View(context.State) with
                                    {
                                        BusinessFrames = GameGmPresentationBusiness.PrepareChat(words, character,
                                        source.Binding.Actor.ActorId, server.MapGmModelActions),
                                        SceneChange = new() { RequireOutOfCombat = true }
                                    }
                                };
                            else
                            {
                                var command = LocalGmCommandParser.Parse(words, character.Id);
                                if (command.Command == "map")
                                {
                                    if (!source.Facts.CharacterProgressAllowed || source.Facts.Transfer is not { } intent
                                        || source.Facts.TransferDestination is not { } destination || intent.Identity != source.OperationId
                                        || intent.MapClientId != command.Value || destination.MapId != intent.MapClientId)
                                        throw new InvalidDataException("Map transfer requires its current live actor and qualified fixed destination.");
                                    var transfer = SceneTransferStore.PlanFixedMemory(context.State.Quests, source.OperationId,
                                        destination, intent.InstanceId, source.Facts.CapturedUtcMs);
                                    planned = NoBusinessChange(context, []) with
                                    {
                                        Changed = true,
                                        Quests = transfer.Quests,
                                        Location = transfer.Location,
                                        Result = View(context.State) with
                                        { SceneChange = new() { Transfer = intent, RequireOutOfCombat = true } }
                                    };
                                }
                                else if (GameGmBusiness.IsAssetCommand(command))
                                {
                                    var gm = new GameGmBusiness(server.MapGmGameplay ?? throw new InvalidDataException("Canonical GM gameplay is unavailable."),
                                        server.MapSkills ?? throw new InvalidDataException("Canonical skills are unavailable."), server.MapInventory, server.MapWeapons,
                                        server.MapExpertServices?.Catalog)
                                        .Plan(context, character, command, source.Binding.Actor.ActorId, source.Facts.CurrentHp, source.Facts.FuryPercent, skills,
                                            source.Facts.CharacterProgressAllowed, source.Facts.InCombat);
                                    skills = gm.Result.RegisteredSkills;
                                    planned = GameEquipmentItemBusiness.MapMutation(context, gm, gm.Result.Frames,
                                        gm.Result.RestoreLivingHealth && source.Facts.CurrentHp > 0 ? new() { CurrentHp = gm.Result.LiveProfile!.MaxHp } : null);
                                    planned = planned with { Result = planned.Result with
                                    {
                                        RegisteredSkills = gm.Result.RegisteredSkills,
                                        SceneChange = command.Command == "expert-exp" ? new() { RequireOutOfCombat = true } : planned.Result.SceneChange
                                    } };
                                }
                                else planned = GameGmLiveBusiness.Plan(context, character, command, source, gmRevivePoint);
                            }
                        }
                        else if (message == TreasureIndexRequests.ExchangeMessage)
                        {
                            var exchanges = server.MapTreasureIndexExchanges
                                ?? throw new InvalidDataException("treasure-index-service-unavailable");
                            var exchanged = exchanges.PlanMemory(context, character.Id, TreasureIndexRequests.Read(Body(source)),
                                GlobalPropertyPackets.InitialCapability(GlobalPropertyPackets.AdventureContentThresholdCapability),
                                GlobalPropertyPackets.InitialCapability(GlobalPropertyPackets.AdventureSpecialCurrencyCapability) != 0,
                                source.Facts.CapturedUtcMs);
                            var receipt = exchanged.Result;
                            var frames = InventoryStatePublisher.Prepare(receipt.Before, receipt.After, server.MapInventory.GetDefinition)
                                .Concat(CurrencyStatePublisher.PrepareBalance(receipt.CurrencyKey, receipt.BalanceAfter)).ToArray();
                            planned = GameEquipmentItemBusiness.MapMutation(context, exchanged, frames);
                        }
                        else if (GameChatBusiness.Handles(message))
                        { chat = GameChatBusiness.ParseChat(message, Body(source)); planned = NoBusinessChange(context, []); }
                        else throw new InvalidDataException("Native request has no Game business capability.");
                        // Tracking and hotbar preferences own no scene advancement or
                        // objective refresh and must remain pure AssetObservation writes.
                        var refreshed = message is QuestTrackingPackets.UpdateMessage or HotbarPackets.UpdateMessage
                            || MailboxPackets.Handles(message) && message is not (MailboxPackets.ItemClaimRequest or MailboxPackets.BatchClaimRequest) ? planned
                            : RefreshBusinessQuestGoals(context, planned, source, out nextTemporarySkills);
                        RequireLocalSceneQualification(source, refreshed.Result.SceneChange);
                        if (refreshed.Changed && refreshed.Location is null
                            && refreshed.Result.SceneChange?.Transfer is null
                            && !(refreshed.Quests ?? context.State.Quests).SceneTransfers.Any(value => !value.Completed && !value.Arrived)
                            && LocalSceneRegistry.ValidPosition(source.Facts.Position))
                        {
                            refreshed = refreshed with
                            {
                                Location = new CharacterLocation(FindMapClientId(source.Binding),
                                    source.Binding.Actor.Scene.MapKey, source.Binding.Actor.Scene.InstanceId,
                                    source.Facts.Position, source.Facts.CapturedUtcMs)
                            };
                        }
                        return refreshed;
                    }
                    catch (Exception error) when (BusinessQualificationFailure(error))
                    {
                        if (message == QuestTransportPackets.RequestMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message), ChannelTextPackets.Literal(error.Message)];
                            Console.Error.WriteLine($"Game task transport rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (GameInventoryBusiness.Handles(message))
                        {
                            rejection = new GameInventoryBusiness(server.MapInventory, server.MapWeapons, server.MapShopPurchases)
                                .Rejected(message, Body(source), context.State.Inventory, error);
                            if (message == HotbarPackets.UpdateMessage)
                                Console.Error.WriteLine($"Game hotbar update rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (GameStatPointBusiness.Handles(message))
                        {
                            rejection = GameStatPointBusiness.Rejected(message, context.State.Profile.StatPoints, error);
                            Console.Error.WriteLine($"Game stat point operation rejected: character={character.Id}; message={message}; reason={error.Message}");
                        }
                        else if (GameAdventureRoadBusiness.Handles(message))
                        {
                            rejection = GameAdventureRoadBusiness.Rejected(message, context.State.Profile, error);
                            Console.Error.WriteLine($"Game adventure road operation rejected: character={character.Id}; message={message}; reason={error.Message}");
                        }
                        else if (WeaponGemPackets.Handles(message))
                        {
                            rejection = new GameWeaponGemBusiness(server.MapInventory, server.MapWeapons, server.MapGems)
                                .Rejected(message, context.State, source.Binding.Actor.ActorId, error);
                            Console.Error.WriteLine($"Game weapon gem operation rejected: character={character.Id}; message={message}; reason={error.Message}");
                        }
                        else if (GameWeaponExpertBusiness.Handles(message))
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                .. GameWeaponExpertBusiness.States(source.Binding.Actor.ActorId, context.State.Profile),
                                ChannelTextPackets.Literal("武器专精操作未完成，请确认等级、点数、冷却和战斗状态。")];
                            Console.Error.WriteLine($"Game weapon expert operation rejected: character={character.Id}; message={message}; reason={error.Message}");
                        }
                        else if (GameEquipmentItemBusiness.Handles(message))
                            rejection = new GameEquipmentItemBusiness(server).Rejected(message, Body(source), context.State, source);
                        else if (message == WeaponInfusionPackets.RequestMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                WeaponInfusionPackets.State(source.Binding.Actor.ActorId, context.State.Profile.WeaponInfusion),
                                ChannelTextPackets.Literal("源神注魂操作未完成，请确认教学、槽位和拥有的源神。")];
                            Console.Error.WriteLine($"Game weapon infusion operation rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (newbieClaim)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                GmChatPackets.Reply("[服务器] 豪礼领取失败，请确认进度、背包空间及奖励状态。"),
                                .. NewbieBenefitPackets.Snapshot(server.MapBenefits, context.State)];
                            Console.Error.WriteLine($"Newbie benefit rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (message == TreasureIndexRequests.ExchangeMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message), ChannelTextPackets.Literal(
                                error.Message == "Insufficient currency balance." ? "神域点数或金色神域点数不足。"
                                : error is InventoryOperationException ? "背包空间不足，未扣除兑换费用。"
                                : error.Message == "Not enough eligible inventory items." ? "兑换材料不足。"
                                : "此百科条目暂时无法兑换，未扣除费用。")];
                            Console.Error.WriteLine($"Game treasure-index rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (fashion && server.MapCostumes is { } costumes)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                FashionAbilityPackets.State(context.State.Profile.FashionAbilities, costumes.Catalog.Effect),
                                ChannelTextPackets.Literal(error.Message.StartsWith("fashion-combo/", StringComparison.Ordinal)
                                    ? "此档洗炼的词条规则尚未开放，已保留材料和金币。"
                                    : "时装操作未完成，已恢复当前方案和候选能力。")];
                            Console.Error.WriteLine($"Game fashion operation rejected: character={character.Id}; operation={windowOperation}; reason={error.Message}");
                        }
                        else if (message == CharacterAppearancePackets.Request)
                        {
                            var current = context.State.Appearance ?? CharacterAppearance.Read(character.Appearance);
                            rejection = [RequestFailurePackets.Failure(message),
                                CharacterAppearancePackets.State(source.Binding.Actor.ActorId, current),
                                ChannelTextPackets.Literal(error.Message == "appearance-remove-weapon-and-body-equipment"
                                    ? "请先卸下武器和身体装备，再使用造型更换。" : "造型更换未完成，已恢复当前外观。")];
                            Console.Error.WriteLine($"Game appearance operation rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (message == EquipmentPresetPackets.SwitchRequestMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                EquipmentPresetPackets.Rejected(context.State.Profile.ActiveEquipmentGroup),
                                ChannelTextPackets.Literal("切换装备页未完成，请确认当前不处于战斗或忙碌状态。")];
                            Console.Error.WriteLine($"Game equipment preset switch rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (message == HudPanelPackets.RequestMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                ChannelTextPackets.Literal("切换角色面板未完成，该面板样式尚未解锁或不可用。")];
                            Console.Error.WriteLine($"Game hud panel change rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (message == SceneGatewayActivationPackets.RequestMessage)
                        {
                            rejection = [RequestFailurePackets.Failure(message),
                                ChannelTextPackets.Literal("当前尚未满足进入该区域或副本的条件。")];
                            Console.Error.WriteLine($"Game gateway activation rejected: character={character.Id}; reason={error.Message}");
                        }
                        else if (MailboxPackets.Handles(message)) rejection = MailboxPackets.Rejected(message, error);
                        else if (GameQuestBusiness.Handles(message))
                        {
                            rejection = [RequestFailurePackets.Failure(message), GmChatPackets.Reply("[服务器] 任务操作失败：" + error.Message)];
                            Console.Error.WriteLine($"Game quest operation rejected: character={character.Id}; message={message}; reason={error.Message}");
                        }
                        else if (GameChatBusiness.Handles(message)) rejection = [GmChatPackets.Reply("[服务器] " + error.Message)];
                        throw new InvalidDataException(error.Message, error);
                    }
                },
                (plan, sequence, view) => new(plan, sequence, MapCommonKind.GameBusiness,
                    ProposedAssets: view, BusinessSource: new(source.OperationId, source.Binding,
                        source.SourceSequence, source.Facts.BeforeAssetRevision, plan.Identity.FixedProposal)),
                view => resultView = view).ConfigureAwait(false);
            if (sessionUpdated) businessSessions[owner] = nextSession;
            if (openingBank is not null && resultView?.BusinessFrames.Any(frame => new PacketReader(frame).U16() == BankPackets.OpenMessage) == true
                && !bankLayoutRequiresLogin.ContainsKey(owner))
                businessBanks[owner] = openingBank;
            businessSkills[owner] = resultView?.RegisteredSkills ?? skills;
            if (nextTemporarySkills is not null) temporarySkills[owner] = nextTemporarySkills;
            businessPrefixes[owner] = source.SourceSequence;
            if (resultView?.SceneChange?.Capabilities?.Gm is { Command: "team", Value: { } team })
                server.Chat.Teams.Set(owner.Key.CharacterId, team == 0 ? null : team);
            if (resultView?.SceneChange?.Eidolon is { } eidolonChange) CompleteEidolonClaim(source, eidolonChange);
            CompleteEidolonGrowth(source);
            CompleteEidolonRetirements(source);
            if (chat is not null)
            {
                try { await PublishBusinessChatAsync(source, chat, proof).ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or OperationCanceledException or System.Net.Sockets.SocketException)
                { Console.Error.WriteLine($"Completed chat presentation was dropped: {error.GetType().Name}."); }
            }
            return new(source.OperationId, true, true, proof.Finalize.Commit.Plan.IsCharacterOnly
                ? "Original Game assets completed and the exact Map input source closed."
                : "Original Game and Map business completed.", proof)
            { Transfer = resultView?.SceneChange?.Transfer };
        }
        catch (GameMapProposalRejectedException error)
        {
            AbortEidolonClaim(source);
            businessPrefixes[owner] = source.SourceSequence;
            return new(source.OperationId, true, false, error.Message, null) { RejectionFrames = rejection };
        }
        catch (GameMapProposalNotAdmittedException error)
        {
            AbortEidolonClaim(source);
            businessPrefixes[owner] = source.SourceSequence;
            return new(source.OperationId, true, false, error.Message, null)
            { RejectedBeforeAdmission = true, RejectionFrames = rejection };
        }
    }
    private static PacketReader Body(MapGameBusinessRequest request) => new(request.Plaintext.AsSpan(2).ToArray());
    private static CharacterAssetMutation<MapAssetView> NoBusinessChange(CharacterAssetMutationContext context, byte[][] frames)
        => new(context.State.Inventory, context.State.Profile, View(context.State) with { BusinessFrames = frames }) { Changed = false };
    private static bool BusinessQualificationFailure(Exception error) => error is InvalidDataException or InventoryOperationException
        or NpcShopPurchaseException or StrengtheningOperationException or ItemUseOperationException or LocalGmException
        or CharacterAssetUnavailableException or ArgumentException;
}
