using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed record GmQuestRetestSelection(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long AccountId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long CharacterId,
    uint RootMissionId, uint PreserveCompletedMissionId = 0);
public sealed record GmQuestRetestApply(Guid RequestId, GmQuestRetestSelection Selection, string PlanHash, string Reason);
public sealed record GmQuestRetestItem(uint ItemId, long Quantity);
public sealed record GmQuestRetestPreview(GmQuestRetestSelection Selection, long AssetVersion, long OwnerEpoch,
    uint[] ResetMissions, uint[] ReopenBranches, GmQuestRetestItem[] RemoveItems, uint[] RemoveBuffs,
    uint[] ClearCooldowns, string[] Blockers, string PlanHash);
public sealed record GmQuestRetestResult(Guid RequestId, GmQuestRetestPreview Plan, long AssetVersion,
    string CommittedUtc, bool Replayed = false);

// Explicit offline administrative operation. Game routes it to Archive; its
// row/epoch fence prevents an old async save or a concurrent login overwriting it.
public sealed partial class GmQuestRetestStore(BusinessDatabaseTarget target, ClientResourceCatalog resources)
{
    private readonly ClientQuestCatalog quests = new(resources);
    private readonly ClientItemUseCatalog uses = new(resources);
    public static void Validate(GmQuestRetestSelection selection)
    {
        if (selection.AccountId <= 0 || selection.CharacterId <= 0 || selection.RootMissionId == 0
            || selection.RootMissionId >= ushort.MaxValue || selection.RootMissionId == selection.PreserveCompletedMissionId)
            throw new ArgumentException("请选择实际账号、角色、重测起始任务和不同的已完成前置任务。");
    }
    public GmQuestRetestPreview Preview(GmQuestRetestSelection selection)
    {
        Validate(selection);
        if (target.Archive is { } remote)
            return remote.Invoke<GmQuestRetestPreview>(ArchiveBusinessOperation.GmQuestRetestPreview, selection,
                selection.AccountId, selection.CharacterId);
        using var db = BusinessDatabase.OpenForCharacter(target, selection.CharacterId);
        using var tx = db.BeginTransaction(deferred: true);
        var plan = Build(db, tx, selection).Preview;
        tx.Commit(); return plan;
    }
    private sealed record Plan(GmQuestRetestPreview Preview, CharacterInitialProfile Profile,
        InventorySnapshot Inventory, CharacterQuestAssetState Quests, CharacterQuestAssetState After,
        CharacterInitialProfile AfterProfile, QuestEventReceiptKey[] ClearReceipts, Guid[] ClearRuns, uint[] ItemTemplates);

