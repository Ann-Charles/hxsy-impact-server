using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    // Game/Map preparation must query the same fixed role source as the mutation.
    // Reentering the coordinator here would expose a different proposal/before image.
    internal QuestPlanResult PreviewAcceptanceMemory(CharacterAssetSnapshot state, long account, long character, uint mission)
    {
        var diagnostics = Check(mission);
        if (diagnostics.Count != 0) return new(null, diagnostics, "Unsupported or malformed mission.");
        if (NeedsEnchantFacts(mission) && enchantFacts is not { IsComplete: true })
            return new(null, [], "Complete authoritative Buff facts are unavailable.");
        return engine.Plan(Definition(mission), new(account, character, new Dictionary<string, long>())
        { Native = MemoryFacts(mission, state.Profile, state.Inventory, state.Quests) },
            state.Quests.Progress.GetValueOrDefault(mission), QuestOperation.Accept);
    }

    internal IReadOnlyList<QuestItemTransfer> GetItemTransfersMemory(CharacterAssetSnapshot state, uint npc)
    {
        var held = OwnedItems(state.Inventory);
        return state.Quests.Progress.Values.Where(p => p.Status == QuestStatus.Active && Check(p.MissionId).Count == 0)
            .OrderBy(p => p.MissionId).SelectMany(p => Definition(p.MissionId).Scripts[QuestPhase.Objective].Instructions
                .Where(QuestItemTransfers.IsTransfer).Select(i => QuestItemTransfers.From(Definition(p.MissionId), i, p.Revision)))
            .Where(t => t.NpcId == npc && state.Quests.Objectives.GetValueOrDefault(new(t.MissionId, t.Slot)) < 1
                && (t.Kind != QuestItemTransferKind.Give || held.GetValueOrDefault(t.ItemId) >= t.Quantity)).ToArray();
    }
}
