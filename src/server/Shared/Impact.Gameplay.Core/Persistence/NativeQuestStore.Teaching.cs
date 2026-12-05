using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    internal CharacterAssetMutation<QuestEventCommit> PlanTeachingMemory(CharacterAssetMutationContext source,
        long account, long character, ushort teaching, bool authoritativeAction = false)
    {
        var tasks = source.State.Quests;
        var states = tasks.Progress.ToDictionary(); var counts = tasks.Objectives.ToDictionary();
        var changed = new List<QuestProgress>(); var qualified = false;
        foreach (var previous in states.Values.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready).ToArray())
        {
            var definition = Definition(previous.MissionId);
            var goals = definition.Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name == "TeachingComplete"
                && i.Arguments.Count == 2 && QuestNativeRules.U(i.Arguments[0]) == teaching).ToArray();
            if (goals.Length == 0 || Check(previous.MissionId).Count != 0) continue;
            qualified = true;
            if (goals.All(i => counts.GetValueOrDefault(new(previous.MissionId, i.Slot)) >= 1)) continue;
            if (!authoritativeAction)
                throw new InvalidDataException($"Teaching={teaching} acknowledgement has no completed authoritative action.");
            foreach (var goal in goals) counts[new(previous.MissionId, goal.Slot)] = 1;
            var next = engine.Plan(definition, new(account, character, new Dictionary<string, long>())
                { Native = MemoryFacts(previous.MissionId, source.State.Profile, source.State.Inventory,
                    tasks with { Progress = states, Objectives = counts }) }, previous, QuestOperation.Refresh).Plan
                ?? throw new InvalidDataException("Qualified teaching completion could not refresh its mission.");
            states[previous.MissionId] = previous with { Status = next.Next, Revision = checked(previous.Revision + 1) };
            changed.Add(states[previous.MissionId]);
        }
        if (!qualified && !authoritativeAction) throw new InvalidDataException($"No active TeachingComplete source for teaching={teaching}.");
        var after = tasks with { Progress = states, Objectives = counts };
        return new(source.State.Inventory, source.State.Profile, new(false, changed)
            { ClientSnapshot = ReadMemorySnapshot(source.State.Profile, source.State.Inventory, after) })
            { Changed = changed.Count != 0, Quests = after };
    }
}
