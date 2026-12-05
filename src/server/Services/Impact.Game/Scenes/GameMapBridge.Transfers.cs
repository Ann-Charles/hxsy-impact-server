using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Hosting;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    // Both source retirement and destination admission consume the original
    // asset outbox. Neither presentation nor a new transport request may make
    // a second transfer root or infer that the first arrival has completed.
    private static (CharacterLocation Location, QuestSceneTransferAsset? Transfer)
        ResolveRetirementDestination(CharacterAssetSnapshot state, CharacterLocation capturedLocation)
    {
        capturedLocation.Validate();
        var transfer = state.Quests.SceneTransfers.SingleOrDefault(value => !value.Completed);
        if (transfer is null || transfer.Arrived) return (capturedLocation, null);
        var destination = transfer.Destination
            ?? throw new InvalidDataException("Accepted transfer has no original fixed destination; source retirement remains unresolved.");
        ValidateTransferDestination(transfer, destination);
        return (destination, transfer);
    }

    private CharacterAssetMutation<MapAssetView> PlanMapAdmission(CharacterAssetMutationContext source,
        MapActorSeed seed, CharacterLocation entryLocation)
    {
        entryLocation.Validate();
        if (source.State.Profile.AttributeBuildPlan is not { Sources.Count: > 0 })
            throw new InvalidDataException("Admission cannot replace a qualified actor seed with an unqualified Game asset profile.");
        var quests = source.State.Quests;
        var transfer = quests.SceneTransfers.SingleOrDefault(value => !value.Completed);
        if (transfer is not null)
        {
            if (seed.PendingTransfer is null || seed.PendingTransfer.Identity != transfer.Identity
                || seed.PendingTransfer.MapId != transfer.MapId || seed.PendingTransfer.AreaId != transfer.AreaId
                || seed.PendingTransfer.EntryEventId != transfer.EntryEventId
                || seed.PendingTransfer.InstanceId != transfer.InstanceId
                || transfer.MapId != seed.MapClientId || transfer.InstanceId != seed.SceneInstanceId)
                throw new InvalidDataException("Destination admission changed the original pending transfer root or scene.");
            var fixedDestination = seed.PendingTransfer.Destination
                ?? throw new InvalidDataException("Destination seed has no fixed arrival checkpoint.");
            ValidateTransferDestination(seed.PendingTransfer, fixedDestination);
            if (fixedDestination.MapClientId != entryLocation.MapClientId
                || fixedDestination.SceneKey != entryLocation.SceneKey || fixedDestination.InstanceId != entryLocation.InstanceId
                || fixedDestination.Position != entryLocation.Position)
                throw new InvalidDataException("New Map admission does not match the accepted transfer landing point.");
            // An entry event is an outbox until Map's actual event scheduler
            // finishes its root. Zero-event arrivals complete atomically with
            // the real destination admission and participant confirmation.
            quests = quests with { SceneTransfers = quests.SceneTransfers.Select(value => value.Identity != transfer.Identity
                ? value : value with { Destination = fixedDestination, Arrived = true, Completed = value.EntryEventId == 0 }).ToArray() };
        }
        else if (seed.PendingTransfer is not null)
            throw new InvalidDataException("Destination seed invented an arrival without an asset outbox root.");
        var registrations = new GameSceneEventBusiness(server).PrepareRegistrations(quests, seed.MapClientId, seed.CapturedUtcMs);
        if (Hash(registrations.Registrations) != Hash(seed.SceneEvents))
            throw new InvalidDataException("Actual destination admission changed the fixed seed scene event registrations.");
        if (registrations.Quests.PendingClientTrigger != seed.PendingClientTrigger)
            throw new InvalidDataException("Actual destination admission changed its original pending native movie source.");
        quests = registrations.Quests;
        return new(source.State.Inventory, source.State.Profile,
            View(source.State with { LocalSequence = source.State.LocalSequence + 1, Quests = quests }) with
                { RegisteredSkills = seed.RegisteredSkills,
                    SceneChange = new() { Capabilities = new() { SceneEvents = registrations.Registrations } } })
            { Location = entryLocation, Quests = quests, Changed = true };
    }

    private static void ValidateTransferDestination(QuestSceneTransferAsset transfer, CharacterLocation location)
    {
        location.Validate();
        if (transfer.Identity == Guid.Empty || transfer.Completed || transfer.MapId != location.MapClientId
            || transfer.InstanceId != location.InstanceId || transfer.AreaId == 0 && transfer.EntryEventId != 0)
            throw new InvalidDataException("Transfer root does not own its original valid destination checkpoint.");
    }
}
