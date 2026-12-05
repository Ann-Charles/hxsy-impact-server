using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    internal CharacterAssetMutation<IReadOnlyList<QuestEventCommit?>> PlanOwnedDeathsMemory(CharacterAssetMutationContext source,
        long account, long character, uint player, IReadOnlyList<SceneBiologyDeathRecord> records, SceneInstanceKey scene,
        long now, Func<Guid, Func<int>>? deathDraw = null, Func<Guid, uint, Func<InventoryItem>, InventoryItem>? prepareItem = null)
    {
        if (records.Count > RuntimePolicy.DeathSettlementBatchSize) throw new ArgumentOutOfRangeException(nameof(records));
        foreach (var record in records)
            if (player == 0 || record.Incarnation == Guid.Empty || record.Death.Sequence <= 0 || record.FinalActor.Kind != SceneActorKind.Biology
                || record.FinalActor.IsAlive || record.FinalActor.ActorId != record.Death.ActorId || record.FinalActor.BiologyId == 0)
                throw new ArgumentException("Invalid authoritative biology death.");
        var before = source.State.Inventory; var after = before; var tasks = source.State.Quests;
        var results = new List<QuestEventCommit?>(); var ground = new List<GroundTreasure>(); var changed = false;
        var capturedLease = records.Where(r => r.Death.KillerActorId == player).Select(r => r.KillerLease).Distinct().SingleOrDefault();
        if (records.Any(r => r.Death.KillerActorId == player) && capturedLease is null)
            throw new InvalidDataException("Task death source has no killer incarnation.");
        var watermarkKey = new QuestDeathWatermarkKey(scene, capturedLease ?? default);
        var high = tasks.DeathWatermarks.GetValueOrDefault(watermarkKey);
        var originalHigh = high;
        var resolve = effects.MemoryItemDefinition ?? throw new InvalidDataException("Task memory inventory adapter unavailable.");
        foreach (var record in records)
        {
            if (record.Death.KillerActorId != player) { results.Add(null); continue; }
            if (record.Death.Sequence <= originalHigh) { results.Add(new(true, [])); continue; }
            high = Math.Max(high, record.Death.Sequence);
            var eventSource = source with { State = source.State with { Inventory = after, Quests = tasks } };
            var planned = PlanEventMemory(eventSource, account, character, new(QuestObjectiveEventKind.MonsterKilled,
                record.Incarnation, record.FinalActor.BiologyId));
            var result = planned.Result;
            tasks = planned.Quests ?? tasks; changed |= planned.Changed;
            var added = new List<GroundTreasure>(); var delivered = new List<InventoryItem>(); var original = after;
            var draw = deathDraw?.Invoke(record.Incarnation);
            var attemptedDrop = false;
            if (!result.Duplicate && !record.IsToolRemoval)
                foreach (var task in tasks.Progress.Values.Where(p => p.Status == QuestStatus.Active).ToArray())
                {
                    var definition = Definition(task.MissionId);
                    if (Check(task.MissionId).Count != 0) continue;
                    foreach (var goal in definition.Scripts[QuestPhase.Objective].Instructions
                        .Where(i => i.Name == "MonsterTreasureGot" && i.Arguments.Count == 4 && QuestNativeRules.U(i.Arguments[0]) == record.FinalActor.BiologyId)
                        .GroupBy(i => QuestNativeRules.U(i.Arguments[2])).Select(g => g.First()))
                    {
                        var item = QuestNativeRules.U(goal.Arguments[2]);
                        var registered = QuestNativeRules.RegisteredObjectives(definition).First(i => i.Name == "MonsterTreasureGot" && i.Arguments[2] == goal.Arguments[2]);
                        if (OwnedItems(after).GetValueOrDefault(item) >= QuestNativeRules.U(registered.Arguments[3])) continue;
                        attemptedDrop = true;
                        var roll = draw?.Invoke() ?? Random.Shared.Next(100);
                        if (roll is < 0 or >= 100) throw new InvalidDataException("Quest drop draw must be in [0,100).");
                        if (QuestNativeRules.U(goal.Arguments[1]) < roll) continue;
                        var prototype = prepareItem is null ? effects.CreateItemPrototype(item, character)
                            : prepareItem(record.Incarnation, item, () => effects.CreateItemPrototype(item, character));
                        try
                        {
                            after = InventoryDeliveryPlanner.Plan(after, resolve(item) ?? throw new InvalidDataException("Missing task reward definition."),
                                prototype.Quantity, prototype with { CharacterId = character }, resolve, source.AllocateItem).After;
                            delivered.Add(prototype);
                        }
                        catch (InventoryOperationException error) when (error.Error is InventoryError.StackFull or InventoryError.UnknownContainer)
                        { added.Add(GroundTreasureTransaction.Prepare(character, scene, record.FinalActor.Position, prototype, now, RuntimePolicy, source.AllocateGround())); }
                    }
                }
            if (attemptedDrop && !tasks.EventReceipts.ContainsKey(new(QuestObjectiveEventKind.MonsterKilled, record.Incarnation)))
            {
                var key = new QuestEventReceiptKey(QuestObjectiveEventKind.MonsterKilled, record.Incarnation);
                var receipts = tasks.EventReceipts.ToDictionary(); receipts.Add(key, record.FinalActor.BiologyId);
                tasks = tasks with { EventReceipts = receipts, ReceiptOrder = [.. tasks.ReceiptOrder, key] };
                changed = true;
            }
            if (after != original || added.Count != 0)
            {
                result = result with { BeforeInventory = original, Inventory = after, DeliveredItems = delivered, Ground = added };
                changed = true;
            }
            ground.AddRange(added); results.Add(result);
        }
        if (high != originalHigh)
        {
            var watermarks = tasks.DeathWatermarks.ToDictionary(); watermarks[watermarkKey] = high;
            tasks = tasks with { DeathWatermarks = watermarks }; changed = true;
        }
        var finalSource = source with { State = source.State with { Inventory = after, Quests = tasks } };
        var refresh = PlanRefreshMemory(finalSource, account, character);
        tasks = refresh.Quests ?? tasks; changed |= refresh.Changed;
        var client = ReadMemorySnapshot(source.State.Profile, after, tasks);
        if (results.Count != 0)
        {
            var index = results.FindLastIndex(r => r is not null);
            if (index >= 0) results[index] = results[index]! with
            { ClientSnapshot = client, Progress = results[index]!.Progress.Concat(refresh.Result.Changed).GroupBy(p => p.MissionId).Select(g => g.Last()).ToArray() };
        }
        return new(after, source.State.Profile, results) { Changed = changed, Quests = tasks, GroundAdded = ground };
    }
}
