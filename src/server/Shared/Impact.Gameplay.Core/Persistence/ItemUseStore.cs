using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public enum ItemUseError
{
    InvalidTime, UnsupportedDefinition, MalformedDefinition, UnknownContainer, NotBag,
    InvalidSlot, EmptySource, TemplateMismatch, InvalidQuantity, RequirementNotMet,
    InvalidProfile, Dead, FullHealth, Cooldown, CurrencyLimit, InvalidTarget, DuplicateTarget, InvalidSelection
}

public sealed class ItemUseOperationException(ItemUseError error, string? diagnostic = null)
    : Exception($"Item use rejected: {error}.")
{
    public ItemUseError Error { get; } = error;
    public string? Diagnostic { get; } = diagnostic;
}

public sealed record ItemUseResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, uint TemplateId, uint CooldownGroup,
    long CooldownReadyUtcMs, int RecoveryCount)
{
    public IReadOnlyList<ItemBuffState> AppliedBuffs { get; init; } = [];
}

public sealed record ItemBatchUseResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, uint TemplateId, uint Quantity,
    IReadOnlyList<ItemCurrencyBalance> CurrencyBalances)
{
    public long SourceInstanceId { get; init; }
    public IReadOnlyList<DivinePointTier> AwardedDivineTiers { get; init; } = [];
}

public sealed record ItemUseExecutionResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, ItemUseResult? Recovery, ItemBatchUseResult? Currency)
{
    public ItemTargetToolResult? TargetTool { get; init; }
    public ItemContainerUseResult? Container { get; init; }
    public QuestEventCommit? QuestCredit { get; init; }
}

public sealed record ItemRecoveryAdvanceResult(CharacterInitialProfile Profile, uint PreviousHp,
    int ProcessedTicks, int RemainingEffects, long? NextTickUtcMs)
{
    public IReadOnlyList<ItemBuffState> ActiveBuffs { get; init; } = [];
    public IReadOnlyList<uint> RemovedEffectIds { get; init; } = [];
    public IReadOnlyList<ItemRecoveryTick> Ticks { get; init; } = [];
}

