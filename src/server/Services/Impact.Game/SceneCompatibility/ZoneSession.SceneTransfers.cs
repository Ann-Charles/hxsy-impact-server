using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly TaskCompletionSource automaticTransferSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task AutomaticTransferRequested => automaticTransferSignal.Task;
    private SceneTransferStore Transfers => new(inventory.DatabasePath);

    private void PrepareSceneTransfer(uint map, uint area, bool missionAdmission = false)
    {
        if (locationStore is null || sceneRegistry is null || questServices?.SceneEvents is null)
            throw new InvalidDataException("Scene transfer requires catalog-backed scene admission and location persistence.");
        if (SceneTransferStore.Validate(questServices.SceneEvents, map, area) is { } reason)
            throw new InvalidDataException(reason);
        var world = sceneRegistry.Get(checked((ushort)map), missionAdmission ? character.Id : 0);
        if (missionAdmission)
        {
            var destination = questServices.SceneEvents.Transports.Get(map, area).Destination
                ?? throw new InvalidDataException("Mission entry landing is unqualified.");
            questServices.SceneEvents.QualifyMissionEntry(map, destination.Position, world.Definition.World.ReadGeneratorStates());
        }
    }

    private void ProtectCommittedTransfer()
    {
        if (locationStore is null || Transfers.Pending(character.AccountId, character.Id) is not { } receipt
            || receipt.MapId == locationMapId && receipt.InstanceId == sharedScene.Key.InstanceId) return;
        // This runs immediately after durable acceptance, before any packet send.
        // Old movement/disposal cannot put the old scene back over the checkpoint.
        preserveUnavailableLocation = true;
        pendingMapClientId = receipt.MapId;
        AutomaticMapTransition = true;
        pendingMenuExitAt = null;
        sessionExitRequested = true;
        closing = true;
        automaticTransferSignal.TrySetResult();
        Log($"scene transfer committed: receipt={receipt.Id},map={receipt.MapId},area={receipt.AreaId},automatic=true");
    }

    private void QueueSceneArrival(TimeSpan now)
    {
        if (locationStore is null || Transfers.Pending(character.AccountId, character.Id) is not { } receipt
            || receipt.MapId != locationMapId || receipt.InstanceId != sharedScene.Key.InstanceId) return;
        if (receipt.EntryEventId == 0) { Transfers.Complete(character.AccountId, character.Id, receipt); return; }
        var id = new QuestSceneRunIdentity(3, receipt.MemoryIdentity == Guid.Empty ? receipt.Id : 0, null, receipt.MemoryIdentity);
        if (questSceneRuns.ContainsKey(id) || questSceneFaults.Contains(id)) return;
        var lookup = questServices!.SceneEvents!.GetForMap(receipt.MapId, receipt.EntryEventId);
        var graph = lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic);
        PrepareQuestSceneGraph(graph);
        var schedule = new SceneEventSchedule(graph.Events); schedule.Enqueue(receipt.EntryEventId, 0, now);
        questSceneRuns.Add(id, new(graph, schedule, () => Transfers.Complete(character.AccountId, character.Id, receipt)));
        Log($"scene arrival queued: receipt={receipt.Id},map={receipt.MapId},area={receipt.AreaId},event={receipt.EntryEventId}");
    }
}
