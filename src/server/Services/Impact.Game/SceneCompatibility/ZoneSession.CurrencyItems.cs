using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private async Task BeginCurrencyItemAsync(ItemUseRequest request, ItemBatchUseDefinition definition,
        IGameConnection connection, CancellationToken ct)
    {
        if (pendingSelfItem is not null || request.TargetActorId != 0 && request.TargetActorId != sceneLease.ActorId
            || !sharedScene.TrySnapshot(sceneLease, out var observation) || !observation.Player.IsAlive || !SelfItemAllowed())
            throw new ItemUseOperationException(ItemUseError.InvalidTarget, "currency-item-cast-context-unavailable");
        var source = Map(request.Source);
        var validation = inventory.DatabasePath.Assets is { } assets
            ? assets.Mutate(character.AccountId, character.Id, state => itemUse!.PlanMemoryUse(state, character.Id,
                source, request.TemplateId, 1, ServerNow(), ItemUseRequestKind.Normal,
                PlayerRuntimeHealth.FromActor(observation.Player), validateOnly: true)).Currency
                ?? throw new InvalidDataException("Currency preview did not produce a currency receipt.")
            : itemUse!.UseBatch(character.AccountId, character.Id, source, request.TemplateId, 1,
                ServerNow(), validateOnly: true, runtimeHealth: PlayerRuntimeHealth.FromActor(observation.Player),
                requestKind: ItemUseRequestKind.Normal);
        sharedScene.CancelPlayerOrdinaryAttack(sceneLease);
        pendingSelfItem = new(request, null, source, validation.SourceInstanceId,
            observation.Scene.Elapsed + TimeSpan.FromMilliseconds(definition.CastTenths * 100L),
            observation.Player.Position, observation.Player.CurrentHp) { Currency = definition };
        await connection.SendAsync(ItemCastPackets.Start(sceneLease.ActorId, request.TemplateId,
            definition.CastTenths, request.Source.Group, request.Source.Slot), ct);
        Log($"currency item cast started: item={request.TemplateId},instance={validation.SourceInstanceId},tenths={definition.CastTenths}");
    }

    private async Task CompleteCurrencyItemAsync(PendingSelfItem pending, IGameConnection connection, CancellationToken ct)
    {
        ItemBatchUseResult? receipt = null;
        string? rejection = null;
        var publish = true;
        QuestEventCommit? questCredit = null;
        try
        {
            // Recheck exact instance, live health, whole award list, balances and
            // shared cooldown at completion; the earlier preview consumes nothing.
            void RequireUnchanged(SharedSceneActor actor)
            {
                if (actor.Position != pending.Origin || actor.CurrentHp < pending.Hp || actor.CurrentHp == 0)
                    throw new ItemUseOperationException(ItemUseError.RequirementNotMet);
            }
            if (inventory.DatabasePath.Assets is { } assets)
            {
                if (!sharedScene.TryCommitPlayerMemoryAssets(sceneLease, (actor, commitScene) =>
                {
                    RequireUnchanged(actor);
                    var accepted = assets.Mutate(character.AccountId, character.Id, state => itemUse!.PlanMemoryUse(state,
                        character.Id, pending.Source, pending.Request.TemplateId, 1, ServerNow(),
                        ItemUseRequestKind.Normal, PlayerRuntimeHealth.FromActor(actor), expectedInstance: pending.Instance,
                        quests: questServices is null ? null : QuestObservedStore(), account: character.AccountId),
                        commitMemory: commitScene);
                    questCredit = accepted.QuestCredit;
                    return accepted.Currency
                        ?? throw new InvalidDataException("Currency completion did not produce a currency receipt.");
                }, out receipt)) throw new ItemUseOperationException(ItemUseError.InvalidTarget, "currency-item-lease-unavailable");
            }
            else
            {
                if (!sharedScene.TryCommitPlayerHealth(sceneLease, actor =>
                {
                    RequireUnchanged(actor);
                    var result = itemUse!.UseBatch(character.AccountId, character.Id, pending.Source,
                        pending.Request.TemplateId, 1, ServerNow(), expectedInstance: pending.Instance,
                        runtimeHealth: PlayerRuntimeHealth.FromActor(actor), requestKind: ItemUseRequestKind.Normal);
                    receipt = result;
                    return new ScenePersistedHealth<ItemBatchUseResult>(result, result.Profile.CurrentHp, result.Profile.MaxHp, result.Profile);
                }, out var committed)) throw new ItemUseOperationException(ItemUseError.InvalidTarget, "currency-item-lease-unavailable");
                if (committed.AppliedProfile is { } applied) receipt = committed.Result with { Profile = applied };
                publish = committed.ScenePublished;
            }
        }
        catch (ItemUseOperationException error) { rejection = error.Diagnostic ?? error.Error.ToString(); }
        catch (InventoryOperationException error) { rejection = error.Error.ToString(); }
        catch (CharacterAssetUnavailableException error) { rejection = error.Message; }
        catch (InvalidDataException error) { rejection = error.Message; }
        if (receipt is not null)
        {
            if (inventory.DatabasePath.Assets is not null)
                receipt = receipt with { Profile = AdoptMemoryItemRuntimeProfile(receipt.Profile) };
            snapshot = receipt.After; profile = receipt.Profile;
            if (!publish) return;
        }
        await connection.SendAsync(ItemCastPackets.End(sceneLease.ActorId, pending.Request.TemplateId), ct);
        if (receipt is not null)
        {
            await InventoryStatePublisher.PublishAsync(connection, receipt.Before, receipt.After, inventory.GetDefinition, ct);
            await CurrencyStatePublisher.PublishChangesAsync(connection,
                receipt.CurrencyBalances.ToDictionary(b => b.CurrencyKey, b => b.Before),
                receipt.CurrencyBalances.ToDictionary(b => b.CurrencyKey, b => b.After), ct);
            if (questCredit is not null)
                await SendQuestChangesAsync(questCredit.Progress, questCredit.ClientSnapshot, connection, ct);
            Log($"currency item committed: item={receipt.TemplateId},instance={pending.Instance},currencies={receipt.CurrencyBalances.Count}");
        }
        else Log($"currency item completion rejected: item={pending.Request.TemplateId},reason={rejection}; no consumption");
    }
}
