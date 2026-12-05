using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private static bool CanQuestTransport(CharacterAssetMutationContext context, MapGameBusinessRequest source)
        => source.Facts.CharacterProgressAllowed && source.Facts.CurrentHp != 0 && !source.Facts.InCombat
            && source.Facts.CapturedUtcMs > 0 && !context.State.Quests.SceneTransfers.Any(value => !value.Completed);

    private CharacterAssetMutation<MapAssetView> PlanQuestNpcTransport(CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var request = QuestTransportPackets.Read(Body(source));
        var services = server.MapQuestServices ?? throw new InvalidDataException("Canonical task transport resources are unavailable.");
        var definition = services.Catalog.Get(request.MissionId)
            ?? throw new InvalidDataException("The requested task is not present in current resources.");
        if (!CanQuestTransport(context, source))
            throw new InvalidDataException("Task transport requires an alive, available actor outside combat and without a pending arrival.");
        var map = server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey);
        var point = services.Catalog.NpcTransport.Qualify(definition,
            context.State.Quests.Progress.GetValueOrDefault(request.MissionId), request, context.State.Profile.Level, map, source.Facts.Position);
        return PlanQuestPosition(context, source, map, point);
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
