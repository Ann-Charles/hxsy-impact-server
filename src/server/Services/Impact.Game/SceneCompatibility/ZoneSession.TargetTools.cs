using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task HandleTargetToolAsync(ItemUseRequest request, TargetToolDefinition definition,
        long now, IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null) throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition, "tool-quest-consumer-unavailable");
        ItemUseExecutionResult? committed;
        string? reason;
        bool accepted;
        if (progress.DatabasePath.Assets is { } assets)
        {
            accepted = sharedScene.TryCommitTargetToolMemory(sceneLease, request.TargetActorId, definition, (authority, commit) =>
            {
                var observedQuests = QuestObservedStore();
                return assets.Mutate(character.AccountId, character.Id, context =>
                    itemUse!.PlanMemoryUse(context, character.Id, Map(context.State.Inventory, request.Source), request.TemplateId, 1, now,
                        ItemUseRequestKind.Normal, target: authority, quests: observedQuests, account: character.AccountId),
                    commitMemory: commit);
            }, out committed, out reason);
        }
        else
            accepted = sharedScene.TryCommitTargetTool(sceneLease, request.TargetActorId, definition, authority =>
                itemUse!.Execute(character.AccountId, character.Id, Map(request.Source), request.TemplateId,
                    1, now, ItemUseRequestKind.Normal, authority, questServices.ReadStore), out committed, out reason);
        if (!accepted)
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, reason);
        var result = committed!.TargetTool!;
        snapshot = result.After;
        // Role and scene admission are complete. Transport never retries effects.
        Log($"target tool committed: item={request.TemplateId}, target=0x{request.TargetActorId:X8}, skill={definition.SkillId}, consumption={definition.Consumption}, quests={result.QuestCredit.Progress.Count}");
        await connection.SendAsync(SkillCastPackets.InstantStart(definition.SkillId), ct);
        await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, ct);
        // Reusable items have no inventory diff; still clear the current addressed use UI.
        if (definition.Consumption == ItemUseConsumption.ReusableCandidate)
        {
            var item = result.After.Items.Single(i => i.ContainerId == Map(request.Source).ContainerId && i.Slot == request.Source.Slot);
            await connection.SendAsync(ItemUsePackets.SlotState(request.Source, item, inventory.GetDefinition), ct);
        }
        var quests = await SendQuestChangesAsync(result.QuestCredit.Progress, result.QuestCredit.ClientSnapshot, connection, ct);
        if (quests is not null) await SendQuestSnapshotAsync(connection, ct, quests);
        foreach (var message in result.Messages) await connection.SendAsync(SceneScriptPackets.ScreenMessage(message.Text), ct);
        if (scene is null || !await scene.RefreshAsync(connection, ct))
            throw new InvalidDataException("Target tool scene lease expired after commit.");
    }
}
