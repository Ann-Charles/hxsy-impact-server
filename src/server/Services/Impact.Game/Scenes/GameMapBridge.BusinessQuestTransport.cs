using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private static void RequireQuestTransport(CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        if(source.Facts.CurrentHp==0)throw new InvalidDataException("角色死亡时无法传送，请先复活。");
        if(source.Facts.InCombat)throw new InvalidDataException("战斗中无法任务传送，请脱离战斗后重试。");
        if(!source.Facts.CharacterProgressAllowed)throw new InvalidDataException("当前正在施放技能或进行动作，请结束后再传送。");
        if(context.State.Quests.SceneTransfers.Any(value=>!value.Completed))throw new InvalidDataException("正在处理上一次传送，请到达后再试。");
        if(source.Facts.CapturedUtcMs<=0)throw new InvalidDataException("当前传送状态未完成同步，请稍后再试。");
    }

    private CharacterAssetMutation<MapAssetView> PlanQuestNpcTransport(CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var request = QuestTransportPackets.Read(Body(source));
        var services = server.MapQuestServices ?? throw new InvalidDataException("Canonical task transport resources are unavailable.");
        RequireQuestTransport(context, source);
        var map = server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey);
        QuestTransportPoint target;
        if (request.Context1 == 2)
        {
            target = services.Catalog.NpcTransport.ResolveMapTarget(request);
            var node = server.MapNpcInteractions?.Transport.Get(target.Map)
                ?? throw new InvalidDataException("地图传送目的地未开放。");
            if (context.State.Profile.Level < node.MinLevel) throw new InvalidDataException($"地图传送需要达到 {node.MinLevel} 级。");
        }
        else
        {
            var definition = services.Catalog.Get(request.MissionId)
                ?? throw new InvalidDataException("The requested task is not present in current resources.");
            Console.WriteLine($"Game task transport request: character={source.Binding.Owner.Key.CharacterId}; mission={request.MissionId}; kind={request.TargetKind}; target={request.TargetId}; status={context.State.Quests.Progress.GetValueOrDefault(request.MissionId)?.Status}; finishNpc={definition.FinishNpcId}.");
            target = services.Catalog.NpcTransport.QualifyTarget(definition,
                context.State.Quests.Progress.GetValueOrDefault(request.MissionId), request, map, source.Facts.Position);
        }
        var inventory = QuestTransportCostPlanner.Plan(context.State.Inventory, source.Binding.Owner.Key.CharacterId,
            context.State.Profile.Level, source.Facts.Enchants, new ClientQuestTransportPolicy(server.BenefitResources),
            server.MapInventory.GetDefinition, source.Facts.CapturedUtcMs);
        CharacterAssetMutation<MapAssetView> planned;
        if (target.Map == map) planned = PlanQuestPosition(context, source, map, target.Position);
        else
        {
            if (source.Facts.Transfer is not { } intent || source.Facts.TransferDestination is not { } destination
                || intent.Identity != source.OperationId || destination.MapId != target.Map || destination.Position != target.Position)
                throw new InvalidDataException("Task transport has no original Map-qualified destination.");
            var transfer = SceneTransferStore.PlanFixedMemory(context.State.Quests, source.OperationId,
                destination, intent.InstanceId, source.Facts.CapturedUtcMs);
            planned = NoBusinessChange(context, []) with { Changed = true, Quests = transfer.Quests, Location = transfer.Location,
                Result = View(context.State) with { SceneChange = new() { Transfer = intent, RequireOutOfCombat = true } } };
        }
        var frames = InventoryStatePublisher.Prepare(context.State.Inventory, inventory, server.MapInventory.GetDefinition)
            .Concat(planned.Result.BusinessFrames).ToArray();
        return GameEquipmentItemBusiness.MapMutation(context, planned with { Inventory = inventory }, frames, planned.Result.SceneChange);
    }

    private CharacterAssetMutation<MapAssetView> PlanWorldTransport(CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var request = TransportPackets.Read(Body(source));
        if (request.TargetMapId == 0) return NoBusinessChange(context, []);
        RequireQuestTransport(context, source);
        var node = server.MapNpcInteractions?.Transport.Get(request.TargetMapId)
            ?? throw new InvalidDataException($"World transport target map={request.TargetMapId} is not present in current resources.");
        if (context.State.Profile.Level < node.MinLevel)
            throw new InvalidDataException($"World transport target map={request.TargetMapId} requires level {node.MinLevel}.");
        var currentMap = server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey);
        if (node.DestinationMapId == currentMap)
        {
            if (node.FallbackPosition is not { } localPoint)
                throw new InvalidDataException("World transport target is already the current map.");
            return PlanQuestPosition(context, source, currentMap, localPoint);
        }
        if (source.Facts.Transfer is not { } intent || source.Facts.TransferDestination is not { } destination
            || intent.Identity != source.OperationId || intent.MapClientId != node.DestinationMapId
            || destination.MapId != intent.MapClientId)
            throw new InvalidDataException("World transport requires a qualified canonical Map landing destination.");
        var transfer = SceneTransferStore.PlanFixedMemory(context.State.Quests, source.OperationId,
            destination, intent.InstanceId, source.Facts.CapturedUtcMs);
        return NoBusinessChange(context, []) with
        {
            Changed = true,
            Quests = transfer.Quests,
            Location = transfer.Location,
            Result = View(context.State) with
            { SceneChange = new() { Transfer = intent, RequireOutOfCombat = true } }
        };
    }

    private static CharacterAssetMutation<MapAssetView> PlanQuestPosition(CharacterAssetMutationContext context,
        MapGameBusinessRequest source, ushort map, ScenePoint point)
    {
        var location = new CharacterLocation(map, source.Binding.Actor.Scene.MapKey,
            source.Binding.Actor.Scene.InstanceId, point, source.Facts.CapturedUtcMs);
        location.Validate();
        var epoch = MovementPackets.NextPositionEpoch(source.Facts.MovementEpoch);
        byte[][] frames = [MovementPackets.PositionReset(point.X, point.Y, epoch),
            SceneEntityPackets.GroundedRelocation(source.Binding.Actor.ActorId, point.X, point.Y, epoch)];
        return NoBusinessChange(context, frames) with
        {
            Changed = true, Location = location,
            Result = View(context.State) with
            { BusinessFrames = frames, SceneChange = new() { Position = point, PositionEpoch = epoch, RequireOutOfCombat = true } }
        };
    }
}
