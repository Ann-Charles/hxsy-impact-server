using System.Collections.Frozen;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public readonly record struct QuestObjectiveKey(uint MissionId, int SourceSlot);
public readonly record struct QuestEventReceiptKey(QuestObjectiveEventKind Kind, Guid SourceId);
public readonly record struct QuestSceneEventKey(uint MissionId, QuestPhase Phase, int SourceSlot);
public sealed record QuestSceneAssetEvent(QuestSceneEventKey Key, uint StartNpc, uint EventId,
    uint DelaySeconds, long PersistedId = 0, bool Completed = false)
{
    public Guid SourceIdentity { get; init; }
}
public sealed record QuestSceneTransferAsset(Guid Identity, ushort MapId, uint AreaId, uint EntryEventId,
    long InstanceId, long PersistedId = 0, bool Completed = false)
{
    public CharacterLocation? Destination { get; init; }
    public bool Arrived { get; init; }
}
public sealed record QuestExperienceAudit(Guid Id, ulong Original, ulong Awarded, long PolicyRevision);
public sealed record QuestPersistentSceneBuff(ushort Level, ushort Stack, long ExpiresUtcMs, bool RestoreWithoutOnce);
public sealed record QuestItemSceneAsset(Guid Identity, uint ItemId, uint MapId, uint EventId, long PersistedId = 0, bool Completed = false);
public readonly record struct QuestDeathWatermarkKey(Impact.Server.Domain.SceneInstanceKey Scene, Impact.Server.Domain.ScenePlayerLease Lease);

// CharacterProfile already owns disabled branches, profession, revive point and
// granted skill sources. This state adds their task relations and outboxes,
// never a second profile or an independently persisted wallet/inventory.
public sealed record CharacterQuestAssetState
{
    public const int RetainedReceiptWindow = 512;
    public const int MaximumActiveSceneGraphs = 128;
    public const int MaximumQueuedSceneGraphs = 8192;
    public const int MaximumTerminalSceneGraphs = 8192;
    public const int MaximumPendingSceneSources = MaximumQueuedSceneGraphs + 4096;
    public const int MaximumSceneRetirementReceipts = 128;
    public static CharacterQuestAssetState Empty { get; } = new();
    public IReadOnlyDictionary<uint, QuestProgress> Progress { get; init; }
        = FrozenDictionary<uint, QuestProgress>.Empty;
    public IReadOnlyDictionary<QuestObjectiveKey, long> Objectives { get; init; }
        = FrozenDictionary<QuestObjectiveKey, long>.Empty;
    public IReadOnlyDictionary<QuestEventReceiptKey, uint> EventReceipts { get; init; }
        = FrozenDictionary<QuestEventReceiptKey, uint>.Empty;
    public IReadOnlyList<QuestEventReceiptKey> ReceiptOrder { get; init; } = [];
    public IReadOnlyDictionary<QuestSceneEventKey, QuestSceneAssetEvent> SceneEvents { get; init; }
        = FrozenDictionary<QuestSceneEventKey, QuestSceneAssetEvent>.Empty;
    // Exact old outbox incarnations survive abandon/reaccept in one async save
    // prefix, even when the dictionary already contains a fresh root at its key.
    public IReadOnlyList<QuestSceneAssetEvent> RetiredQuestSceneSources { get; init; } = [];
    public IReadOnlyList<QuestSceneTransferAsset> SceneTransfers { get; init; } = [];
    public IReadOnlyList<QuestItemSceneAsset> ItemSceneEvents { get; init; } = [];
    public IReadOnlyList<CharacterSceneEventAssetProgress> SceneEventProgress { get; init; } = [];
    public IReadOnlyList<CompletedSceneEventSource> CompletedSceneSources { get; init; } = [];
    public IReadOnlyList<CharacterSceneEventPending> PendingSceneEvents { get; init; } = [];
    public Impact.Map.Runtime.SceneClientTriggerPending? PendingClientTrigger { get; init; }
    public IReadOnlyList<CharacterSceneEventRetirementReceipt> SceneEventRetirements { get; init; } = [];
    public IReadOnlyDictionary<uint, QuestPersistentSceneBuff> SceneBuffs { get; init; } = FrozenDictionary<uint, QuestPersistentSceneBuff>.Empty;
    // Ephemeral authoritative scene sequence. Restart creates new actor
    // incarnations; old journal recovery keeps the durable receipt path.
    public IReadOnlyDictionary<QuestDeathWatermarkKey, long> DeathWatermarks { get; init; }
        = FrozenDictionary<QuestDeathWatermarkKey, long>.Empty;
    public IReadOnlyList<IReadOnlyList<ulong>> Hotbars { get; init; } = EmptyHotbars();
    public bool HasHotbars { get; init; }
    public IReadOnlyList<QuestExperienceAudit> PendingExperienceAudits { get; init; } = [];

