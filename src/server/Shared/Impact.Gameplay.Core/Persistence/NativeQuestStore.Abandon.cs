using Impact.Map.Runtime;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed record QuestAbandonReceipt(uint MissionId, QuestClientSnapshot Snapshot,
    IReadOnlyList<uint> ReopenedMissions, IReadOnlyList<uint> RemoveEffects);

public sealed partial class NativeQuestStore
{
    // A normal online asset proposal, not the offline GM dependency reset. It
    // never rewards, opens a connection, removes completed history or clears
    // source receipts that still fence an old death/event replay.
    internal CharacterAssetMutation<QuestAbandonReceipt> PlanAbandonMemory(
        CharacterAssetMutationContext source, long account, long character, uint mission)
    {
        if (account <= 0 || character <= 0) throw new ArgumentOutOfRangeException(nameof(character));
        var definition = Definition(mission);
        var before = source.State;
        var previous = before.Quests.Progress.GetValueOrDefault(mission);
        if (previous?.Status == QuestStatus.Completed) throw new InvalidDataException("已交付的任务不能放弃，也不会撤回奖励。");
        if (previous is null)
            return new(before.Inventory, before.Profile, new(mission,
                ReadMemorySnapshot(before.Profile, before.Inventory, before.Quests), [], [])) { Changed = false };
        // V15 SetFMS check=true rejects Flag bit0 on the 3/4 -> 0 path.
        // Current raw flag layout is confirmed; this server business mapping
        // remains a candidate, independent of current native packet evidence.
        if (definition.FlagsRaw is not { } flags) throw new InvalidDataException($"mission={mission}: 任务标记原值未映射。");
        if ((flags & 1) != 0) throw new InvalidDataException("该任务的资料标记不允许放弃。");
        if (before.Quests.SceneTransfers.Any(value => !value.Completed))
            throw new InvalidDataException("正在执行传送，请完成传送后再放弃任务。");
        if (definition.CompletionItemCleanup.Error is { } error) throw new InvalidDataException(error);
        var cleanup = rules.PlanItemCleanup(definition, new(account, character, new Dictionary<string, long>()));
        foreach (var effect in cleanup)
            if (effect.Kind != QuestNativeEffects.RecycleItem || effects.Validate(effect) is { })
                throw new InvalidDataException($"mission={mission}: 放弃任务物品回收资料未映射。");
        var others = before.Quests.Progress.Values.Where(value => value.MissionId != mission
                && value.Status is QuestStatus.Active or QuestStatus.Ready)
            .Select(value => Definition(value.MissionId)).ToArray();
        // Shared templates have no per-instance task provenance. Preserve them
        // rather than consuming another active mission's actual inventory.
        var protectedArguments = others.SelectMany(value => value.Scripts.Values.SelectMany(script => script.Instructions)
                .Concat(value.CompletionItemCleanup.Instructions))
            .SelectMany(value => value.Arguments).ToHashSet(StringComparer.Ordinal);
        cleanup = cleanup.Where(effect => !protectedArguments.Contains(effect.Arguments[0])).ToArray();
        var itemIds = cleanup.Select(effect => QuestNativeRules.U(effect.Arguments[0])).ToHashSet();
        var removeEffects = BuffsToRecycle(mission).Where(effect => !others.Any(other =>
            other.Scripts[QuestPhase.Objective].Instructions.Any(instruction => instruction.Name == "CheckBuff"
                && instruction.Arguments.Count == 8 && instruction.Arguments[1] == effect.ToString(System.Globalization.CultureInfo.InvariantCulture))))
            .ToArray();
        var context = new QuestMemoryEffectsContext(character, source);
        effects.ApplyMemory(context, cleanup);
        var reopened = definition.Scripts[QuestPhase.AcceptAction].Instructions
            .Where(value => value.Name == "AcceptCloseMission").SelectMany(value => value.Arguments)
            .Select(QuestNativeRules.U).Where(id => before.Profile.QuestDisabledMissions.Contains(id)
                && !before.Quests.Progress.ContainsKey(id)).Distinct().Where(id =>
                    !before.Quests.Progress.Values.Where(value => value.MissionId != mission).Select(value => Definition(value.MissionId))
                        .Any(other => other.Scripts[QuestPhase.AcceptAction].Instructions.Where(value => value.Name == "AcceptCloseMission")
                            .SelectMany(value => value.Arguments).Contains(id.ToString(System.Globalization.CultureInfo.InvariantCulture))))
            .ToArray();
        foreach (var id in reopened) _ = Definition(id);
        var itemSources = before.Quests.ItemSceneEvents.Where(value => itemIds.Contains(value.ItemId))
            .Select(value => value.Identity).ToHashSet();
        var tasks = context.Quests with
        {
            Progress = context.Quests.Progress.Where(pair => pair.Key != mission).ToDictionary(),
            Objectives = context.Quests.Objectives.Where(pair => pair.Key.MissionId != mission).ToDictionary(),
            // Mark outboxes terminal in this same save prefix. Merely dropping
            // them from memory would resurrect uncompleted rows on reentry.
            SceneEvents = context.Quests.SceneEvents.ToDictionary(pair => pair.Key, pair =>
                pair.Key.MissionId == mission ? pair.Value with { Completed = true } : pair.Value),
            RetiredQuestSceneSources = context.Quests.RetiredQuestSceneSources.Concat(context.Quests.SceneEvents.Values
                .Where(value => value.Key.MissionId == mission && !value.Completed).Select(value => value with { Completed = true }))
                .DistinctBy(value => value.SourceIdentity).ToArray(),
            ItemSceneEvents = context.Quests.ItemSceneEvents.Select(value => itemSources.Contains(value.Identity)
                ? value with { Completed = true } : value).ToArray(),
            SceneEventProgress = context.Quests.SceneEventProgress.Select(run => !run.Progress.Completed
                && (run.Origin.QuestKey?.MissionId == mission || itemSources.Contains(run.Origin.OriginIdentity))
                    ? run with { Progress = new(checked(run.Progress.StepSequence + 1), run.Progress.QueueSequence, [], null, true)
                        { Termination = MapSceneEventTermination.SceneRetired } } : run).ToArray(),
            SceneBuffs = context.Quests.SceneBuffs.Where(pair => !removeEffects.Contains(pair.Key)).ToDictionary()
        };
        var profile = context.Profile with
        {
            QuestDisabledMissions = context.Profile.QuestDisabledMissions.Except(reopened).ToArray(),
            QuestTrackingSlots = context.Profile.QuestTrackingSlots?.Where(slot => slot.Kind is not (1 or 2) || slot.Id != mission).ToArray()
        };
        return new(context.Inventory, profile,
            new(mission, ReadMemorySnapshot(profile, context.Inventory, tasks), reopened, removeEffects)) { Quests = tasks };
    }
}
