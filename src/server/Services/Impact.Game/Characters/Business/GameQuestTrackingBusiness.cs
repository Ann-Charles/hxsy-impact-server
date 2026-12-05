using Impact.Map.Runtime;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal static class GameQuestTrackingBusiness
{
    internal static CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context, PacketReader reader,
        IReadOnlyDictionary<ushort, ushort>? skills = null)
    {
        var slots = QuestTracking.Project(QuestTrackingPackets.ReadUpdate(reader),
            context.State.Quests.Progress.Values.ToArray(), context.State.Profile.QuestDisabledMissions);
        var previous = context.State.Profile.QuestTrackingSlots;
        var changed = previous is null || !previous.SequenceEqual(slots);
        var profile = changed ? context.State.Profile with { QuestTrackingSlots = slots } : context.State.Profile;
        return new(context.State.Inventory, profile, MapAssetProjection.CreateView(profile, context.State.Inventory,
            context.State.LocalSequence + (changed ? 1 : 0), skills,
            GameSceneEventBusiness.ProductionAllowance(context.State.Quests))) { Changed = changed };
    }
}