    public CharacterQuestAssetState WithHotbar(HotbarSlotRequest request)
    {
        HotbarPackets.ValidateSlot(request.Bar, request.Slot);
        if (HasHotbars && Hotbars[request.Bar][request.Slot] == request.Value) return this;
        var bars = Hotbars.Select(b => b.ToArray()).ToArray();
        bars[request.Bar][request.Slot] = request.Value;
        return this with { HasHotbars = true, Hotbars = Array.AsReadOnly(bars.Select(b =>
            (IReadOnlyList<ulong>)Array.AsReadOnly(b)).ToArray()) };
    }

    public CharacterQuestAssetState Freeze()
    {
        var normalized = NormalizeScenePendingSources();
        if (!ReferenceEquals(normalized, this)) return normalized.Freeze();
        var runtimeSources = SceneEventProgress.Where(p => p.Origin.Kind == Impact.Map.Runtime.MapSceneEventOriginKind.Runtime)
            .Select(p => p.Origin.OriginIdentity).ToHashSet();
        var activeRuntimeSources = SceneEventProgress.Count(p => p.Origin.Kind == Impact.Map.Runtime.MapSceneEventOriginKind.Runtime && !p.Progress.Completed);
        if (CompletedSceneSources.Count > MaximumTerminalSceneGraphs || CompletedSceneSources.Any(p => p.MapId == 0 || p.RootEventId == 0 || p.Steps <= 0)
            || Progress.Any(p => p.Key != p.Value.MissionId || p.Key == 0 || !Enum.IsDefined(p.Value.Status) || p.Value.Revision < 1)
            || Objectives.Any(p => p.Key.MissionId == 0 || p.Key.SourceSlot < 0 || p.Value < 0 || !Progress.ContainsKey(p.Key.MissionId))
            || EventReceipts.Any(p => !Enum.IsDefined(p.Key.Kind) || p.Key.SourceId == Guid.Empty || p.Value == 0)
            || SceneEvents.Any(p => p.Key != p.Value.Key || p.Key.MissionId == 0 || !Enum.IsDefined(p.Key.Phase)
                || p.Key.SourceSlot < 0 || p.Value.EventId == 0 || p.Value.DelaySeconds > 3600 || p.Value.PersistedId < 0)
            || RetiredQuestSceneSources.Count > RetainedReceiptWindow
            || RetiredQuestSceneSources.Select(value => value.SourceIdentity).Distinct().Count() != RetiredQuestSceneSources.Count
            || RetiredQuestSceneSources.Any(value => !value.Completed || value.SourceIdentity == Guid.Empty
                || value.Key.MissionId == 0 || !Enum.IsDefined(value.Key.Phase) || value.Key.SourceSlot < 0
                || value.EventId == 0 || value.DelaySeconds > 3600 || value.PersistedId < 0)
            || SceneTransfers.Any(p => p.Identity == Guid.Empty || p.MapId == 0
                || p.AreaId == 0 && p.EntryEventId != 0 || p.InstanceId < 0 || p.PersistedId < 0
                || p.Destination is { } destination && (destination.MapClientId != p.MapId
                    || destination.InstanceId != p.InstanceId))
            || SceneTransfers.Count(p => !p.Completed) > 1
            || ItemSceneEvents.Any(p => p.Identity == Guid.Empty || p.MapId == 0 || p.EventId == 0 || p.PersistedId < 0)
            || SceneEventProgress.Count(p => !p.Progress.Completed && (p.Progress.StepSequence != 0 || p.Progress.Cursor is not null)) > MaximumActiveSceneGraphs
            || SceneEventProgress.Count(p => !p.Progress.Completed && p.Progress.StepSequence == 0 && p.Progress.Cursor is null) > MaximumQueuedSceneGraphs
            || SceneEventProgress.Count(p => p.Progress.Completed) > MaximumTerminalSceneGraphs
            || SceneEventProgress.Select(p => p.Origin.RunId).Distinct().Count() != SceneEventProgress.Count
            || SceneEventProgress.Select(p => CharacterSceneEventAssetProgress.OriginKey(p.Origin)).Distinct().Count() != SceneEventProgress.Count
            || PendingSceneEvents.Count > MaximumPendingSceneSources
            || PendingSceneEvents.Count + activeRuntimeSources > MaximumPendingSceneSources
            || PendingSceneEvents.Select(p => p.SourceId).Distinct().Count() != PendingSceneEvents.Count
            || PendingSceneEvents.Any(p => runtimeSources.Contains(p.SourceId))
            || SceneEventRetirements.Count > MaximumSceneRetirementReceipts
            || SceneEventRetirements.Select(p => p.RetirementId).Distinct().Count() != SceneEventRetirements.Count
            || SceneBuffs.Any(p => p.Key == 0 || p.Value.Stack == 0 || p.Value.ExpiresUtcMs < 0)
            || DeathWatermarks.Any(p => p.Value < 0)
            || Hotbars.Count != HotbarPackets.BarCount || Hotbars.Any(b => b.Count != HotbarPackets.SlotsPerBar)
            || PendingExperienceAudits.Any(a => a.Id == Guid.Empty))
            throw new InvalidDataException("Invalid character task proposal.");
        foreach (var transfer in SceneTransfers)
            transfer.Destination?.Validate();
        foreach (var pending in PendingSceneEvents) pending.Validate();
        PendingClientTrigger?.Validate();
        foreach (var retired in SceneEventRetirements) retired.Validate();
        var order = ReceiptOrder.Where(EventReceipts.ContainsKey).Distinct().ToArray();
        if (order.Length != EventReceipts.Count) order = [.. order, .. EventReceipts.Keys.Except(order)];
        return this with
        {
            Progress = Progress.ToFrozenDictionary(), Objectives = Objectives.ToFrozenDictionary(),
            EventReceipts = EventReceipts.ToFrozenDictionary(), ReceiptOrder = Array.AsReadOnly(order),
            SceneEvents = SceneEvents.ToFrozenDictionary(), SceneTransfers = Array.AsReadOnly(SceneTransfers.ToArray()),
            RetiredQuestSceneSources = Array.AsReadOnly(RetiredQuestSceneSources.ToArray()),
            ItemSceneEvents = Array.AsReadOnly(ItemSceneEvents.ToArray()), SceneBuffs = SceneBuffs.ToFrozenDictionary(),
            SceneEventProgress = Array.AsReadOnly(SceneEventProgress.Select(p => p.Freeze()).ToArray()),
            CompletedSceneSources = Array.AsReadOnly(CompletedSceneSources.Distinct().ToArray()),
            PendingSceneEvents = Array.AsReadOnly(PendingSceneEvents.ToArray()),
            SceneEventRetirements = Array.AsReadOnly(SceneEventRetirements.ToArray()),
            DeathWatermarks = DeathWatermarks.ToFrozenDictionary(),
            Hotbars = Array.AsReadOnly(Hotbars.Select(b => (IReadOnlyList<ulong>)Array.AsReadOnly(b.ToArray())).ToArray()),
            PendingExperienceAudits = Array.AsReadOnly(PendingExperienceAudits.ToArray())
        };
    }

