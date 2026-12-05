using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed class JourneyCheckpointException(uint origin,uint destination) : Exception
    {
        internal uint Origin { get; } = origin;
        internal uint Destination { get; } = destination;
    }
    private sealed record JourneyScriptTransfer(uint Origin, long Started, IReadOnlyList<ScenePlayerTransport> Targets);
    private sealed partial class Role
    {
        private async Task JourneyTravelToMap(uint target, ClientResourceCatalog resources)
        {
            Require(target!=map,"Journey map routing was requested for the current map.");
            if(uint.TryParse(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_STOP_BEFORE_MAP"),out var checkpoint)
                && target==checkpoint) throw new JourneyCheckpointException(map,target);
            await JourneyOutOfCombat();
            var events=new ClientQuestSceneEventCatalog(resources);
            var routes=new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Select(g =>
                    (Gateway:g,Graph:events.GetForMap(map,g.EventId).Graph))
                .Where(r => r.Graph?.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions)
                    .OfType<ScenePlayerTransport>().Any(t => t.MapId==target)==true)
                .OrderBy(r => Math.Pow(r.Gateway.Center.X-x,2)+Math.Pow(r.Gateway.Center.Y-y,2)).ToArray();
            Require(routes.Length!=0,$"No canonical gateway route from actual map {map} to NPC map {target}; no transport synthesized.");
            var route=routes[0].Gateway;
            var origin=map;
            zone!.ExpectGracefulClose();
            await JourneyMoveGateway(route,"journey-canonical-portal");
            if(route.RequiresNativeActivation)
                await zone.Send(new PacketWriter(SceneGatewayActivationPackets.RequestMessage).U16(checked((ushort)route.EventId))
                    .U16(checked((ushort)target)).U32(0).Build());
            await WaitSelection();
            partyActorBiology.Clear(); partyTargetPositions.Clear(); partyTargetHp.Clear(); partyTargetMaxHp.Clear();
            partyOwnedSummons.Clear(); bossNativeActors.Clear();
            partyBuffAdds.Clear(); partyActiveBuffs.Clear(); partyBuffExpires.Clear();
            journeySpeeds.Clear(); journeyMotions.Clear();
            await EnterZone(initializeGm:false);
            Require(map==target,"Original canonical portal entered another map; expected="+target+",actual="+map);
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="canonical-portal-transfer",Origin=origin,Map=map,
                Gateway=route.Id,Root=route.EventId,NativeConfirmation=route.RequiresNativeActivation,x,y });
            Console.WriteLine($"Journey canonical portal: {origin}->{map},gateway={route.Id},root={route.EventId},native-confirmation={route.RequiresNativeActivation}.");
        }

        private JourneyScriptTransfer JourneyPrepareScriptTransfer(QuestDefinition mission, QuestPhase phase, ClientResourceCatalog resources)
        {
            var events = new ClientQuestSceneEventCatalog(resources);
            var effects = new CurrentSkillEffectCatalog(resources).Programs;
            var graphs = new HashSet<QuestSceneEventGraph>(ReferenceEqualityComparer.Instance);
            var effectIds = new HashSet<uint>();
            var targets = new HashSet<ScenePlayerTransport>();
            var sources = new List<object>();
            IEnumerable<SceneEventAction> Flatten(SceneEventAction action)
            {
                yield return action;
                if(action is SceneAudienceAction audience)
                    foreach(var child in Flatten(audience.Action)) yield return child;
            }
            void VisitGraph(QuestSceneEventLookup lookup)
            {
                var graph = lookup.Graph ?? throw new InvalidDataException("Journey task transfer source unavailable: " + lookup.Diagnostic);
                if(!graphs.Add(graph)) return;
                Require(graphs.Count<=256,"Journey task transfer source graph budget exceeded.");
                foreach(var action in graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions).SelectMany(Flatten))
                {
                    if(action is ScenePlayerTransport transport) targets.Add(transport);
                    if(action is ScenePlayerBuff { RestoreWithoutOnce:false } buff) VisitEffect(buff.EffectId);
                }
            }
            void VisitEffect(uint effect)
            {
                if(!effectIds.Add(effect)) return;
                Require(effectIds.Count<=256,"Journey task transfer effect budget exceeded.");
                var lookup=effects.Get(effect);
                var program=lookup.Program ?? throw new InvalidDataException($"Journey transfer effect={effect}: {lookup.Reason}");
                // Whole-lifecycle qualification records possible event sources;
                // only unconditional Once children predict an automatic transfer.
                // Received-hit, expiry and spell-hit callbacks still require their
                // real runtime event and must not stall the next player action.
                var possible=CandidateSceneEffectEventClosure.Collect(program,effects.Get);
                sources.Add(new { Effect=effect,PossibleEvents=possible.Select(e => new { e.MapId,e.EventId }) });
                foreach(var command in program.Once)
                {
                    if(command is CandidateEffectSceneEventCommand sceneEvent)
                        VisitGraph(events.GetForMap(sceneEvent.MapId,sceneEvent.EventId));
                    else if(command is CandidateEffectChildCommand { Probability:>=100,RandomChoice:false } children)
                        foreach(var child in children.ChildIds) VisitEffect(child);
                }
            }
            foreach(var instruction in mission.Scripts[phase].Instructions)
            {
                uint root;
                if(instruction.Name=="MC" && instruction.Arguments.Count>=2 && instruction.Arguments[0]=="Event_TriggerEvent")
                    root=uint.Parse(instruction.Arguments[1]);
                else if(instruction.Name is "AcceptTime" or "RewardBuff") root=uint.MaxValue;
                else continue;
                VisitGraph(events.GetQuestRoot(mission.Id,phase,instruction.Slot,mission.StartNpcId,root));
            }
            if(targets.Any(t => t.MapId!=map)) zone!.ExpectGracefulClose();
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="qualified-task-transfer-expectation",Mission=mission.Id,
                Phase=phase.ToString(),Origin=map,Sources=sources,Targets=targets.Select(t => new { t.MapId,t.AreaId,t.Position,t.SourceMode }) });
            return new(map,Stopwatch.GetTimestamp(),targets.ToArray());
        }
        private async Task JourneyFollowScriptTransfer(JourneyScriptTransfer expectation)
        {
            if(expectation.Targets.Count==0) return;
            if(expectation.Targets.Any(t => t.MapId!=expectation.Origin))
            {
                await WaitSelection();
                partyActorBiology.Clear(); partyTargetPositions.Clear(); partyTargetHp.Clear(); partyTargetMaxHp.Clear();
                partyOwnedSummons.Clear(); bossNativeActors.Clear();
                partyBuffAdds.Clear(); partyActiveBuffs.Clear(); partyBuffExpires.Clear();
                journeySpeeds.Clear(); journeyMotions.Clear();
                await EnterZone(initializeGm:false);
                Require(expectation.Targets.Any(t => t.MapId==map),"Original task script transfer entered a different native map.");
            }
            else
            {
                bool Arrived(byte[] packet) => Id(packet)==SceneEntityPackets.MoveMessage && packet.Length>=34
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10))>=100
                    && expectation.Targets.Any(t => Math.Abs(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6))/16f-t.Position.X)<.1f
                        && Math.Abs(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8))/16f-t.Position.Y)<.1f);
                using var moved=zone!.Observe(Arrived,8);
                var already=journeyWire.Any(frame => frame.At>=expectation.Started && Arrived(Convert.FromHexString(frame.Hex)));
                if(!already)
                {
                    using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(35));
                    await moved.ReadAsync(deadline.Token);
                }
            }
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="original-task-script-transfer",Origin=expectation.Origin,
                Map=map,x,y,Expected=expectation.Targets.Select(t => new { t.MapId,t.AreaId,t.Position,t.SourceMode }) });
            Console.WriteLine($"Journey original task script transfer arrived: map={map},position={x},{y},epoch={journeyMovementEpoch}.");
        }
    }
}
