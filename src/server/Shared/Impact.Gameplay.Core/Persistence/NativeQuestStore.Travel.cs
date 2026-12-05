using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    internal CharacterAssetMutation<QuestEventCommit> PlanTravelMemory(CharacterAssetMutationContext source,
        long account, long character, uint map, uint eventId)
    {
        var tasks = source.State.Quests;
        var progress = tasks.Progress.ToDictionary(); var counts = tasks.Objectives.ToDictionary();
        var changed = new List<QuestProgress>();
        foreach (var previous in progress.Values.Where(p => p.Status == QuestStatus.Active).ToArray())
        {
            var definition = Definition(previous.MissionId);
            if (Check(previous.MissionId).Count != 0) continue;
            var goals = definition.Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name == "AreaTravel"
                && QuestNativeRules.U(i.Arguments[0]) == checked(map * 100 + eventId)
                && counts.GetValueOrDefault(new(previous.MissionId, i.Slot)) == 0).ToArray();
            if (goals.Length == 0) continue;
            foreach (var goal in goals) counts[new(previous.MissionId, goal.Slot)] = 1;
            var planned = engine.Plan(definition, new(account, character, new Dictionary<string, long>())
                { Native = MemoryFacts(previous.MissionId, source.State.Profile, source.State.Inventory,
                    tasks with { Progress = progress, Objectives = counts }) }, previous, QuestOperation.Refresh).Plan
                ?? throw new InvalidDataException("Current gateway travel could not refresh its mission.");
            progress[previous.MissionId] = previous with { Status = planned.Next, Revision = checked(previous.Revision + 1) };
            changed.Add(progress[previous.MissionId]);
        }
        var after = changed.Count == 0 ? tasks : tasks with { Progress = progress, Objectives = counts };
        return new(source.State.Inventory, source.State.Profile, new(false, changed)
            { ClientSnapshot = ReadMemorySnapshot(source.State.Profile, source.State.Inventory, after) })
            { Changed = changed.Count != 0, Quests = after };
    }
}