    // Success advances only saved bookkeeping. A later task/goal/hotbar change
    // remains authoritative; never replace the current state with an old batch.
    public CharacterQuestAssetState AcknowledgeSaved(CharacterQuestAssetState saved)
    {
        var audited = saved.PendingExperienceAudits.Select(a => a.Id).ToHashSet();
        var terminalGraphs = saved.SceneEventProgress.Where(p => p.Progress.Completed)
            .ToDictionary(p => p.Origin.RunId, p => p.Progress.StepSequence);
        var retirementReceipts = saved.SceneEventRetirements.ToDictionary(p => p.RetirementId);
        var receipts = EventReceipts.ToDictionary();
        var order = ReceiptOrder.ToList();
        while (order.Count > RetainedReceiptWindow && saved.EventReceipts.ContainsKey(order[0]))
        { receipts.Remove(order[0]); order.RemoveAt(0); }
        return this with
        {
            EventReceipts = receipts.ToFrozenDictionary(), ReceiptOrder = Array.AsReadOnly(order.ToArray()),
            PendingExperienceAudits = Array.AsReadOnly(PendingExperienceAudits.Where(a => !audited.Contains(a.Id)).ToArray()),
            SceneEvents = SceneEvents.Where(p => !(p.Value.Completed
                && saved.SceneEvents.TryGetValue(p.Key, out var prior) && prior == p.Value)).ToFrozenDictionary(),
            RetiredQuestSceneSources = Array.AsReadOnly(RetiredQuestSceneSources
                .Where(value => !saved.RetiredQuestSceneSources.Contains(value)).ToArray()),
            SceneTransfers = Array.AsReadOnly(SceneTransfers.Where(t => !(t.Completed && saved.SceneTransfers.Contains(t))).ToArray()),
            ItemSceneEvents = Array.AsReadOnly(ItemSceneEvents.Where(t => !(t.Completed && saved.ItemSceneEvents.Contains(t))).ToArray()),
            SceneEventProgress = Array.AsReadOnly(SceneEventProgress.Where(p => !(p.Progress.Completed
                && terminalGraphs.TryGetValue(p.Origin.RunId, out var sequence) && sequence == p.Progress.StepSequence)).ToArray()),
            SceneEventRetirements = Array.AsReadOnly(SceneEventRetirements.Where(p =>
                !retirementReceipts.TryGetValue(p.RetirementId, out var prior) || prior != p).ToArray())
        };
    }

