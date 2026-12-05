using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    // A cast start admits only the exact source/definition/cooldown. Actual
    // Once RNG, active scene branches and lasting effects are qualified at
    // completion, against the Map-owned retained proposal.
    public CharacterAssetMutation<SelfEventItemUseResult> PlanSelfItemSourcePreviewMemory(
        CharacterAssetMutationContext source, long character, InventorySlot slot,
        uint id, long now, PlayerRuntimeHealth health)
    {
        RequireTime(now);
        var definition = SelfEventItem(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        RequireSelfItemDefinition(definition, id);
        var (item, _, current) = RequireMemoryItemSource(source, character, slot, id, 1, now, health);
        RequireSelfItemProfile(definition, current);
        RequireMemoryItemCooldownReady(source.State.Recovery, definition.CooldownKey, now);
        return new(source.State.Inventory, source.State.Profile,
            new(source.State.Inventory, source.State.Inventory, current, item.InstanceId)) { Changed = false };
    }

    // Start is a no-change preview. Completion requires the host's exact live
    // scene/effect capability; the entire asset proposal is frozen before that
    // capability precompiles and accepts its factories and lasting state.
    public CharacterAssetMutation<SelfEventItemUseResult> PlanSelfEventItemMemory(
        CharacterAssetMutationContext source, long character, InventorySlot slot, uint id, long now,
        SharedSceneActor actor, uint map, ClientQuestSceneEventCatalog? scenes,
        long? expectedInstance = null, Func<SceneEventCondition, bool>? liveCondition = null,
        IReadOnlyList<ItemSceneEventReference>? emittedEvents = null,
        CandidateEffectBatchResult? effects = null, TimeSpan effectNow = default,
        NativeQuestStore? quests = null, long account = 0)
    {
        RequireTime(now);
        var definition = SelfEventItem(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        RequireSelfItemDefinition(definition, id);
        if (expectedInstance is not null && effects is null)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-completion-requires-effect-proposal");
        if (effects is not null && (effects.Outcomes.Any(outcome => !outcome.Accepted || outcome.Suppressed
                || outcome.Application.Caster.ActorId != actor.ActorId || outcome.Application.Target.ActorId != actor.ActorId
                || !outcome.Application.PersistSelfEffect)
            || !effects.Outcomes.Select(outcome => outcome.Application.EffectId).SequenceEqual(definition.EffectIds)))
            throw new InvalidDataException("Self item effect roots do not match the complete qualified item proposal.");
        if (!actor.IsAlive || actor.ActorId != character || definition.Events.Any(e => e.MapId != map))
            Reject(ItemUseError.InvalidTarget);
        var (item, _, current) = RequireMemoryItemSource(source, character, slot, id, 1, now,
            PlayerRuntimeHealth.FromActor(actor), expectedInstance);
        RequireSelfItemProfile(definition, current);
        RequireMemoryItemCooldownReady(source.State.Recovery, definition.CooldownKey, now);
        var roots = RequireSelfItemEventClosure(definition, emittedEvents, effects);
        RequireSelfItemActiveBranches(roots, scenes,
            condition => EvaluateMemoryPlayerItemCondition(source.State, current, condition), liveCondition);
        var before = source.State.Inventory;
        if (expectedInstance is null)
            return new(before, source.State.Profile, new(before, before, current, item.InstanceId)) { Changed = false };
        var after = definition.Consumption == ItemUseConsumption.ConsumeOne
            ? PlanItemConsumption(before, character, item, 1) : before;
        var recovery = PlanMemoryItemCooldown(source.State.Recovery,
            definition.CooldownKey, definition.CooldownMilliseconds, now);
        var tasks = PlanSceneEffectTransitions(source.State.Quests, actor.ActorId, effects!, effectNow, now);
        if (roots.Count != 0)
            tasks = tasks with { ItemSceneEvents = [.. tasks.ItemSceneEvents,
                .. roots.Select(root => new QuestItemSceneAsset(Guid.NewGuid(), id, root.MapId, root.EventId))] };
        var proposal = new CharacterAssetMutation<SelfEventItemUseResult>(after, source.State.Profile,
            new(before, after, current, item.InstanceId))
        {
            Recovery = recovery, Quests = tasks,
            Changed = !ReferenceEquals(before, after) || !ReferenceEquals(recovery, source.State.Recovery)
                || !ReferenceEquals(tasks, source.State.Quests)
        };
        if (quests is null) return proposal;
        if (account <= 0) Reject(ItemUseError.InvalidProfile, "self-item-task-memory-account-required");
        var refreshed = quests.RefreshReadyMemory(source, account, character, proposal, out var credit);
        return refreshed with { Result = refreshed.Result with { QuestCredit = credit } };
    }

    private static void RequireSelfItemDefinition(SelfEventItemDefinition definition, uint id)
    {
        if (definition.ItemId != id || !Enum.IsDefined(definition.Consumption)
            || definition.Events is null || definition.EffectIds is not { Count: > 0 }
            || definition.EffectIds.Any(effect => effect == 0) || definition.EffectIds.Distinct().Count() != definition.EffectIds.Count)
            Reject(ItemUseError.MalformedDefinition);
    }

    private static void RequireSelfItemProfile(SelfEventItemDefinition definition, CharacterInitialProfile current)
    {
        if (current.Level < definition.RequiredLevel
            || definition.MaximumLevel > 0 && current.Level > definition.MaximumLevel
            || !ClassAllowed(current.ClassMask, definition.ClassMask))
            Reject(ItemUseError.RequirementNotMet);
    }

    private static IReadOnlyList<ItemSceneEventReference> RequireSelfItemEventClosure(SelfEventItemDefinition definition,
        IReadOnlyList<ItemSceneEventReference>? emittedEvents, CandidateEffectBatchResult? effects)
    {
        if (emittedEvents?.Any(root => !definition.Events.Contains(root)) == true || effects is { Accepted: false })
            throw new InvalidDataException("Item effect proposal does not match its qualified event closure.");
        if (effects is not null)
        {
            var actual = effects.WorldActions.Select(action => action.Command).OfType<CandidateEffectSceneEventCommand>()
                .Select(command => new ItemSceneEventReference(command.MapId, command.EventId)).ToArray();
            if (actual.Any(root => !definition.Events.Contains(root))
                || emittedEvents is not null && !emittedEvents.SequenceEqual(actual))
                throw new InvalidDataException("Item scene roots differ from its actual fixed effect outcomes.");
            return Array.AsReadOnly(actual);
        }
        return emittedEvents ?? definition.Events;
    }

    private static void RequireSelfItemActiveBranches(IReadOnlyList<ItemSceneEventReference> roots,
        ClientQuestSceneEventCatalog? scenes, Func<ScenePlayerEventCondition, bool> playerCondition,
        Func<SceneEventCondition, bool>? liveCondition)
    {
        foreach (var root in roots)
        {
            var graph = scenes?.GetForMap(root.MapId, root.EventId).Graph
                ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
            if (!graph.Events.TryGetValue(root.EventId, out var program)
                || liveCondition?.Invoke(new SceneEventStateCondition(root.EventId, true)) == false
                || !program.Branches.Any(branch => branch.Conditions.All(condition => condition is ScenePlayerEventCondition player
                    ? playerCondition(player) : liveCondition?.Invoke(condition) == true)))
                throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "no-active-item-event-branch");
        }
    }

    internal static bool EvaluateMemoryPlayerItemCondition(CharacterAssetSnapshot source,
        CharacterInitialProfile profile, ScenePlayerEventCondition condition)
    {
        if (condition.Macro == "Event_If_Level")
            return SceneEventExecutor.Compare(profile.Level, condition.Second, condition.First);
        if (condition.Macro == "Event_If_Gender")
            return source.EquipmentEligibility is { } appearance
                && CharacterBodyType.TryEventSelector(condition.First, out var body) && appearance.BodyType == body;
        if (condition.Macro != "Event_If_MissionCheck")
            throw new InvalidDataException("Unqualified player item scene condition.");
        var status = source.Quests.Progress.GetValueOrDefault(condition.Second)?.Status;
        return condition.First switch
        {
            26 => status is QuestStatus.Active or QuestStatus.Ready,
            27 => status == QuestStatus.Completed,
            28 => status != QuestStatus.Completed,
            _ => throw new InvalidDataException("Unqualified player item task condition.")
        };
    }
}
