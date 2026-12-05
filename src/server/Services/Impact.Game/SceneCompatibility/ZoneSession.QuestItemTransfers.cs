using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task<bool> TryOpenNpcQuestItemTransferAsync(SharedSceneActor actor, IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null) return false;
        var transfers = QuestObservedStore().GetItemTransfers(character.AccountId, character.Id, actor.BiologyId);
        if (transfers.Count == 0) return false;
        var dialogue = npcInteractionCatalog?.GetDialogue(actor.BiologyId);
        if (dialogue is null || transfers.Count + dialogue.Options.Count > 30)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(NpcInteractionPackets.InteractMessage), ct);
            Log($"quest item menu blocked: NPC={actor.BiologyId}, transfers={transfers.Count}, current greeting/menu capacity unavailable");
            return true;
        }
        var options = transfers.Select(t => new NpcDialogueOption(t.DialogueId, NpcDialogueActionKind.QuestItemTransfer, t.DialogueId)
            { QuestTransfer = t }).Concat(dialogue.Options).ToArray();
        var authority = sharedScene.CaptureNpcInteraction(sceneLease, actor.ActorId, actor.BiologyId, visible: true);
        if (authority is null) return false;
        npcInteraction.Open(actor.ActorId, dialogue with { Options = options }, authority);
        await connection.SendAsync(NpcInteractionPackets.Dialogue(actor.BiologyId, dialogue.GreetingDialogueId, options), ct);
        Log($"quest item menu opened: NPC={actor.BiologyId}, options={transfers.Count}");
        return true;
    }

    private async Task SelectNpcQuestItemTransferAsync(NpcDialogueContext context, NpcDialogueOption option,
        IGameConnection connection, CancellationToken ct)
    {
        try
        {
            if (questServices is null || scene is null || context.Authority is null || option.QuestTransfer is not { } transfer)
                throw new InvalidDataException("Task item menu backend/identity is missing.");
            var store = QuestObservedStore();
            var visible = await scene.IsVisibleAsync(context.ActorId, ct);
            var commit = sharedScene.CommitNpcInteraction(context.Authority, visible,
                () => store.ExecuteItemTransfer(character.AccountId, character.Id, context.Definition.BiologyId, transfer));
            snapshot = commit.Inventory!;
            await InventoryStatePublisher.PublishAsync(connection, commit.BeforeInventory!, snapshot, inventory.GetDefinition, ct);
            await SendQuestChangesAsync(commit.Progress, commit.ClientSnapshot, connection, ct);
            await RefreshQuestGoalsAsync(connection, ct);
            await connection.SendAsync(NpcInteractionPackets.Dialogue(context.Definition.BiologyId, option.NextDialogueId, []), ct);
            Log($"quest item transfer committed: mission={transfer.MissionId}, slot={transfer.Slot}, kind={transfer.Kind}, NPC={transfer.NpcId}, item={transfer.ItemId}, quantity={transfer.Quantity}");
        }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(NpcInteractionPackets.SelectMessage), ct);
            await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), ct);
            Log($"quest item transfer rejected: NPC={context.Definition.BiologyId}, reason={error.Message}");
        }
    }
}