    // Reconcile a fixed mutation planned from `before` when `current` (at the
    // same LocalSequence) has since acknowledged one or more Archive batches.
    // Only terminal bookkeeping present in `before` and already cleared from
    // `current` is dropped, so newly produced mutations are preserved intact.
    public CharacterQuestAssetState ReconcileAcknowledged(CharacterQuestAssetState before, CharacterQuestAssetState current)
    {
        if (ReferenceEquals(before, current)) return this;
        var currentAudits = current.PendingExperienceAudits.Select(a => a.Id).ToHashSet();
        var acknowledgedAudits = before.PendingExperienceAudits.Select(a => a.Id)
            .Where(id => !currentAudits.Contains(id)).ToHashSet();
        var currentTerminalGraphs = current.SceneEventProgress.Where(p => p.Progress.Completed)
            .ToDictionary(p => p.Origin.RunId, p => p.Progress.StepSequence);
        var acknowledgedTerminalGraphs = before.SceneEventProgress.Where(p => p.Progress.Completed
            && (!currentTerminalGraphs.TryGetValue(p.Origin.RunId, out var seq) || seq != p.Progress.StepSequence))
            .ToDictionary(p => p.Origin.RunId, p => p.Progress.StepSequence);
        var currentRetirements = current.SceneEventRetirements.ToDictionary(p => p.RetirementId);
        var acknowledgedRetirements = before.SceneEventRetirements
            .Where(p => !currentRetirements.TryGetValue(p.RetirementId, out var live) || live != p)
            .ToDictionary(p => p.RetirementId);
        var acknowledgedSceneEvents = before.SceneEvents
            .Where(p => p.Value.Completed && (!current.SceneEvents.TryGetValue(p.Key, out var live) || live != p.Value))
            .ToDictionary(p => p.Key, p => p.Value);
        var currentRetiredQuestSources = current.RetiredQuestSceneSources.ToHashSet();
        var acknowledgedRetiredQuestSources = before.RetiredQuestSceneSources
            .Where(v => !currentRetiredQuestSources.Contains(v)).ToHashSet();
        var currentTransfers = current.SceneTransfers.ToHashSet();
        var acknowledgedTransfers = before.SceneTransfers
            .Where(t => t.Completed && !currentTransfers.Contains(t)).ToHashSet();
        var currentItemEvents = current.ItemSceneEvents.ToHashSet();
        var acknowledgedItemEvents = before.ItemSceneEvents
            .Where(t => t.Completed && !currentItemEvents.Contains(t)).ToHashSet();
        var acknowledgedReceipts = before.EventReceipts.Keys
            .Where(k => !current.EventReceipts.ContainsKey(k)).ToHashSet();
        var receipts = EventReceipts;
        var order = ReceiptOrder;
        if (acknowledgedReceipts.Count != 0)
        {
            receipts = EventReceipts.Where(p => !acknowledgedReceipts.Contains(p.Key)).ToFrozenDictionary();
            order = Array.AsReadOnly(ReceiptOrder.Where(k => !acknowledgedReceipts.Contains(k)).ToArray());
        }
        return this with
        {
            EventReceipts = receipts,
            ReceiptOrder = order,
            PendingExperienceAudits = acknowledgedAudits.Count == 0 ? PendingExperienceAudits
                : Array.AsReadOnly(PendingExperienceAudits.Where(a => !acknowledgedAudits.Contains(a.Id)).ToArray()),
            SceneEvents = acknowledgedSceneEvents.Count == 0 ? SceneEvents
                : SceneEvents.Where(p => !(p.Value.Completed
                    && acknowledgedSceneEvents.TryGetValue(p.Key, out var ack) && ack == p.Value)).ToFrozenDictionary(),
            RetiredQuestSceneSources = acknowledgedRetiredQuestSources.Count == 0 ? RetiredQuestSceneSources
                : Array.AsReadOnly(RetiredQuestSceneSources.Where(v => !acknowledgedRetiredQuestSources.Contains(v)).ToArray()),
            SceneTransfers = acknowledgedTransfers.Count == 0 ? SceneTransfers
                : Array.AsReadOnly(SceneTransfers.Where(t => !(t.Completed && acknowledgedTransfers.Contains(t))).ToArray()),
            ItemSceneEvents = acknowledgedItemEvents.Count == 0 ? ItemSceneEvents
                : Array.AsReadOnly(ItemSceneEvents.Where(t => !(t.Completed && acknowledgedItemEvents.Contains(t))).ToArray()),
            SceneEventProgress = acknowledgedTerminalGraphs.Count == 0 ? SceneEventProgress
                : Array.AsReadOnly(SceneEventProgress.Where(p => !(p.Progress.Completed
                    && acknowledgedTerminalGraphs.TryGetValue(p.Origin.RunId, out var seq) && seq == p.Progress.StepSequence)).ToArray()),
            SceneEventRetirements = acknowledgedRetirements.Count == 0 ? SceneEventRetirements
                : Array.AsReadOnly(SceneEventRetirements.Where(p =>
                    !acknowledgedRetirements.TryGetValue(p.RetirementId, out var ack) || ack != p).ToArray())
        };
    }

