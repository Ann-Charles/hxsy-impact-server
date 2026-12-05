using System.Buffers.Binary;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private bool journeyNaturalBossKilled;
        // This is the explicit newbie acceptance itinerary. The helpers only
        // send ordinary movement; the original gateway owns every scene action.
        private async Task JourneyStartMissionScene(QuestDefinition mission, ClientResourceCatalog resources)
        {
            if (map != 622) return;
            Require(mission.Scripts[QuestPhase.Objective].Instructions.Any(goal => goal.Name == "MonsterKilled"
                && goal.Arguments.Count >= 2 && goal.Arguments[0] == "41165"),
                $"Journey dungeon entry is outside its declared boss objective: mission={mission.Id},map={map}.");
            bool VisibleBoss() => partyActorBiology.Any(actor => actor.Value == 41165
                && partyTargetHp.GetValueOrDefault(actor.Key) > 0);
            if (VisibleBoss()) return;

            var entry = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(gateway => gateway.EventId == 1);
            using var born = zone!.Observe(packet => Id(packet) == SceneEntityPackets.SpawnMessage && packet.Length >= 17
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 41165, 4);
            Console.WriteLine($"Journey mission={mission.Id} approaches its original dungeon entry gateway={entry.Id} at {entry.Center}.");
            await JourneyMoveGateway(entry, "journey-dungeon-entry");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            if (!VisibleBoss()) await born.ReadAsync(deadline.Token);
            // The shared AOI tap and this exact birth observer have no ordering
            // contract. Let the actual birth populate the existing combat view.
            while (!VisibleBoss()) await Task.Delay(25, deadline.Token);
            Console.WriteLine($"Journey mission={mission.Id} observed its real living dungeon boss on map={map}; no NPC action root was synthesized.");
        }

        private async Task JourneyReturnToNpcWorld(QuestDefinition mission, ClientResourceCatalog resources)
        {
            if (map != 622) return;
            Require(mission.Scripts[QuestPhase.Objective].Instructions.Any(goal => goal.Name == "MonsterKilled"
                && goal.Arguments.Count >= 2 && goal.Arguments[0] == "41165"),
                $"Journey dungeon exit is outside its declared boss objective: mission={mission.Id},map={map}.");
            var followReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var returnNpcBorn = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var aftermath = zone!.Observe(packet =>
            {
                if (Id(packet) == BuffPackets.AddMessage && packet.Length >= 29
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == 113290)
                    followReady.TrySetResult(true);
                if (Id(packet) == SceneEntityPackets.SpawnMessage && packet.Length >= 17
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 20518)
                    returnNpcBorn.TrySetResult(true);
                return false;
            }, 1);
            // Either publication may have arrived while the final ordinary cut
            // and task credit were being observed. Reuse actual native state.
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (partyActiveBuffs.Keys.Any(key => key.Actor == Character.Id && key.Effect == 113290
                && partyBuffExpires.TryGetValue(key, out var until) && until > now)) followReady.TrySetResult(true);
            if (partyActorBiology.Any(actor => actor.Value == 20518)) returnNpcBorn.TrySetResult(true);
            if(journeyNaturalBossKilled)
            {
                Console.WriteLine($"Journey mission={mission.Id} waits for its original post-death Buff113290 publication.");
                await followReady.Task.WaitAsync(TimeSpan.FromSeconds(45));
            }
            Console.WriteLine($"Journey mission={mission.Id} original aftermath: fresh-natural-kill={journeyNaturalBossKilled},NPC20518-observed={returnNpcBorn.Task.IsCompletedSuccessfully}.");
            Require(journeyProgress.GetValueOrDefault(mission.Id) is QuestStatus.Ready or QuestStatus.Completed,
                $"Journey dungeon aftermath arrived without the original task kill credit: mission={mission.Id}.");
            Require(BossOwnHp > 0, "Journey dungeon return requires the actual living player.");

            var exit = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(gateway => gateway.EventId == 101);
            Console.WriteLine($"Journey mission={mission.Id} approaches its original world exit gateway={exit.Id} at {exit.Center}.");
            zone.ExpectGracefulClose();
            await JourneyMoveGateway(exit, "journey-dungeon-exit");
            await WaitSelection();
            partyActorBiology.Clear(); partyTargetPositions.Clear(); partyTargetHp.Clear(); partyTargetMaxHp.Clear();
            partyOwnedSummons.Clear(); bossNativeActors.Clear();
            partyBuffAdds.Clear(); partyActiveBuffs.Clear(); partyBuffExpires.Clear();
            journeySpeeds.Clear(); journeyMotions.Clear();
            await EnterZone(initializeGm: false);
            Require(map == 2, $"Journey original dungeon exit reached a different world map: mission={mission.Id},map={map}.");
            Console.WriteLine($"Journey mission={mission.Id} returned through the original world route; its verified report NPC interaction follows on map={map}.");
        }
    }
}
