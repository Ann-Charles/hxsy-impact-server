using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed record QuestCompletedItemCleanup(uint MissionId, InventorySnapshot Before, InventorySnapshot After);

public sealed partial class NativeQuestStore
{
    // Explicit selected historical settlement repair. Never sweep all completed
    // quests on login: an old item template may have acquired a new owner/use.
    public CharacterAssetMutation<QuestCompletedItemCleanup> PlanCompletedItemCleanupMemory(
        CharacterAssetMutationContext source, long account, long character, uint mission)
    {
        if (account <= 0 || character <= 0 || source.State.Quests.Progress.GetValueOrDefault(mission)?.Status != QuestStatus.Completed)
            throw new InvalidDataException("Selected quest is not durably completed for this owner.");
        var definition = Definition(mission);
        if (definition.CompletionItemCleanup.Error is { } error) throw new InvalidDataException(error);
        var planned = rules.PlanItemCleanup(definition, new(account, character, new Dictionary<string, long>()));
        foreach (var effect in planned)
            if (effect.Kind != QuestNativeEffects.RecycleItem || effects.Validate(effect) is { })
                throw new InvalidDataException("Selected completed quest has an unsupported cleanup entry.");
        var ids = planned.Select(effect => effect.Arguments[0]).ToHashSet(StringComparer.Ordinal);
        // Conservative conflict guard for an explicit old settlement: preserve
        // any template referenced by a current task rather than assume origin.
        foreach (var task in source.State.Quests.Progress.Values.Where(task => task.Status is QuestStatus.Active or QuestStatus.Ready))
            if (Definition(task.MissionId).Scripts.Values.SelectMany(script => script.Instructions)
                .SelectMany(instruction => instruction.Arguments).Any(ids.Contains))
                throw new InvalidDataException($"Completed-item cleanup conflicts with active mission={task.MissionId}.");
        var context = new QuestMemoryEffectsContext(character, source);
        effects.ApplyMemory(context, planned);
        return new(context.Inventory, source.State.Profile, new(mission, source.State.Inventory, context.Inventory))
        { Changed = !ReferenceEquals(context.Inventory, source.State.Inventory) };
    }
}
