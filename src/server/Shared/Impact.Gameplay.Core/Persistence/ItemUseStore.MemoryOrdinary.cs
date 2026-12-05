using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    // A supported item route is resolved from the current catalog. This is a
    // capability test, never an item-ID exception or a fallback to old SQL.
    public bool SupportsMemoryUse(uint template, ItemUseRequestKind request)
    {
        var plan = plans?.Invoke(template, request);
        return plan?.Route is ItemUseRoute.HpRecovery or ItemUseRoute.PersonalCurrency
            or ItemUseRoute.RewardContainer or ItemUseRoute.TargetTool
            || plans is null && (batchDefinitions?.Invoke(template) is not null
                || request == ItemUseRequestKind.Normal && definitions(template) is not null);
    }

    public ItemUseExecutionResult ExecuteMemory(long account, long character, InventorySlot source,
        uint template, uint quantity, long now, ItemUseRequestKind request,
        PlayerRuntimeHealth? health = null, string parameter = "", long? expectedInstance = null,
        ToolTargetAuthority? target = null, NativeQuestStore? quests = null,
        bool validateOnly = false, Action<CharacterInitialProfile, Action>? commitMemory = null)
    {
        ItemUseExecutionResult? proposed = null;
        return (databasePath.Assets ?? throw new CharacterAssetUnavailableException("Character assets are unavailable."))
            .Mutate(account, character, context =>
            {
                var mutation = PlanMemoryUse(context, character, source, template, quantity, now, request,
                    health, parameter, expectedInstance, target, quests, validateOnly, account);
                proposed = mutation.Result;
                return mutation;
            }, commitMemory: commitMemory is null ? null : accept => commitMemory(proposed!.Profile, accept));
    }

    // Host scene scopes call this pure planner and accept one complete proposal.
    // Durable attribute inputs remain in mutation.Profile; Result.Profile can
    // carry the live HP/temporary maximum needed for the scene receipt.
    public CharacterAssetMutation<ItemUseExecutionResult> PlanMemoryUse(CharacterAssetMutationContext context,
        long character, InventorySlot source, uint template, uint quantity, long now,
        ItemUseRequestKind request, PlayerRuntimeHealth? health = null, string parameter = "",
        long? expectedInstance = null, ToolTargetAuthority? target = null, NativeQuestStore? quests = null,
        bool validateOnly = false, long account = 0, Func<long, long>? randomBelow = null,
        Func<int, int>? equipmentRandomBelow = null)
    {
        var mutation = PlanMemoryUseCore(context, character, source, template, quantity, now, request,
            health, parameter, expectedInstance, target, quests, validateOnly, account, randomBelow, equipmentRandomBelow);
        if (validateOnly || !mutation.Changed || quests is null || mutation.Result.TargetTool is not null) return mutation;
        if (account <= 0) Reject(ItemUseError.InvalidProfile, "item-task-memory-account-required");
        var refreshed = quests.RefreshReadyMemory(context, account, character, mutation, out var credit);
        return refreshed with { Result = refreshed.Result with { QuestCredit = credit } };
    }

    private CharacterAssetMutation<ItemUseExecutionResult> PlanMemoryUseCore(CharacterAssetMutationContext context,
        long character, InventorySlot source, uint template, uint quantity, long now,
        ItemUseRequestKind request, PlayerRuntimeHealth? health, string parameter,
        long? expectedInstance, ToolTargetAuthority? target, NativeQuestStore? quests,
        bool validateOnly, long account, Func<long, long>? randomBelow, Func<int, int>? equipmentRandomBelow)
    {
        RequireTime(now);
        if (request is not (ItemUseRequestKind.Normal or ItemUseRequestKind.Batch)
            || request == ItemUseRequestKind.Normal && quantity != 1) Reject(ItemUseError.InvalidQuantity);
        var plan = plans?.Invoke(template, request);
        if (parameter.Length != 0 && plan?.RewardContainer is not { RequiresSelection: true })
            Reject(ItemUseError.InvalidSelection);
        var route = plan?.Route ?? (batchDefinitions?.Invoke(template) is not null
            ? ItemUseRoute.PersonalCurrency : request == ItemUseRequestKind.Normal && definitions(template) is not null
                ? ItemUseRoute.HpRecovery : ItemUseRoute.Unsupported);
        if (route == ItemUseRoute.PersonalCurrency)
        {
            var currency = PlanCurrencyUse(context, character, source, template, quantity, now,
                health, request, expectedInstance, validateOnly);
            return new(currency.Receipt.After, currency.PersistentProfile,
                new(currency.Receipt.Before, currency.Receipt.After, currency.Receipt.Profile, null, currency.Receipt))
            { Recovery = currency.Recovery, Changed = !validateOnly };
        }
        if (route == ItemUseRoute.RewardContainer && plan?.RewardContainer is { } container)
            return PlanContainerUseMemory(context, character, source, template, quantity, now,
                container, parameter, health, expectedInstance, validateOnly, randomBelow, equipmentRandomBelow);
        if (route == ItemUseRoute.HpRecovery && request == ItemUseRequestKind.Normal)
        {
            if (health is null) Reject(ItemUseError.InvalidTarget, "memory-item-live-health-required");
            // Common source qualification includes exact-instance checks and
            // maximum level, also for the older recovery proposal.
            _ = RequireMemoryItemSource(context, character, source, template, quantity, now, health, expectedInstance);
            var recovery = PlanRecoveryUse(character, context.State.Inventory, context.State.Profile,
                context.State.Recovery, source, template, quantity, now, health, memoryOnly: true);
            var receipt = validateOnly ? recovery.Receipt with { After = context.State.Inventory, AppliedBuffs = [] }
                : recovery.Receipt;
            return new(receipt.After, context.State.Profile with { CurrentHp = Math.Min(receipt.Profile.CurrentHp, context.State.Profile.MaxHp) },
                new(receipt.Before, receipt.After, receipt.Profile, receipt, null))
            { Recovery = validateOnly ? context.State.Recovery : recovery.State, Changed = !validateOnly };
        }
        if (route == ItemUseRoute.TargetTool && request == ItemUseRequestKind.Normal
            && target is not null && quests is not null && !validateOnly)
        {
            if (account <= 0) Reject(ItemUseError.InvalidProfile, "target-tool-memory-account-required");
            return PlanTargetToolMemory(context, account, character, source, template, now, target, quests, expectedInstance);
        }
        throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition,
            plan?.Diagnostic ?? $"item={template}:unsupported-memory-use-route:{request}");
    }

    internal (InventoryItem Item, ItemDefinition Definition, CharacterInitialProfile Profile) RequireMemoryItemSource(
        CharacterAssetMutationContext context, long character, InventorySlot source, uint template, uint quantity, long nowUtcMs,
        PlayerRuntimeHealth? health = null, long? expectedInstance = null)
        => RequireItemSource(context.State.Inventory, context.State.Profile, character, source, template, quantity,
            nowUtcMs, health is null ? null : ProjectMemoryHealth(context.State.Profile, health), expectedInstance);

    private (InventoryItem Item, ItemDefinition Definition, CharacterInitialProfile Profile) RequireItemSource(
        InventorySnapshot before, CharacterInitialProfile persistent, long character, InventorySlot source,
        uint template, uint quantity, long nowUtcMs, CharacterInitialProfile? runtime = null, long? expectedInstance = null)
    {
        if (quantity is 0 or > (uint)short.MaxValue) Reject(ItemUseError.InvalidQuantity);
        var container = before.Containers.SingleOrDefault(c => c.Id == source.ContainerId)
            ?? throw new ItemUseOperationException(ItemUseError.UnknownContainer);
        if (container.Kind != InventoryContainerKind.Bag) Reject(ItemUseError.NotBag);
        if (source.Slot >= container.Capacity) Reject(ItemUseError.InvalidSlot);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new ItemUseOperationException(ItemUseError.EmptySource);
        if (item.TemplateId != template || expectedInstance is { } expected && item.InstanceId != expected)
            Reject(ItemUseError.TemplateMismatch);
        if (item.CharacterId != character || item.InstanceId <= 0) Reject(ItemUseError.InvalidProfile);
        var definition = inventory.GetDefinition(template) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        RequireItemLifetime(item, definition, nowUtcMs);
        if (definition.Id != template || definition.WireUsesDurability || definition.MaxStack < 1
            || item.Quantity < 1 || item.Quantity > Math.Min(ushort.MaxValue, definition.MaxStack))
            Reject(ItemUseError.MalformedDefinition);
        if (quantity > item.Quantity) Reject(ItemUseError.InvalidQuantity);
        var profile = runtime ?? persistent;
        if (profile.Level == 0 || profile.ClassMask == 0 || profile.MaxHp == 0) Reject(ItemUseError.InvalidProfile);
        if (profile.CurrentHp == 0) Reject(ItemUseError.Dead);
        if (profile.Level < definition.RequiredLevel || definition.MaximumLevel > 0 && profile.Level > definition.MaximumLevel
            || !ClassAllowed(profile.ClassMask, definition.ClassMask)) Reject(ItemUseError.RequirementNotMet);
        return (item, definition, profile);
    }

    internal static InventorySnapshot PlanItemConsumption(InventorySnapshot before, long character, InventoryItem item, int quantity)
    {
        var consumed = InventoryConsumptionStore.PlanInstance(character, item, quantity);
        return new(before.Containers, Array.AsReadOnly(before.Items
            .Where(i => i.InstanceId != item.InstanceId || consumed.Remaining != 0)
            .Select(i => i.InstanceId == item.InstanceId ? i with { Quantity = consumed.Remaining } : i).ToArray()));
    }

    private static void RequireItemLifetime(InventoryItem item, ItemDefinition definition, long now)
    {
        if (ItemLifetime.UseIssue(item, definition, now) is { } issue)
            Reject(ItemUseError.RequirementNotMet, $"item={item.TemplateId},instance={item.InstanceId}:{issue}");
    }

    private sealed record CurrencyUsePlan(ItemBatchUseResult Receipt, CharacterInitialProfile PersistentProfile, ItemRecoveryState Recovery);

    private CurrencyUsePlan PlanCurrencyUse(CharacterAssetMutationContext context, long character, InventorySlot source,
        uint template, uint quantity, long now, PlayerRuntimeHealth? health, ItemUseRequestKind request,
        long? expectedInstance, bool validateOnly)
    {
        if (health is null) Reject(ItemUseError.InvalidTarget, "memory-item-live-health-required");
        var qualified = RequireMemoryItemSource(context, character, source, template, quantity, now, health, expectedInstance);
        return PlanCurrencyUseCore(context.State.Inventory, context.State.Profile, context.State.Recovery, character,
            qualified.Item, qualified.Definition, qualified.Profile, quantity, now, request, expectedInstance, validateOnly, context.AllocateItem);
    }

    private CurrencyUsePlan PlanCurrencyUseCore(InventorySnapshot before, CharacterInitialProfile persistent,
        ItemRecoveryState recovery, long character, InventoryItem item, ItemDefinition itemDefinition,
        CharacterInitialProfile runtime, uint quantity, long now, ItemUseRequestKind request,
        long? expectedInstance, bool validateOnly, Func<long>? allocate = null)
    {
        RequireItemLifetime(item, itemDefinition, now);
        var definition = batchDefinitions?.Invoke(item.TemplateId) ?? plans?.Invoke(item.TemplateId, request).Currency
            ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        if (definition.ItemId != item.TemplateId || definition.MaximumStack is < 1 or > ushort.MaxValue
            || definition.MaximumStack != itemDefinition.MaxStack || definition.CurrencyAwards is null
            || definition.CurrencyAwards.Count == 0 || definition.CurrencyAwards.Any(a => a is null))
            Reject(ItemUseError.MalformedDefinition);
        if (request is not (ItemUseRequestKind.Normal or ItemUseRequestKind.Batch)
            || request == ItemUseRequestKind.Normal && quantity != 1 || request == ItemUseRequestKind.Batch && !definition.AllowsBatch)
            Reject(ItemUseError.InvalidQuantity);
        if (definition.CastTenths > 0 && !validateOnly && expectedInstance is null)
            Reject(ItemUseError.RequirementNotMet, "currency-cast-completion-required");
        if (runtime.Level < definition.RequiredLevel || !ClassAllowed(runtime.ClassMask, definition.ClassMask))
            Reject(ItemUseError.RequirementNotMet);
        RequireMemoryItemCooldownReady(recovery, definition.CooldownKey, now);
        if (persistent.ExtendedProperties is null) Reject(ItemUseError.InvalidProfile);
        var accumulating = definition.CurrencyAwards.Any(a => a.AccumulatesDivinePoints);
        if (accumulating != (definition.DivinePointAccumulation is not null)
            || accumulating && definition.CurrencyAwards.Any(a => !a.AccumulatesDivinePoints || a.CurrencyKey is not (11 or 18)))
            Reject(ItemUseError.MalformedDefinition);
        // New coupled score/reward proposals require the current Game owner.
        // The obsolete SQL-only host cannot consume a crystal without its full
        // profile, reward IDs and inventory proposal.
        if (accumulating && allocate is null) Reject(ItemUseError.UnsupportedDefinition, "divine-accumulation-game-asset-owner-required");
        var balances = new List<ItemCurrencyBalance>();
        var properties = new Dictionary<ushort, ulong>(persistent.ExtendedProperties);
        foreach (var group in definition.CurrencyAwards.GroupBy(a => a.CurrencyKey))
        {
            if (CurrentCurrencies.Get(group.Key)?.SupportsFixedItemAward != true
                || group.Any(a => a.Amount is 0 or > 1_000_000_000 || a.MaximumBalance is 0 or > int.MaxValue
                    || !a.AccumulatesDivinePoints && a.Amount > a.MaximumBalance)
                || group.Select(a => a.MaximumBalance).Distinct().Count() != 1) Reject(ItemUseError.MalformedDefinition);
            var maximum = group.First().MaximumBalance;
            var previous = properties.GetValueOrDefault(group.Key);
            if (previous > maximum) Reject(ItemUseError.InvalidProfile);
            ulong amount;
            try { amount = checked(group.Aggregate(0UL, (sum, a) => checked(sum + a.Amount)) * quantity); }
            catch (OverflowException) { throw new ItemUseOperationException(ItemUseError.InvalidQuantity); }
            ulong after;
            try { after = CharacterCurrencyStore.PreviewCredit(previous, accumulating ? Math.Min(amount, maximum - previous) : amount, maximum); }
            catch (InvalidDataException) { throw new ItemUseOperationException(ItemUseError.CurrencyLimit); }
            properties[group.Key] = after;
            balances.Add(new(group.Key, previous, after));
        }
        DivinePointAccumulationPlan? divine = null;
        ServerRuntimePolicy? currencyPolicy = null;
        if (accumulating)
        {
            var requested = checked(definition.CurrencyAwards.Aggregate(0UL, (sum, award) => checked(sum + award.Amount)) * quantity);
            currencyPolicy = runtimePolicy?.Invoke() ?? new ServerRuntimePolicy();
            currencyPolicy.DivinePoints.Validate();
            divine = CandidateDivinePointAccumulation.Plan(persistent.DivinePoints, requested, now,
                definition.DivinePointAccumulation!, currencyPolicy.DivinePoints);
            if (divine.After == persistent.DivinePoints && balances.All(balance => balance.Before == balance.After))
                Reject(ItemUseError.CurrencyLimit);
        }
        // Currency, progress and newly issued system letters are one proposal.
        // Bag capacity is checked only when the recipient actually claims the
        // fixed attachment; a full bag cannot destroy an earned tier reward.
        var afterInventory = PlanItemConsumption(before, character, item, checked((int)quantity));
        var mailbox = persistent.Mailbox;
        foreach (var tier in divine?.Rewards ?? [])
        {
            var reward = inventory.GetDefinition(tier.Reward.Id) ?? throw new ItemUseOperationException(ItemUseError.MalformedDefinition);
            if (reward.MaxStack != tier.Reward.MaxStack || reward.LifetimeUnit != tier.Reward.LifetimeUnit
                || reward.LifetimeValue != tier.Reward.LifetimeValue
                || InventoryItemFactory.CreateBase(reward) != InventoryItemFactory.CreateBase(tier.Reward))
                Reject(ItemUseError.MalformedDefinition);
            var attachment = InventoryItemFactory.CreateBase(reward, character) with { Quantity = tier.Quantity };
            var source = $"divine/{divine!.After.Period}/{tier.Threshold}";
            mailbox = SystemMailDelivery.Add(mailbox, character, source, "系统",
                "神域积分累计奖励", $"本期累计神域积分已达到 {tier.Threshold}，请领取附件奖励。",
                attachment, now, currencyPolicy!.Mailbox);
        }
        if (validateOnly)
            return new(new(before, before, runtime, item.TemplateId, quantity, []) { SourceInstanceId = item.InstanceId }, persistent, recovery);
        var nextRecovery = PlanMemoryItemCooldown(recovery, definition.CooldownKey, definition.CooldownMilliseconds, now);
        var progress = divine?.After ?? persistent.DivinePoints;
        var nextProfile = persistent with { ExtendedProperties = properties, DivinePoints = progress, Mailbox = mailbox };
        return new(new(before, afterInventory, runtime with { ExtendedProperties = properties, DivinePoints = progress, Mailbox = mailbox }, item.TemplateId, quantity,
            balances.AsReadOnly()) { SourceInstanceId = item.InstanceId, AwardedDivineTiers = divine?.Rewards ?? [] }, nextProfile, nextRecovery);
    }
}
