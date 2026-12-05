using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    // Classify stateful menus while owning the input gate. Pure menu reads keep
    // it through their one-use consumption. Strict choices release it before
    // storage waiting and retain the handler's target/menu revalidation.
    private async Task<bool> EnterRequestOperationAsync(ushort message, PacketReader reader,
        bool memoryOperation, CancellationToken ct)
    {
        await operationGate.WaitAsync(ct);
        try
        {
            if (memoryOperation || !RequiresRequestAssetBarrier(message, reader)) return false;
        }
        catch
        {
            operationGate.Release();
            throw;
        }
        operationGate.Release();
        await EnterAssetOperationAsync(ct);
        return true;
    }

    private bool RequiresRequestAssetBarrier(ushort message, PacketReader reader)
    {
        if (UsesMemoryAssetRequest(message)) return false;
        if (ZoneInitializationPackets.RequestSequence.Contains(message)
            || EidolonRequests.IsMessage(message) || SessionExitRequests.IsLifecycleMessage(message)
            || message is 43672 or 15433 or CombatRequests.StopKeepingMessage) return false;
        if (message == NpcInteractionPackets.InteractMessage)
        {
            var actorId = NpcInteractionPackets.ReadActor(reader.Fork());
            if (actorId == 0 || questServices is null) return false;
            if (!sharedScene.TrySnapshot(sceneLease, out var observation)
                || NpcInteractionState.ValidateTarget(observation, actorId, visible: true) is not { } target)
                return false;
            // This legacy task path records an objective receipt even when no
            // active goal changes. Keep its transaction barrier until it moves
            // to the common memory proposal; ordinary NPCs do not need it.
            return questServices.AtNpc(target.BiologyId).Count != 0;
        }
        if (message == NpcInteractionPackets.SelectMessage)
        {
            var index = NpcInteractionPackets.ReadSelection(reader.Fork());
            var menu = npcInteraction.Current;
            return menu is not null && index < menu.Definition.Options.Count
                && menu.Definition.Options[index].Kind == NpcDialogueActionKind.QuestItemTransfer;
        }
        if (message == GmChatPackets.RequestMessage)
        {
            var probe = reader.Fork();
            var text = probe.String(); probe.End();
            var words = text.Trim().TrimStart('/').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // Unmapped ordinary chat only sends the existing help response.
            // Recognized administrative mutations retain their strict path.
            if (words.Length == 0 || !words[0].Equals("gm", StringComparison.OrdinalIgnoreCase)) return false;
        }
        // Remaining consumers include point and profession changes, currency
        // exchanges and administrative changes.
        // Their unmigrated SQL still requires its own commit waterline.
        return true;
    }

    private bool UsesMemoryAssetRequest(ushort message)
    {
        if (progress.DatabasePath.Assets is null) return false;
        if (IsMemoryItemUseRequest(message)) return true;
        if (message == CharacterAppearancePackets.Request) return characterAppearance is not null;
        if (message is InventoryRequests.MoveMessage or InventoryRequests.SplitMessage
            or InventoryRequests.DiscardMessage or InventoryRequests.OrganizeMessage) return true;
        if (message == StrengtheningPackets.RequestMessage) return strengthening is not null;
        if (message == HotbarPackets.UpdateMessage) return hotbarStore is not null;
        return questServices is not null && message is QuestPackets.OperationMessage
            or NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage;
    }

    // Read responses use the owner's current immutable assets without moving
    // the publication baseline. Replacing snapshot here would hide a pending
    // reward's slot delta and item-gained notification from its real publisher.
    private (CharacterInitialProfile Profile, InventorySnapshot Inventory) ReadRequestAssetView()
    {
        var runtime = profile;
        if (progress.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out var memory) != true)
            return (runtime, snapshot);
        var current = memory!.Profile with
        {
            CurrentHp = runtime.CurrentHp,
            MaxHp = runtime.MaxHp,
            Level = runtime.Level,
            ActorFlags = runtime.ActorFlags,
            SurvivalGhostMode = runtime.SurvivalGhostMode
        };
        if (sharedScene.TryReadGmPlayer(sceneLease, out var actor))
            current = current with { CurrentHp = actor!.CurrentHp, MaxHp = actor.MaxHp, Level = actor.Level };
        return (current, memory.Inventory);
    }
}