    private Plan Build(BusinessConnection db, BusinessTransaction tx, GmQuestRetestSelection selection, bool write = false)
    {
        BusinessDatabase.RequireOwner(db, tx, selection.AccountId, selection.CharacterId);
        long version, epoch; bool online;
        using (var state = Command(db, tx, selection.CharacterId,
            "SELECT asset_version,owner_epoch,owner_token FROM character_asset_state WHERE character_id=@character" + (write ? " FOR UPDATE;" : ";")))
        using (var row = state.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidDataException("角色资产尚未初始化。");
            version = row.GetInt64(0); epoch = row.GetInt64(1); online = !row.IsDBNull(2);
        }
        var owned = new CharacterAssetReadContext(db, tx, selection.AccountId, selection.CharacterId);
        var profile = owned.Profile; var inventory = owned.Inventory;
        var tasks = CharacterQuestAssetStore.Load(db, tx, selection.AccountId, selection.CharacterId);
        var blockers = new List<string>();
        if (online) blockers.Add("角色仍持有在线资产租约，请退出游戏并等待正常保存完成后重新预览。");
        if (selection.PreserveCompletedMissionId != 0
            && tasks.Progress.GetValueOrDefault(selection.PreserveCompletedMissionId)?.Status != QuestStatus.Completed)
            blockers.Add("指定保留的前置任务尚未交付；不会伪造完成记录。");
        var all = quests.GetAll();
        if (quests.Get(selection.RootMissionId) is null) throw new InvalidDataException("起始任务不在当前资料中。");
        var closure = Descendants(all, selection.RootMissionId);
        if (closure.Contains(selection.PreserveCompletedMissionId)) blockers.Add("前置保留任务位于重测依赖闭包中，存在循环或选择冲突。");
        var selected = closure.Where(id => id == selection.RootMissionId || tasks.Progress.ContainsKey(id)
            || profile.QuestDisabledMissions.Contains(id) || tasks.SceneEvents.Keys.Any(key => key.MissionId == id)
            || tasks.Objectives.Keys.Any(key => key.MissionId == id)
            || tasks.SceneEventProgress.Any(run => run.Origin.QuestKey?.MissionId == id))
            .Order().ToArray();
        var definitions = selected.Select(id => quests.Get(id) ?? throw new InvalidDataException($"任务资料缺失：{id}")).ToArray();
        var itemIds = definitions.SelectMany(ItemReferences).ToHashSet();
        var buffIds = definitions.SelectMany(definition => definition.Scripts[QuestPhase.Objective].Instructions
            .Where(instruction => instruction.Name == "CheckBuff" && instruction.Arguments.Count == 8)
            .Select(instruction => QuestNativeRules.U(instruction.Arguments[1]))).ToHashSet();
        foreach (var item in itemIds)
        {
            var info = uses.Inspect(item);
            foreach (var effect in info.Effects) buffIds.Add(effect.EffectId);
        }
        var unaffected = tasks.Progress.Values.Where(task => !closure.Contains(task.MissionId)
            && task.Status is QuestStatus.Active or QuestStatus.Ready).Select(task => quests.Get(task.MissionId)
                ?? throw new InvalidDataException($"活动任务资料缺失：{task.MissionId}")).ToArray();
        foreach (var active in unaffected)
            if (ItemReferences(active).Intersect(itemIds).Any() || active.Scripts[QuestPhase.Objective].Instructions
                .Where(instruction => instruction.Name == "CheckBuff" && instruction.Arguments.Count == 8)
                .Any(instruction => buffIds.Contains(QuestNativeRules.U(instruction.Arguments[1]))))
                blockers.Add($"活动任务{active.Id}共用本次道具或Buff，需调整重测范围。");
        if (tasks.PendingSceneEvents.Count != 0) blockers.Add("存在未归属到任务的待执行场景来源，需先处理完成，避免误删其它事件。");
        if (tasks.SceneTransfers.Any(transfer => !transfer.Completed)) blockers.Add("存在未完成传送，需先完成或正常恢复。");
        var close = definitions.SelectMany(definition => definition.Scripts[QuestPhase.AcceptAction].Instructions
            .Where(instruction => instruction.Name == "AcceptCloseMission").SelectMany(instruction => instruction.Arguments)
            .Select(QuestNativeRules.U)).Concat(closure).ToHashSet();
        close.Remove(selection.PreserveCompletedMissionId);
        var branches = profile.QuestDisabledMissions.Where(close.Contains).Distinct().Order().ToArray();
        var bags = inventory.Containers.Where(container => container.Kind == InventoryContainerKind.Bag)
            .Select(container => container.Id).ToHashSet();
        var remove = inventory.Items.Where(item => bags.Contains(item.ContainerId) && itemIds.Contains(item.TemplateId))
            .GroupBy(item => item.TemplateId).Select(group => new GmQuestRetestItem(group.Key, group.Sum(item => (long)item.Quantity)))
            .OrderBy(item => item.ItemId).ToArray();
        var rewardIds = definitions.SelectMany(definition => definition.Scripts[QuestPhase.RewardAction].Instructions
            .Where(instruction => instruction.Name == "RewardItem" && instruction.Arguments.Count == 2)
            .Select(instruction => QuestNativeRules.U(instruction.Arguments[0]))).ToHashSet();
        if (remove.Any(item => rewardIds.Contains(item.ItemId)))
            blockers.Add("回收模板与本次保留的物品奖励重叠，缺少实例来源证据，不能自动区分。");
        var cooldowns = itemIds.Select(item => uses.Inspect(item)).Where(info => info.Diagnostic is null)
            .Select(info => info.CooldownGroup == 0 ? 0x80000000u | info.ItemId : info.CooldownGroup).Distinct().Order().ToArray();
        var targets = definitions.SelectMany(definition => definition.Scripts[QuestPhase.Objective].Instructions
            .Where(instruction => instruction.Name == "MonsterKilled" && instruction.Arguments.Count == 3)
            .Select(instruction => (QuestObjectiveEventKind.MonsterKilled, QuestNativeRules.U(instruction.Arguments[0])))
            .Concat(definition.FinishNpcId == 0 ? [] : new[] { (QuestObjectiveEventKind.NpcTalk, definition.FinishNpcId) })).ToHashSet();
        var receipts = tasks.EventReceipts.Where(pair => targets.Contains((pair.Key.Kind, pair.Value))).Select(pair => pair.Key).ToArray();
        var itemSources = tasks.ItemSceneEvents.Where(root => itemIds.Contains(root.ItemId)).Select(root => root.Identity).ToHashSet();
        var runs = tasks.SceneEventProgress.Where(run => run.Origin.QuestKey is { } key && closure.Contains(key.MissionId)
            || itemSources.Contains(run.Origin.OriginIdentity)).Select(run => run.Origin.RunId).ToHashSet();
        var after = tasks with
        {
            Progress = tasks.Progress.Where(pair => !closure.Contains(pair.Key)).ToDictionary(),
            Objectives = tasks.Objectives.Where(pair => !closure.Contains(pair.Key.MissionId)).ToDictionary(),
            EventReceipts = tasks.EventReceipts.Where(pair => !receipts.Contains(pair.Key)).ToDictionary(),
            ReceiptOrder = tasks.ReceiptOrder.Where(key => !receipts.Contains(key)).ToArray(),
            SceneEvents = tasks.SceneEvents.Where(pair => !closure.Contains(pair.Key.MissionId)).ToDictionary(),
            ItemSceneEvents = tasks.ItemSceneEvents.Where(root => !itemIds.Contains(root.ItemId)).ToArray(),
            SceneEventProgress = tasks.SceneEventProgress.Where(run => !runs.Contains(run.Origin.RunId)).ToArray(),
            PendingClientTrigger = null,
            SceneBuffs = tasks.SceneBuffs.Where(pair => !buffIds.Contains(pair.Key)).ToDictionary()
        };
        var updated = profile with
        {
            PacketField176 = quests.ProgressionEudemonStage(after.Progress.Values.Where(p => p.Status == QuestStatus.Completed).Select(p => p.MissionId)),
            QuestDisabledMissions = profile.QuestDisabledMissions.Where(id => !close.Contains(id)).ToArray(),
            QuestTrackingSlots = profile.QuestTrackingSlots?.Where(slot => slot.Kind is not (1 or 2) || !closure.Contains(slot.Id)).ToArray()
        };
        var preview = new GmQuestRetestPreview(selection, version, epoch, selected, branches, remove,
            buffIds.Order().ToArray(), cooldowns, blockers.ToArray(), "");
        var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(new
        { preview, catalog = resources.GameSha256, quests = tasks, inventory, profile })))).ToLowerInvariant();
        return new(preview with { PlanHash = hash }, profile, inventory, tasks, after, updated, receipts, runs.ToArray(), itemIds.ToArray());
    }
    internal static HashSet<uint> Descendants(IReadOnlyList<QuestDefinition> definitions, uint root)
    {
        var result = new HashSet<uint> { root }; bool changed;
        do
        {
            changed = false;
            foreach (var definition in definitions)
                if (!result.Contains(definition.Id) && definition.Scripts[QuestPhase.AcceptCondition].Instructions
                    .Where(instruction => instruction.Name == "If_FMS" && instruction.Arguments.Count == 2)
                    .SelectMany(instruction => instruction.Arguments[0].Split(';')).Any(value => uint.TryParse(value, out var id) && result.Contains(id)))
                    changed |= result.Add(definition.Id);
        } while (changed);
        return result;
    }
    private static IEnumerable<uint> ItemReferences(QuestDefinition definition)
    {
        foreach (var entry in definition.CompletionItemCleanup.Instructions)
        {
            if (entry.Arguments.Count != 2 || !uint.TryParse(entry.Arguments[0], out var id) || id == 0)
                throw new InvalidDataException($"任务{definition.Id}回收列表未映射。");
            yield return id;
        }
        foreach (var instruction in definition.Scripts[QuestPhase.AcceptAction].Instructions.Where(instruction => instruction.Name == "AcceptInventoryItem"))
            yield return QuestNativeRules.U(instruction.Arguments[0]);
        foreach (var instruction in definition.Scripts[QuestPhase.Objective].Instructions)
            if (instruction.Name is "ItemCollect" or "NPCItem") yield return QuestNativeRules.U(instruction.Arguments[0]);
            else if (instruction.Name is "MonsterTreasureGot" or "ItemGot" or "ItemGiven") yield return QuestNativeRules.U(instruction.Arguments[2]);
    }
    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    { var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql; command.Parameters.AddWithValue("@character", character); return command; }
}
