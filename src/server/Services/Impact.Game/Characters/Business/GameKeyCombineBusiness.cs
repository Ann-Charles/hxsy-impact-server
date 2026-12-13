using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameKeyCombineBusiness(LocalServer server)
{
    internal CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context, MapGameBusinessRequest source, ItemUseRequest request)
    {
        var facts = source.Facts; var cast = facts.CompletedItemCast;
        if (facts.CurrentHp == 0 || facts.InCombat || !facts.ItemsAllowed || request.TargetActorId != 0
            || request.Field56 != 0 || request.Field58 != 0 || request.Field60 != 0 || request.Parameter.Length != 0
            || cast is null && !facts.CharacterProgressAllowed)
            throw new InvalidDataException("key-combine-player-or-request-unavailable");
        var recipe = new ClientKeyCombineCatalog(server.BenefitResources, server.MapInventory.GetDefinition).Get(request.TemplateId);
        if (cast is not null && (source.Kind != MapGameBusinessSourceKind.ItemCastCompletion || cast.TemplateId != request.TemplateId
            || cast.Source != request.Source || !cast.OriginalPlaintext.AsSpan().SequenceEqual(source.Plaintext)
            || facts.CapturedUtcMs < cast.CompleteUtcMs || facts.Position != cast.Origin || facts.CurrentHp < cast.InitialHp
            || facts.PlayerReviveSequence != cast.StartedReviveSequence || facts.MovementStopSequence != cast.StartedMovementStopSequence))
            throw new InvalidDataException("key-combine-cast-interrupted");
        var result = KeyCombinePlanner.Plan(context, source.Binding.Owner.Key.CharacterId, request.Source, recipe, facts.CapturedUtcMs,
            server.MapInventory.GetDefinition, server.BenefitResources, cast is null, cast?.SourceInstanceId);
        if (cast is null)
        {
            var start = new MapGameItemCast(request.TemplateId, result.Instance, request.Source, source.Plaintext.ToArray(),
                recipe.CastTenths, facts.Position, facts.CurrentHp, facts.CapturedUtcMs, checked(facts.CapturedUtcMs + recipe.CastTenths * 100L))
                { StartOperationId = source.OperationId, StartedReviveSequence = facts.PlayerReviveSequence, StartedMovementStopSequence = facts.MovementStopSequence };
            return GameEquipmentItemBusiness.MapMutation(context, new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Changed = false },
                [ItemCastPackets.Start(source.Binding.Actor.ActorId, request.TemplateId, recipe.CastTenths, request.Source.Group, request.Source.Slot)],
                new() { StartItemCast = start, RequireOutOfCombat = true });
        }
        return GameEquipmentItemBusiness.MapMutation(context, new CharacterAssetMutation<bool>(result.Inventory, context.State.Profile, true),
            [.. InventoryStatePublisher.Prepare(context.State.Inventory, result.Inventory, server.MapInventory.GetDefinition),
                ItemCastPackets.End(source.Binding.Actor.ActorId, request.TemplateId)], new() { RequireOutOfCombat = true });
    }
}
