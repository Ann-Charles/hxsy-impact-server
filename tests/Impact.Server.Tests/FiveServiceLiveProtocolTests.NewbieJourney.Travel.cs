using System.Buffers.Binary;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private async Task JourneyAreaTravel(QuestDefinition mission, QuestInstruction goal, ClientResourceCatalog resources)
        {
            var raw = uint.Parse(goal.Arguments[0]);
            var travel = new ClientQuestTravelCatalog(resources);
            Require(travel.Validate(raw) is null, "Current travel objective has no canonical gateway: " + raw);
            Require(map == raw / 100, $"Travel objective belongs to map {raw / 100}; actual native map={map}.");
            var key = ((ulong)mission.Id << 48) | (7UL << 32) | ClientQuestTravelCatalog.PmsTarget(raw);
            if (journeyGoals.GetValueOrDefault(key) != 0) return;
            var gateway = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(g => g.EventId == raw % 100);
            using var credit = zone!.Observe(packet => Id(packet) == QuestPackets.ProgressMessage && packet.Length >= 13
                && packet[2] == 1 && BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(3)) == key
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(11)) != 0, 4);
            await JourneyMoveGateway(gateway, "journey-area-travel");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var receipt = (await credit.ReadAsync(deadline.Token)).Payload;
            journeyGoals[key] = BinaryPrimitives.ReadUInt16LittleEndian(receipt.AsSpan(11));
            Console.WriteLine($"Journey exact travel credit: mission={mission.Id},raw={raw},gateway={gateway.Id},family7={ClientQuestTravelCatalog.PmsTarget(raw)}.");
        }
    }
}