    public CharacterQuestAssetState WithoutPendingAudits()
    {
        var order = ReceiptOrder.TakeLast(RetainedReceiptWindow).ToArray();
        return this with
        {
            PendingExperienceAudits = [], ReceiptOrder = Array.AsReadOnly(order),
            EventReceipts = order.ToFrozenDictionary(k => k, k => EventReceipts[k]),
            SceneEvents = SceneEvents.Where(p => !p.Value.Completed).ToFrozenDictionary(),
            SceneTransfers = Array.AsReadOnly(SceneTransfers.Where(t => !t.Completed).ToArray()),
            ItemSceneEvents = Array.AsReadOnly(ItemSceneEvents.Where(t => !t.Completed).ToArray()),
            SceneEventProgress = Array.AsReadOnly(SceneEventProgress.Where(p => !p.Progress.Completed).ToArray()),
            SceneEventRetirements = [], RetiredQuestSceneSources = []
        };
    }
    public long RetainedRecords => checked(Progress.Count + Objectives.Count + EventReceipts.Count * 2L
        + SceneEvents.Count + RetiredQuestSceneSources.Count + SceneTransfers.Count + ItemSceneEvents.Count + SceneBuffs.Count + DeathWatermarks.Count
        + SceneEventProgress.Sum(p => 1L + p.Progress.Pending.Count) + CompletedSceneSources.Count
        + (PendingSceneEvents.Count + 63L) / 64 + SceneEventRetirements.Count + (PendingClientTrigger is null ? 0 : 1)
        + HotbarPackets.BarCount * HotbarPackets.SlotsPerBar + PendingExperienceAudits.Count);
    // Conservative accounting, not a CLR heap measurement.
    public long EstimatedRetainedBytes => checked(Progress.Count * 160L + Objectives.Count * 128L
        + EventReceipts.Count * 224L + (SceneEvents.Count + RetiredQuestSceneSources.Count) * 256L + SceneTransfers.Count * 256L + ItemSceneEvents.Count * 224L + SceneBuffs.Count * 160L + DeathWatermarks.Count * 128L
        + SceneEventProgress.Sum(p => 512L + p.Progress.Pending.Count * 96L) + CompletedSceneSources.Count * 32L
        + PendingSceneEvents.Count * 48L + (PendingSceneEvents.Count == 0 ? 0 : 64L) + SceneEventRetirements.Count * 768L
        + (PendingClientTrigger is null ? 0 : 1536L)
        + HotbarPackets.BarCount * HotbarPackets.SlotsPerBar * 32L + PendingExperienceAudits.Count * 192L + 512);

