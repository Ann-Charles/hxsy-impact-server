using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Native requests are decoded once in Game. All qualification and proposals
// reuse the ordinary memory algorithms; installation/publication belongs to
// the common Game/Map completion protocol, never this business planner.
internal sealed class GameEquipmentItemBusiness(LocalServer server)
{
    internal static bool Handles(ushort message) => message is StrengtheningPackets.RequestMessage
        or ItemUseRequests.NormalMessage or ItemUseRequests.BatchMessage;

    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, MapGameBusinessRequest request, Character? character = null)
        => message == StrengtheningPackets.RequestMessage
            ? Strengthen(reader, context, request) : UseItem(message, reader, context, request, character);

    private CharacterAssetMutation<MapAssetView> Strengthen(PacketReader reader,
        CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var request = StrengtheningPackets.Parse(reader);
        if (!StrengtheningPackets.Supported(request))
        {
            Console.Error.WriteLine($"Strengthening unsupported request: kind={request.Kind},ctfs={request.EquipmentCtfs},eq=({request.EquipmentGroup},{request.EquipmentSlot}),mat=({request.MaterialGroup},{request.MaterialSlot}),pairs={string.Join(",", request.Pairs)},qty={request.Quantity},target={request.TargetLevel}");
            throw new StrengtheningOperationException(StrengtheningError.InvalidRequest);
        }
        var facts = source.Facts;
        _ = Health(facts).Project(context.State.Profile);
        var random = new Random(facts.RandomSeed);
        CharacterAssetMutation<StrengtheningResult> mutation;
        try
        {
            mutation = server.MapStrengthening.PlanMemory(context.State,
                source.Binding.Owner.Key.CharacterId,
                current => (Resolve(current, StrengtheningPackets.EquipmentAddress(request)),
                    Resolve(current, StrengtheningPackets.MaterialAddress(request))),
                request.Quantity, request.TargetLevel, server.MapWeapons,
                GameEquipmentProjection.Percentages(facts.FuryPercent), facts.CurrentHp,
                proposed => Math.Min(facts.CurrentHp, proposed.MaxHp), () => random.Next(10000));
        }
        catch (StrengtheningOperationException error)
        {
            Console.Error.WriteLine($"Strengthening rejected ({error.Error}): kind={request.Kind},ctfs={request.EquipmentCtfs},eq=({request.EquipmentGroup},{request.EquipmentSlot}),mat=({request.MaterialGroup},{request.MaterialSlot}),qty={request.Quantity},target={request.TargetLevel}");
            throw;
        }
        var result = mutation.Result;
        var frames = new List<byte[]>(InventoryStatePublisher.Prepare(result.Before, result.After,
            server.MapInventory.GetDefinition));
        frames.AddRange(CurrencyStatePublisher.PrepareBalance(1, result.Profile.ExtendedProperties.GetValueOrDefault((ushort)1)));
        frames.Add(StrengtheningPackets.Result(result));
        if (result.EquipmentReceipt is { AttributesChanged: true })
            frames.AddRange(PlayerDerivedStatsPublisher.Prepare(source.Binding.Actor.ActorId, result.Profile));
        if (result.After.Items.Any(item => result.Before.Items.Any(before => before.InstanceId == item.InstanceId
                && item.StrengthLevel > before.StrengthLevel)) && server.MapQuestServices is { } quests)
        {
            var teaching = quests.ReadStore.WithEnchantFacts(source.Facts.Enchants).PlanTeachingMemory(
                context with { State = context.State with { Inventory = mutation.Inventory, Profile = mutation.Profile } },
                source.Binding.Owner.Key.AccountId, source.Binding.Owner.Key.CharacterId, 27, authoritativeAction: true);
            mutation = mutation with { Quests = teaching.Quests };
            frames.AddRange(GameQuestBusiness.PrepareChanges(teaching.Result));
        }
        return MapMutation(context, mutation, frames.ToArray());
    }

    private CharacterAssetMutation<MapAssetView> UseItem(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, MapGameBusinessRequest source, Character? character)
    {
        var normal = message == ItemUseRequests.NormalMessage ? ItemUseRequests.ParseNormal(reader) : null;
        var batch = normal is null ? ItemUseRequests.ParseBatch(reader) : null;
        var kind = normal is not null ? ItemUseRequestKind.Normal : ItemUseRequestKind.Batch;
        var address = normal?.Source ?? batch!.Source;
        var template = normal?.TemplateId ?? batch!.TemplateId;
        var parameter = normal?.Parameter ?? batch!.Parameter;
        var items = server.MapItemUse;
        if (normal is not null && server.MapInventory.GetDefinition(template)?.ItemType == 63)
            return new GameKeyCombineBusiness(server).Plan(context, source, normal);
        if (!source.Facts.ItemsAllowed)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "map-item-control-unavailable");
        if (normal is not null && new Impact.Server.Persistence.ClientData.ClientQuestTransportPolicy(server.BenefitResources).Stones.Contains(template))
        {
            var stoneSlot = Resolve(context.State.Inventory, address);
            var stone = context.State.Inventory.Items.SingleOrDefault(i => i.ContainerId == stoneSlot.ContainerId && i.Slot == stoneSlot.Slot);
            if (stone is null || stone.CharacterId != source.Binding.Owner.Key.CharacterId || stone.TemplateId != template
                || normal.Field56 != 0 || normal.Field58 != 0 || normal.Field60 != 0 || parameter.Length != 0
                || normal.TargetActorId != 0 && normal.TargetActorId != source.Binding.Actor.ActorId)
                throw new InvalidDataException("传送石来源不匹配，请刷新背包。");
            return MapMutation(context, new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Changed = false },
                [ChannelTextPackets.Literal("传送石用于任务目标或地图NPC、怪物的寻路传送，请点击目标并确认传送；右键查看用法不消耗传送石。")]);
        }
        if (normal is not null && items.NativeWindowItem(template) is not null)
        {
            if (normal.Field56 != 0 || normal.Field58 != 0 || normal.Field60 != 0 || parameter.Length != 0
                || normal.TargetActorId != 0 && normal.TargetActorId != source.Binding.Actor.ActorId
                || source.Facts.InCombat || !source.Facts.CharacterProgressAllowed)
                throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "native-window-item-context-unavailable");
            var maps = server.MapNpcInteractions?.Transport.UnlockedMapIds
                ?? throw new InvalidDataException("transport-window-resources-unavailable");
            var opened = items.PlanNativeWindowMemory(context, source.Binding.Owner.Key.CharacterId,
                Resolve(context.State.Inventory, address), template, source.Facts.CapturedUtcMs, Health(source.Facts));
            if (opened.Result != 6) throw new InvalidDataException("native-window-unmapped");
            var windowFrames = InventoryStatePublisher.Prepare(context.State.Inventory, opened.Inventory, server.MapInventory.GetDefinition)
                .Append(TransportPackets.Open(maps, 0)).ToArray();
            return MapMutation(context, opened, windowFrames, new() { RequireOutOfCombat = true });
        }
        if (normal is not null && server.MapInventory.GetDefinition(template)?.ItemType == 64)
            return EnchantCostume(context, source, normal, RequireCharacter(character, source));
        if (normal is not null && items.WeaponClassReset(template) is not null)
            return ResetSecondaryClass(context, source, normal, RequireCharacter(character, source));
        if (normal is not null && items.SelfEventItem(template) is { } selfItem)
            return new GameSelfItemBusiness(server).Plan(context, source, normal, selfItem);
        var selection = parameter.Length != 0 && items.SupportsSelectionParameter(template, kind, parameter);
        var toolDefinition = normal is null ? null : items.TargetTool(template);
        if (normal is not null && (normal.Field56 != 0 || normal.Field58 != 0 || normal.Field60 != 0
                || toolDefinition is null && normal.TargetActorId != 0 && normal.TargetActorId != source.Binding.Actor.ActorId)
            || batch is not null && batch.Field16 != 0 || parameter.Length != 0 && !selection)
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, "unsupported-native-item-context");
        var facts = source.Facts;
        var random = new Random(facts.RandomSeed);
        var quests = server.MapQuestServices?.ReadStore.WithEnchantFacts(facts.Enchants);
        var slot = Resolve(context.State.Inventory, address);
        var health = Health(facts);
        ItemRecoveryAdvanceResult? elapsed = null;
        var observed = context;
        if (context.State.Recovery.Effects.Any(effect => effect.NextTickUtcMs <= facts.CapturedUtcMs))
        {
            var advanced = items.PlanRecoveryAdvanceMemory(context, facts.CapturedUtcMs, health);
            elapsed = advanced.Result;
            observed = context with { State = context.State with { Recovery = advanced.Recovery! } };
            health = health with { CurrentHp = advanced.Result.Profile.CurrentHp };
        }
        var cast = facts.CompletedItemCast;
        if (cast is not null && (source.Kind != MapGameBusinessSourceKind.ItemCastCompletion
            || cast.TemplateId != template || cast.Source != address
            || !source.Plaintext.AsSpan().SequenceEqual(cast.OriginalPlaintext)
            || facts.CapturedUtcMs < cast.CompleteUtcMs || facts.Position != cast.Origin
            || facts.CurrentHp == 0 || facts.CurrentHp < cast.InitialHp
            || facts.PlayerReviveSequence != cast.StartedReviveSequence
            || facts.MovementStopSequence != cast.StartedMovementStopSequence))
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "item-cast-completion-source-changed");
        if (toolDefinition is not null && (facts.ToolTarget is not { } authority
            || normal!.TargetActorId != authority.Target.ActorId
            || authority.Player.ActorId != source.Binding.Actor.ActorId || quests is null))
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, "target-tool-map-source-unavailable");
        if (toolDefinition?.Spell is { } toolSpell)
        {
            var target = new CombatEffectEntity(facts.ToolTarget!.Target.ActorId, facts.ToolTarget.Incarnation);
            if (cast is null)
            {
                var preview = items.PlanTargetToolSourcePreviewMemory(observed, source.Binding.Owner.Key.CharacterId,
                    slot, template, facts.CapturedUtcMs, facts.ToolTarget);
                var start = new MapGameItemCast(template, preview.Result.InstanceId, address, source.Plaintext.ToArray(),
                    0, facts.Position, facts.CurrentHp, facts.CapturedUtcMs,
                    checked(facts.CapturedUtcMs + toolSpell.PreparationTenths * 100L))
                { Spell = toolSpell, SpellPhase = true, ToolTarget = target, StartOperationId = source.OperationId,
                    StartedReviveSequence = facts.PlayerReviveSequence, StartedMovementStopSequence = facts.MovementStopSequence };
                return MapMutation(context, preview with
                { Recovery = observed.State.Recovery, Changed = elapsed?.ProcessedTicks > 0 },
                    [SkillCastPackets.Preparation(toolSpell.SkillId, toolSpell.PreparationTenths, target.ActorId,
                        playPreparationAction: true)],
                    new MapGameSceneChange
                    {
                        StartItemCast = start, Recovery = observed.State.Recovery,
                        ItemBuffs = ItemUseStore.RecoveryBuffs(observed.State.Recovery),
                        CurrentHp = elapsed is null ? null : elapsed.Profile.CurrentHp,
                        RecoveryTicks = elapsed?.Ticks ?? []
                    });
            }
            if (!cast.SpellPhase || cast.Spell != toolSpell || cast.ToolTarget != target)
                throw new ItemUseOperationException(ItemUseError.InvalidTarget, "target-tool-original-cast-target-changed");
        }
        if (items.CurrencyItem(template) is { CastTenths: > 0 } currencyCast && normal is not null && cast is null)
        {
            var preview = items.PlanMemoryUse(observed, source.Binding.Owner.Key.CharacterId, slot,
                template, 1, facts.CapturedUtcMs, kind, health, parameter, validateOnly: true);
            var instance = preview.Result.Currency?.SourceInstanceId
                ?? throw new InvalidDataException("Currency cast preview has no exact source instance.");
            var start = new MapGameItemCast(template, instance, address, source.Plaintext.ToArray(),
                currencyCast.CastTenths, facts.Position, facts.CurrentHp, facts.CapturedUtcMs,
                checked(facts.CapturedUtcMs + currencyCast.CastTenths * 100L))
            { StartOperationId = source.OperationId, StartedReviveSequence = facts.PlayerReviveSequence,
                StartedMovementStopSequence = facts.MovementStopSequence };
            return MapMutation(context, preview with
            { Recovery = observed.State.Recovery, Changed = elapsed?.ProcessedTicks > 0 },
                [ItemCastPackets.Start(source.Binding.Actor.ActorId, template, currencyCast.CastTenths, address.Group, address.Slot)],
                new MapGameSceneChange
                {
                    StartItemCast = start, Recovery = observed.State.Recovery,
                    ItemBuffs = ItemUseStore.RecoveryBuffs(observed.State.Recovery),
                    CurrentHp = elapsed is null ? null : elapsed.Profile.CurrentHp,
                    RecoveryTicks = elapsed?.Ticks ?? []
                });
        }
        var mutation = items.PlanMemoryUse(observed, source.Binding.Owner.Key.CharacterId,
            slot, template, batch?.Quantity ?? 1, facts.CapturedUtcMs, kind, health, parameter,
            expectedInstance: cast?.SourceInstanceId, target: facts.ToolTarget,
            quests: quests, account: source.Binding.Owner.Key.AccountId,
            randomBelow: random.NextInt64, equipmentRandomBelow: random.Next);
        if (elapsed is not null)
            mutation = mutation with { Recovery = mutation.Recovery ?? observed.State.Recovery,
                Changed = mutation.Changed || elapsed.ProcessedTicks != 0 };
        var result = mutation.Result;
        var frames = new List<byte[]>(InventoryStatePublisher.Prepare(result.Before, result.After,
            server.MapInventory.GetDefinition));
        if (cast is not null) frames.Insert(0, cast.SpellPhase && cast.Spell is { } finishedSpell
            ? SkillCastPackets.ClearPreparation(source.Binding.Actor.ActorId, finishedSpell.SkillId)
            : ItemCastPackets.End(source.Binding.Actor.ActorId, template));
        if (result.Currency is { } currency)
            frames.AddRange(CurrencyStatePublisher.PrepareChanges(
                currency.CurrencyBalances.ToDictionary(balance => balance.CurrencyKey, balance => balance.Before),
                currency.CurrencyBalances.ToDictionary(balance => balance.CurrencyKey, balance => balance.After)));
        if (result.TargetTool is { } tool && cast is null)
        {
            frames.Insert(0, SkillCastPackets.InstantStart(tool.Definition.SkillId));
        }
        frames.AddRange(GameQuestBusiness.PrepareChanges(result.QuestCredit ?? result.TargetTool?.QuestCredit));
        if (result.TargetTool is { } completedTool)
            foreach (var screen in completedTool.Messages) frames.Add(SceneScriptPackets.ScreenMessage(screen.Text));
        // Reusable definitions consume no inventory but still reset the native
        // addressed use UI from the exact accepted instance.
        if (ReferenceEquals(result.Before, result.After))
        {
            var resolved = Resolve(result.After, address);
            frames.Add(ItemUsePackets.SlotState(address,
                result.After.Items.SingleOrDefault(item => item.ContainerId == resolved.ContainerId && item.Slot == resolved.Slot),
                server.MapInventory.GetDefinition));
        }
        var change = mutation.Recovery is { } recovery
            ? new MapGameSceneChange { Recovery = recovery, ItemBuffs = ItemUseStore.RecoveryBuffs(recovery),
                CurrentHp = elapsed is null ? null : elapsed.Profile.CurrentHp, RecoveryTicks = elapsed?.Ticks ?? [] } : null;
        if (result.TargetTool is not null)
            change = (change ?? new MapGameSceneChange()) with { ToolRemoval = new(template, facts.ToolTarget!) };
        return MapMutation(context, mutation, frames.ToArray(), change);
    }

    private CharacterAssetMutation<MapAssetView> EnchantCostume(CharacterAssetMutationContext context,
        MapGameBusinessRequest source, ItemUseRequest request, Character character)
    {
        if (!source.Facts.CharacterProgressAllowed || server.MapCostumes is not { } costumes)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "costume-enchantment-map-state-unavailable");
        var facts = source.Facts;
        var mutation = costumes.Enchantments.PlanMemory(context, character, request,
            GameEquipmentProjection.Percentages(facts.FuryPercent), proposed => Math.Min(facts.CurrentHp, proposed.MaxHp),
            Health(facts), server.MapQuestServices?.ReadStore.WithEnchantFacts(facts.Enchants));
        var result = mutation.Result;
        var frames = new List<byte[]>(InventoryStatePublisher.Prepare(result.Before, result.After, server.MapInventory.GetDefinition));
        frames.AddRange(PlayerDerivedStatsPublisher.Prepare(source.Binding.Actor.ActorId, result.Profile));
        frames.AddRange(GameQuestBusiness.PrepareChanges(result.QuestCredit));
        return MapMutation(context, mutation, frames.ToArray());
    }

    private CharacterAssetMutation<MapAssetView> ResetSecondaryClass(CharacterAssetMutationContext context,
        MapGameBusinessRequest source, ItemUseRequest request, Character character)
    {
        if (!source.Facts.CharacterProgressAllowed || server.MapSkills is not { } skills
            || request.TargetActorId != 0 && request.TargetActorId != source.Binding.Actor.ActorId
            || request.Parameter.Length != 0 || request.Field56 != 0 || request.Field58 != 0 || request.Field60 != 0)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "class-reset-map-state-unavailable");
        var facts = source.Facts;
        var reset = facts.WeaponClassReset;
        if (reset is null || reset.CutId != source.OperationId || reset.FixedTraceHash.Length != 64
            || reset.BeforeMainMask != context.State.Profile.ClassMask || reset.BeforeSecondaryMask != context.State.Profile.SecondaryClassMask
            || reset.AfterMainMask != reset.BeforeMainMask || reset.AfterSecondaryMask != 0)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "class-reset-owned-map-effects-unavailable");
        var mutation = server.MapItemUse.PlanWeaponClassResetMemory(context, character,
            Resolve(context.State.Inventory, request.Source), request.TemplateId, facts.CapturedUtcMs,
            server.MapProgress, skills, server.MapWeapons, GameEquipmentProjection.Percentages(0),
            proposed => Math.Min(facts.CurrentHp, proposed.MaxHp), Health(facts), server.MapRoads?.Effects,
            server.MapQuestServices?.ReadStore.WithEnchantFacts(facts.Enchants));
        var result = mutation.Result;
        var profile = result.ClassChange.Profile;
        var frames = new List<byte[]>(InventoryStatePublisher.Prepare(result.Before, result.After, server.MapInventory.GetDefinition));
        frames.Add(WeaponClassPackets.Changed(source.Binding.Actor.ActorId, 1, profile.ClassMask, profile.SecondaryClassMask));
        frames.AddRange(PlayerDerivedStatsPublisher.Prepare(source.Binding.Actor.ActorId, profile));
        if (server.MapRoads is not null) frames.Add(AdventureRoadPackets.State(profile.AdventureRoadNodes));
        frames.AddRange(GameQuestBusiness.PrepareChanges(result.QuestCredit));
        frames.Add(WeaponClassPackets.OpenSecondarySelection());
        return MapMutation(context, mutation, frames.ToArray(), new MapGameSceneChange { ResetFury = true, WeaponClassReset = reset });
    }

    private static Character RequireCharacter(Character? character, MapGameBusinessRequest source)
    {
        if (character is null || character.Id != source.Binding.Owner.Key.CharacterId
            || character.AccountId != source.Binding.Owner.Key.AccountId)
            throw new CharacterAssetUnavailableException("item-business-actual-character-source-unavailable");
        return character;
    }

    internal CharacterAssetMutation<MapAssetView> AdvanceRecovery(CharacterAssetMutationContext context,
        MapGameBusinessRequest source)
    {
        var mutation = server.MapItemUse.PlanRecoveryAdvanceMemory(context, source.Facts.CapturedUtcMs, Health(source.Facts));
        var inventory = ItemLifetime.RemoveExpiredBags(mutation.Inventory, source.Facts.CapturedUtcMs);
        mutation = mutation with { Inventory = inventory, Changed = mutation.Changed || !ReferenceEquals(inventory, context.State.Inventory) };
        var change = new MapGameSceneChange
        {
            CurrentHp = mutation.Result.Profile.CurrentHp,
            Recovery = mutation.Recovery,
            ItemBuffs = mutation.Result.ActiveBuffs,
            RecoveryTicks = mutation.Result.Ticks
        };
        return MapMutation(context, mutation, InventoryStatePublisher.Prepare(context.State.Inventory, inventory,
            server.MapInventory.GetDefinition).ToArray(), change);
    }

    // Qualification failures preserve the accepted slot state. There is no
    // fallback to SQL and no positive use/processing response on rejection.
    internal byte[][] Rejected(ushort message, byte[] plaintext, CharacterAssetSnapshot state)
    {
        try
        {
            var reader = new PacketReader(plaintext);
            if (reader.U16() != message) return [];
            return Rejected(message, reader, state);
        }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException) { return []; }
    }

    internal byte[][] Rejected(ushort message, PacketReader reader, CharacterAssetSnapshot state,
        MapGameBusinessRequest? source = null)
    {
        if (message == StrengtheningPackets.RequestMessage) return [StrengtheningPackets.Rejected()];
        try
        {
            var normal = message == ItemUseRequests.NormalMessage ? ItemUseRequests.ParseNormal(reader) : null;
            if (normal is not null && server.MapInventory.GetDefinition(normal.TemplateId)?.ItemType == 64)
                return [RequestFailurePackets.Failure(message)];
            var address = normal?.Source ?? ItemUseRequests.ParseBatch(reader).Source;
            var resolved = Resolve(state.Inventory, address);
            var item = state.Inventory.Items.SingleOrDefault(value => value.ContainerId == resolved.ContainerId && value.Slot == resolved.Slot);
            var frames = new List<byte[]> { ItemUsePackets.SlotState(address, item, server.MapInventory.GetDefinition) };
            if (source?.Facts.CompletedItemCast is { } cast)
                frames.Insert(0, cast.SpellPhase && cast.Spell is { } spell
                    ? SkillCastPackets.ClearPreparation(source.Binding.Actor.ActorId, spell.SkillId)
                    : ItemCastPackets.End(source.Binding.Actor.ActorId, cast.TemplateId));
            return frames.ToArray();
        }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException) { return []; }
    }

    private static PlayerRuntimeHealth Health(MapGameBusinessFacts facts)
        => new(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level);

    private static InventorySlot Resolve(InventorySnapshot state, InventoryAddress address)
    {
        var container = state.Containers.SingleOrDefault(value => (ushort)value.Kind == address.Kind && value.GroupId == address.Group)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        return new(container.Id, address.Slot);
    }

    internal static CharacterAssetMutation<MapAssetView> MapMutation<T>(CharacterAssetMutationContext context,
        CharacterAssetMutation<T> mutation, byte[][] frames, MapGameSceneChange? change = null)
    {
        var profile = mutation.Profile;
        var view = MapAssetProjection.CreateView(profile, mutation.Inventory,
            checked(context.State.LocalSequence + (mutation.Changed ? 1 : 0))) with
        { BusinessFrames = frames, SceneChange = change, Appearance = mutation.Appearance };
        return new(mutation.Inventory, mutation.Profile, view)
        {
            Changed = mutation.Changed, Deaths = mutation.Deaths, GroundAdded = mutation.GroundAdded,
            GroundRemoved = mutation.GroundRemoved, Recovery = mutation.Recovery, Location = mutation.Location,
            Quests = mutation.Quests, Appearance = mutation.Appearance, StrengtheningOperations = mutation.StrengtheningOperations
        };
    }
}