// Resolvers admit only confirmed effect families. Client fields never select an effect amount
// or a cooldown. The host advances recoveries before requesting another use.
public sealed partial class ItemUseStore(BusinessDatabaseTarget databasePath, InventoryStore inventory,
    Func<uint, ItemUseDefinition?> definitions, Func<uint, ItemBatchUseDefinition?>? batchDefinitions = null,
    Func<uint, ItemUseRequestKind, ItemUsePlan>? plans = null, Func<ServerRuntimePolicy>? runtimePolicy = null)
{
    public ItemBatchUseDefinition? CurrencyItem(uint id) => plans is null
        ? batchDefinitions?.Invoke(id) : plans(id, ItemUseRequestKind.Normal).Currency;
    // Both native requests enter here. Existing handlers each retain one complete
    // transaction; dispatch never awards an effect and then opens a second transaction.
    public ItemUseExecutionResult Execute(long accountId, long characterId, InventorySlot source,
        uint expectedTemplateId, uint quantity, long nowUtcMs, ItemUseRequestKind request,
        ToolTargetAuthority? target = null, NativeQuestStore? quests = null, string parameter = "",
        PlayerRuntimeHealth? runtimeHealth = null)
    {
        if (databasePath.IsArchive && databasePath.Assets?.Commands.CurrentExecution is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
                Execute(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs, request, target, quests, parameter, runtimeHealth));
        if (databasePath.Assets is not null)
            return ExecuteMemory(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs,
                request, runtimeHealth, parameter, target: target, quests: quests);
        RequireTime(nowUtcMs);
        if (request is not (ItemUseRequestKind.Normal or ItemUseRequestKind.Batch) ||
            request == ItemUseRequestKind.Normal && quantity != 1) Reject(ItemUseError.InvalidQuantity);
        var plan = plans?.Invoke(expectedTemplateId, request);
        if (parameter.Length != 0 && plan?.RewardContainer is not { RequiresSelection: true })
            Reject(ItemUseError.InvalidSelection);
        var route = plan?.Route ?? (batchDefinitions?.Invoke(expectedTemplateId) is not null
            ? ItemUseRoute.PersonalCurrency : request == ItemUseRequestKind.Normal && definitions(expectedTemplateId) is not null
                ? ItemUseRoute.HpRecovery : ItemUseRoute.Unsupported);
        if (route == ItemUseRoute.RewardContainer && plan?.RewardContainer is { } container)
        {
            var result = UseContainer(accountId, characterId, source, expectedTemplateId, quantity,
                nowUtcMs, container, parameter, runtimeHealth: runtimeHealth);
            return new(result.Before, result.After, result.Profile, null, null) { Container = result };
        }
        if (route == ItemUseRoute.TargetTool && request == ItemUseRequestKind.Normal
            && target is not null && quests is not null)
        {
            var result = UseTargetTool(accountId, characterId, source, expectedTemplateId, nowUtcMs, target, quests);
            return new(result.Before, result.After, result.Profile, null, null) { TargetTool = result };
        }
        if (route == ItemUseRoute.PersonalCurrency)
        {
            var result = UseBatch(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs,
                runtimeHealth: runtimeHealth, requestKind: request);
            return new(result.Before, result.After, result.Profile, null, result);
        }
        if (route == ItemUseRoute.HpRecovery && request == ItemUseRequestKind.Normal)
        {
            var result = Use(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs, runtimeHealth);
            return new(result.Before, result.After, result.Profile, result, null);
        }
        throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition,
            plan?.Diagnostic ?? $"item={expectedTemplateId}:unsupported-use-route:{request}");
    }

    // Fixed macro8006 currency family. C5016 retains zero-cast/zero-cooldown;
    // C21783 can complete a qualified cast or apply its common persistent CD.
    // Validate the whole award
    // list before consumption; a requested batch either commits in full or leaves both
    // the source instance and every balance untouched. It does not multiply a timed buff.
    public ItemBatchUseResult UseBatch(long accountId, long characterId, InventorySlot source,
        uint expectedTemplateId, uint quantity, long nowUtcMs, bool validateOnly = false,
        long? expectedInstance = null, PlayerRuntimeHealth? runtimeHealth = null,
        ItemUseRequestKind requestKind = ItemUseRequestKind.Batch)
    {
        RequireTime(nowUtcMs);
        if (databasePath.IsArchive && databasePath.Assets?.Commands.CurrentExecution is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
                UseBatch(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs, validateOnly, expectedInstance, runtimeHealth, requestKind));
        if (databasePath.Assets is { } assets)
            return assets.Mutate(accountId, characterId, context =>
            {
                var proposal = PlanCurrencyUse(context, characterId, source, expectedTemplateId, quantity,
                    nowUtcMs, runtimeHealth, requestKind, expectedInstance, validateOnly);
                return new CharacterAssetMutation<ItemBatchUseResult>(proposal.Receipt.After, proposal.PersistentProfile,
                    proposal.Receipt) { Recovery = proposal.Recovery, Changed = !validateOnly };
            });
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var persistent = ReadProfile(connection, transaction, characterId);
        var qualified = RequireItemSource(before, persistent, characterId, source, expectedTemplateId, quantity,
            nowUtcMs, runtimeHealth?.Project(persistent), expectedInstance);
        var recovery = ReadRecoveryState(connection, transaction, characterId);
        var plan = PlanCurrencyUseCore(before, persistent, recovery, characterId, qualified.Item, qualified.Definition,
            qualified.Profile, quantity, nowUtcMs, requestKind, expectedInstance, validateOnly);
        if (!validateOnly)
        {
            InventoryStore.ApplyDeferredDelivery(connection, transaction, characterId, before, plan.Receipt.After);
            SaveRecoveryState(connection, transaction, characterId, recovery, plan.Recovery);
            foreach (var balance in plan.Receipt.CurrencyBalances)
                CharacterCurrencyStore.Set(connection, transaction, characterId, balance.CurrencyKey, balance.After);
        }
        transaction.Commit();
        return plan.Receipt;
    }

    public ItemUseResult Use(long accountId, long characterId, InventorySlot source,
        uint expectedTemplateId, uint quantity, long nowUtcMs, PlayerRuntimeHealth? runtimeHealth = null)
    {
        RequireTime(nowUtcMs);
        if (quantity != 1) Reject(ItemUseError.InvalidQuantity);
        if (databasePath.IsArchive && databasePath.Assets?.Commands.CurrentExecution is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId, () =>
                Use(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs, runtimeHealth));
        if (databasePath.Assets is not null)
            return ExecuteMemory(accountId, characterId, source, expectedTemplateId, quantity, nowUtcMs,
                ItemUseRequestKind.Normal, runtimeHealth).Recovery
                ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var state = ReadRecoveryState(connection, transaction, characterId);
        var plan = PlanRecoveryUse(characterId, before, ReadProfile(connection, transaction, characterId),
            state, source, expectedTemplateId, quantity, nowUtcMs, runtimeHealth);
        InventoryStore.ApplyDeferredDelivery(connection, transaction, characterId, before, plan.Receipt.After);
        SaveRecoveryState(connection, transaction, characterId, state, plan.State);
        var saved = ReadRecoveryState(connection, transaction, characterId);
        var receipt = plan.Receipt with { AppliedBuffs = saved.Effects.Where(s =>
            plan.Receipt.AppliedBuffs.Any(b => b.EffectId == s.EffectId)).Select(Display).ToArray() };
        transaction.Commit();
        return receipt;
    }

    // Offline catch-up is a local policy. Full/over-max/dead characters still consume due ticks,
    // so an expired effect cannot be banked and later used to revive or replace lost HP.
    public ItemRecoveryAdvanceResult Advance(long accountId, long characterId, long nowUtcMs,
        uint? authoritativeCurrentHp = null, PlayerRuntimeHealth? runtimeHealth = null)
    {
        RequireTime(nowUtcMs);
        if (databasePath.IsArchive)
        {
            if (databasePath.Assets?.Commands.CurrentExecution is null)
                return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                    () => Advance(accountId, characterId, nowUtcMs, authoritativeCurrentHp, runtimeHealth));
            return databasePath.Assets!.Mutate(accountId, characterId, context =>
            {
                var memoryProfile = context.State.Profile;
                if (runtimeHealth is not null)
                {
                    if (authoritativeCurrentHp != runtimeHealth.CurrentHp)
                        throw new InvalidDataException("runtime-health-recovery-context-mismatch");
                    memoryProfile = ProjectMemoryHealth(memoryProfile, runtimeHealth);
                }
                else if (authoritativeCurrentHp is { } observedHp) memoryProfile = memoryProfile with { CurrentHp = observedHp };
                var planned = PlanRecoveryAdvance(memoryProfile, context.State.Recovery, nowUtcMs);
                return new CharacterAssetMutation<ItemRecoveryAdvanceResult>(context.State.Inventory,
                    context.State.Profile with { CurrentHp = planned.Receipt.Profile.CurrentHp }, planned.Receipt)
                { Recovery = planned.State, Changed = planned.Receipt.ProcessedTicks != 0 };
            });
        }
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var profile = ReadProfile(connection, transaction, characterId);
        var persistedHp = profile.CurrentHp;
        if (runtimeHealth is not null)
        {
            if (authoritativeCurrentHp != runtimeHealth.CurrentHp)
                throw new InvalidDataException("runtime-health-recovery-context-mismatch");
            profile = runtimeHealth.Project(profile);
        }
        if (authoritativeCurrentHp is { } sceneHp) profile = profile with { CurrentHp = sceneHp };
        var state = ReadRecoveryState(connection, transaction, characterId);
        var plan = PlanRecoveryAdvance(profile, state, nowUtcMs);
        SaveRecoveryState(connection, transaction, characterId, state, plan.State);
        var hp = plan.Receipt.Profile.CurrentHp;
        if (hp != persistedHp)
        {
            CharacterProfilePersistence.Patch(connection, transaction, characterId,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = hp });
        }
        transaction.Commit();
        return plan.Receipt;
    }

    private static HpRecoveryEffect[] ValidateDefinition(ItemUseDefinition definition, uint templateId)
    {
        if (definition.ItemId != templateId || definition.CooldownGroup == 0 || definition.CooldownMilliseconds < 0 ||
            definition.Consumption is not (ItemUseConsumption.ConsumeOne or ItemUseConsumption.ReusableCandidate) ||
            definition.RecoveryEffects is null || definition.RecoveryEffects.Count == 0)
            Reject(ItemUseError.MalformedDefinition);
        var effects = definition.RecoveryEffects.ToArray();
        var ids = new HashSet<uint>();
        foreach (var effect in effects)
            if (effect is null || effect.EffectId is 0 or > int.MaxValue || effect.HpPerTick == 0 ||
                effect.TickCount is < 1 or > 3600 || effect.TickIntervalMilliseconds is < 1 or > 60000 ||
                !ids.Add(effect.EffectId))
                Reject(ItemUseError.MalformedDefinition);
        return effects;
    }

    private static CharacterInitialProfile ReadProfile(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        using var command = Command(connection, transaction, characterId, """
            SELECT characters.class_id,profile_json FROM characters
            JOIN character_profile_snapshots ON character_id=characters.id WHERE characters.id=@character;
            """);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new ItemUseOperationException(ItemUseError.InvalidProfile);
        CharacterInitialProfile? profile;
        try { profile = JsonSerializer.Deserialize<CharacterInitialProfile>(reader.GetString(1)); }
        catch (JsonException) { throw new ItemUseOperationException(ItemUseError.InvalidProfile); }
        if (profile is null || profile.ClassMask == 0 || profile.ClassMask != reader.GetInt64(0) ||
            profile.Level == 0 || profile.MaxHp == 0)
            throw new ItemUseOperationException(ItemUseError.InvalidProfile);
        reader.Close();
        profile = CharacterProfilePersistence.ProjectCurrentHp(connection, characterId, profile);
        return CharacterCurrencyStore.Hydrate(connection, transaction, characterId, profile);
    }

    private static bool ClassAllowed(uint characterMask, uint requiredMask) =>
        requiredMask == 0 || (characterMask & requiredMask) != 0;

    private static void RequireTime(long nowUtcMs)
    {
        if (nowUtcMs < 0) Reject(ItemUseError.InvalidTime);
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Reject(ItemUseError error, string? diagnostic = null) => throw new ItemUseOperationException(error, diagnostic);

    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, long characterId, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@character", characterId);
        return command;
    }
}