    public CharacterQuestAssetState NormalizeScenePendingSources()
    {
        var staged = SceneEventProgress.Where(p => p.Origin.Kind == Impact.Map.Runtime.MapSceneEventOriginKind.Runtime
            && p.Origin.NativeGatewaySelection is null && !p.Progress.Completed && p.Progress.StepSequence == 0 && p.Progress.Cursor is null
            && p.Progress.QueueSequence == 1 && p.Progress.Pending.Count == 1
            && p.Progress.Pending[0].EventId == p.Origin.RootEventId && p.Progress.Pending[0].Sequence == 1).ToArray();
        if (staged.Length == 0) return this;
        var pending = PendingSceneEvents.ToDictionary(p => p.SourceId);
        foreach (var source in staged)
        {
            var compact = new CharacterSceneEventPending(source.Origin.OriginIdentity, source.Origin.MapId,
                source.Origin.RootEventId, 0, source.Progress.Pending[0].DueUtcMs);
            if (pending.TryGetValue(compact.SourceId, out var prior))
            {
                if (prior.MapId != compact.MapId || prior.EventId != compact.EventId || prior.DueUtcMs != compact.DueUtcMs)
                    throw new InvalidDataException("Legacy scene source differs from its compact fixed queue.");
            }
            else pending[compact.SourceId] = compact;
        }
        var removed = staged.Select(p => p.Origin.RunId).ToHashSet();
        return this with { SceneEventProgress = SceneEventProgress.Where(p => !removed.Contains(p.Origin.RunId)).ToArray(),
            PendingSceneEvents = pending.Values.OrderBy(p => p.DueUtcMs).ThenBy(p => p.SourceSequence).ThenBy(p => p.SourceId).ToArray() };
    }

    private static IReadOnlyList<IReadOnlyList<ulong>> EmptyHotbars() => Array.AsReadOnly(
        Enumerable.Range(0, HotbarPackets.BarCount).Select(_ => (IReadOnlyList<ulong>)Array.AsReadOnly(
            Enumerable.Repeat(HotbarPackets.EmptySlot, HotbarPackets.SlotsPerBar).ToArray())).ToArray());
}
