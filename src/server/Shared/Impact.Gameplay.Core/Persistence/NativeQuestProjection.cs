using System.Collections.Frozen;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    // Presentation only. No connection, transaction, reward, objective credit or
    // persistence barrier. Delivery revalidates the current facts in its transaction.
    internal QuestClientSnapshot ProjectLive(long account, long character, QuestClientSnapshot durable,
        CharacterInitialProfile profile, InventorySnapshot inventory, SceneKnownEnchantState enchants)
    {
        var states = durable.Progress.ToDictionary(p => p.MissionId, p => p.Status);
        var owned = OwnedItems(inventory);
        var equipment = inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment).Select(c => c.Id).ToHashSet();
        var equipped = inventory.Items.Where(i => equipment.Contains(i.ContainerId)).Select(i => i.TemplateId).ToFrozenSet();
        var projected = durable.Progress.Select(previous =>
        {
            if (previous.Status is not (QuestStatus.Active or QuestStatus.Ready) || Check(previous.MissionId).Count != 0
                || NeedsEnchantFacts(previous.MissionId) && !enchants.IsComplete) return previous;
            var facts = new QuestNativeFacts(previous.MissionId, profile.Level, profile.ClassMask, states, owned, equipped,
                durable.ObjectiveCounts.GetValueOrDefault(previous.MissionId) ?? new Dictionary<int, long>())
            { CreationBoosted = creationBoosted, DisabledMissions = profile.QuestDisabledMissions.ToFrozenSet(), Enchants = enchants };
            var plan = engine.Plan(Definition(previous.MissionId), new(account, character, new Dictionary<string, long>())
                { Native = facts }, previous, QuestOperation.Refresh).Plan;
            return plan is null ? previous : previous with { Status = plan.Next };
        }).ToArray();
        return durable with
        {
            Progress = projected, DisabledMissions = profile.QuestDisabledMissions.ToArray(),
            InventoryGoals = InventoryGoals(projected, inventory,
                mission => durable.ObjectiveCounts.GetValueOrDefault(mission) ?? new Dictionary<int, long>())
        };
    }
}
