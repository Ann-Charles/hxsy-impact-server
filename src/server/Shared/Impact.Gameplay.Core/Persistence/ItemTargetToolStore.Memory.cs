using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    internal CharacterAssetMutation<ItemUseExecutionResult> PlanTargetToolMemory(CharacterAssetMutationContext context,
        long account, long character, InventorySlot source, uint id, long now, ToolTargetAuthority authority, NativeQuestStore quests,
        long? expectedInstance = null)
    {
        var (definition, item, live) = QualifyTargetToolMemory(context, character, source, id, now, authority, expectedInstance);
        var recovery = PlanMemoryItemCooldown(context.State.Recovery, definition.CooldownKey, definition.CooldownMilliseconds, now);
        var messages = new List<SceneScreenMessage>();
        var eventContext = new SceneEventExecutionContext(authority.SceneKey,
            SceneEventCapabilities.PlayerCondition | SceneEventCapabilities.ScreenMessage,
            c => EvaluateMemoryPlayerItemCondition(context.State, live, (ScenePlayerEventCondition)c),
            a => { messages.Add((SceneScreenMessage)a); return true; });
        foreach (var itemEvent in definition.Events) SceneEventExecutor.Execute(itemEvent, eventContext);
        if (definition.Consumption is not (ItemUseConsumption.ConsumeOne or ItemUseConsumption.ReusableCandidate))
            Reject(ItemUseError.MalformedDefinition);
        var before = context.State.Inventory;
        var after = definition.Consumption == ItemUseConsumption.ConsumeOne ? PlanItemConsumption(before, character, item, 1) : before;
        var durable = context.State.Profile;
        var credited = quests.PlanEventMemory(context, account, character,
            new(QuestObjectiveEventKind.MonsterKilled, authority.Incarnation, authority.Target.BiologyId), after, durable);
        if (credited.Result.Duplicate) Reject(ItemUseError.DuplicateTarget);
        var result = new ItemTargetToolResult(before, after, live, definition, credited.Result, messages.AsReadOnly());
        var proposal = new CharacterAssetMutation<ItemUseExecutionResult>(after, durable,
            new(before, after, live, null, null) { TargetTool = result }) { Recovery = recovery, Quests = credited.Quests };
        proposal = quests.RefreshReadyMemory(context, account, character, proposal, out var readiness);
        var changed = credited.Result.Progress.Concat(readiness.Progress).GroupBy(p => p.MissionId).Select(g => g.Last()).ToArray();
        var credit = credited.Result with { Progress = changed, ClientSnapshot = readiness.ClientSnapshot };
        return proposal with { Result = proposal.Result with { TargetTool = result with { QuestCredit = credit } } };
    }

    internal CharacterAssetMutation<InventoryItem> PlanTargetToolSourcePreviewMemory(CharacterAssetMutationContext context,
        long character, InventorySlot source, uint id, long now, ToolTargetAuthority authority)
    {
        var (_, item, _) = QualifyTargetToolMemory(context, character, source, id, now, authority, null);
        return new(context.State.Inventory, context.State.Profile, item) { Changed = false };
    }

    private (TargetToolDefinition Definition, InventoryItem Item, CharacterInitialProfile Live) QualifyTargetToolMemory(
        CharacterAssetMutationContext context, long character, InventorySlot source, uint id, long now,
        ToolTargetAuthority authority, long? expectedInstance)
    {
        RequireTime(now);
        var definition = TargetTool(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        if (authority.Incarnation == Guid.Empty || authority.Target.Kind != SceneActorKind.Biology
            || !authority.Target.IsAlive || !authority.Player.IsAlive || authority.Player.ActorId != character
            || definition.Checks.Any(check => authority.Target.BiologyId < check.Minimum || authority.Target.BiologyId > check.Maximum)
            || definition.Events.Any(itemEvent => itemEvent.SceneKey != authority.SceneKey)) Reject(ItemUseError.InvalidTarget);
        var (item, _, live) = RequireMemoryItemSource(context, character, source, id, 1, now,
            PlayerRuntimeHealth.FromActor(authority.Player), expectedInstance);
        if (live.Level < definition.RequiredLevel || definition.MaximumLevel > 0 && live.Level > definition.MaximumLevel
            || !ClassAllowed(live.ClassMask, definition.ClassMask)) Reject(ItemUseError.RequirementNotMet);
        RequireMemoryItemCooldownReady(context.State.Recovery, definition.CooldownKey, now);
        return (definition, item, live);
    }
}
