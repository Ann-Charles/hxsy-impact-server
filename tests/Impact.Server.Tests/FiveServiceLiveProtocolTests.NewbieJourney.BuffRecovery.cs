using System.Buffers.Binary;
using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record JourneyBuffSource(ushort Stack, int RemainingTenths, long? ExpiresUtcMs,
        bool Removed, string LastNativeHex);
    private sealed record JourneyBuffGoalState(int Slot, uint Effect, string Comparator, ushort Required,
        bool Known, ushort Actual, bool Satisfied);

    private sealed partial class Role
    {
        // Current zone only. Native source discriminator is part of the key;
        // removing one caster must not remove another source of the same effect.
        private readonly ConcurrentDictionary<(uint Effect,uint Source),JourneyBuffSource> journeyBuffSources=new();

        private void JourneyObserveBuffSource(byte[] packet)
        {
            if(packet.Length<6 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))!=Character.Id) return;
            var id=Id(packet);
            if(id==BuffPackets.AddMessage && packet.Length>=29)
            {
                var effect=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6));
                var source=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25));
                var remaining=BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10));
                long? expires=remaining==-2 ? long.MaxValue : remaining>=0
                    ? checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+remaining*100L) : null;
                journeyBuffSources[(effect,source)]=new(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15)),
                    remaining,expires,false,Convert.ToHexString(packet));
            }
            else if(id==BuffPackets.RemoveMessage && packet.Length>=19)
            {
                var key=(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15)));
                journeyBuffSources.AddOrUpdate(key,new JourneyBuffSource(0,0,0,true,Convert.ToHexString(packet)),
                    (_,old)=>old with { Removed=true,LastNativeHex=Convert.ToHexString(packet) });
            }
        }

        private void JourneyObserveQuestProgress(byte[] packet)
        {
            var low=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(3));
            var high=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(7));
            var value=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(11));
            if(packet[2]==0 && value==0)
            {
                journeyProgress.TryRemove(low,out _);
                foreach(var key in journeyGoals.Keys.Where(key=>key>>48==low)) journeyGoals.TryRemove(key,out _);
            }
            else if(packet[2]==0 && Enum.IsDefined((QuestStatus)value)) journeyProgress[low]=(QuestStatus)value;
            if(packet[2]==1) journeyGoals[(ulong)high<<32|low]=value;
        }

        private JourneyBuffGoalState JourneyBuffGoal(QuestInstruction goal)
        {
            Require(goal.Name=="CheckBuff" && goal.Arguments.Count==8,"Native Buff recovery requires a canonical CheckBuff objective.");
            var effect=uint.Parse(goal.Arguments[1]);
            var required=ushort.Parse(goal.Arguments[2]);
            var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var sources=journeyBuffSources.Where(pair=>pair.Key.Effect==effect && !pair.Value.Removed
                && (pair.Value.ExpiresUtcMs is null || pair.Value.ExpiresUtcMs>now)).Select(pair=>pair.Value).ToArray();
            // Match the existing complete-facts policy: unequal multisource
            // stacks are ambiguous. Do not invent an aggregate or pick a caster.
            var stacks=sources.Select(source=>source.Stack).Distinct().ToArray();
            var known=sources.All(source=>source.ExpiresUtcMs is not null && source.Stack!=0) && stacks.Length<=1;
            var actual=stacks.Length==1 ? stacks[0] : (ushort)0;
            var satisfied=known && (goal.Arguments[0] switch
            {
                "1"=>actual>=required,"2"=>actual<=required,"3"=>actual==required,"4"=>actual!=required,
                _=>throw new InvalidDataException("Unknown canonical CheckBuff comparator: "+goal.Arguments[0])
            });
            return new(goal.Slot,effect,goal.Arguments[0],required,known,actual,satisfied);
        }

        private object JourneyBuffGoalEvidence(QuestInstruction goal)
        {
            var state=JourneyBuffGoal(goal);
            return new { State=state,Sources=journeyBuffSources.Where(pair=>pair.Key.Effect==state.Effect)
                .Select(pair=>new { pair.Key.Source,pair.Value.Stack,pair.Value.RemainingTenths,pair.Value.ExpiresUtcMs,
                    pair.Value.Removed,pair.Value.LastNativeHex }).ToArray() };
        }

        private async Task<IReadOnlyList<uint>> JourneyPrepareBuffRecovery(IReadOnlyList<QuestDefinition> chain)
        {
            var active=chain.Where(mission=>journeyProgress.GetValueOrDefault(mission.Id)==QuestStatus.Active
                && mission.Scripts[QuestPhase.Objective].Instructions.Any(goal=>goal.Name=="CheckBuff")).ToArray();
            if(active.Length==0) return [];
            // Ready/MigrationDone precedes View.Start's restored Buff frames.
            // A normal current-position report and its actual acknowledgement
            // run behind that same Map input; absence is not inferred too early.
            using(var speed=zone!.Observe(packet=>Id(packet)==ActorStatePackets.PropertyAbsoluteMessage && packet.Length==13
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6))==ActorStatePackets.MovementSpeedProperty,4))
            {
                if(journeyMovementSpeed<=0)
                {
                    using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    journeyMovementSpeed=BitConverter.ToSingle((await speed.ReadAsync(deadline.Token)).Payload,8)/100f;
                }
            }
            await JourneyMove(new(x,y),"journey-resume-native-buff-boundary");
            var missing=new List<uint>();
            foreach(var mission in active)
            {
                var objectives=mission.Scripts[QuestPhase.Objective].Instructions;
                var goals=objectives.Where(goal=>goal.Name=="CheckBuff").ToArray();
                var states=goals.Select(JourneyBuffGoal).ToArray();
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-checkbuff-recovery-observed",
                    Mission=mission.Id,Map=map,Goals=goals.Select(JourneyBuffGoalEvidence).ToArray() });
                Require(states.All(state=>state.Known),"Restored task Buff sources are ambiguous; no retake or completion substituted: "+mission.Id);
                // Preserve partial work and all mixed objectives. Automatic
                // ordinary retake is limited to a resumed Active positive Buff
                // task whose complete required set is actually absent.
                if(journeyProgress.GetValueOrDefault(mission.Id)==QuestStatus.Active && objectives.Count==goals.Length
                    && states.All(state=>!state.Satisfied && state.Actual==0 && state.Required>0 && state.Comparator is "1" or "3"))
                    missing.Add(mission.Id);
            }
            return missing;
        }

        private async Task JourneyAwaitBuffGoal(QuestDefinition mission,QuestInstruction goal)
        {
            var effect=uint.Parse(goal.Arguments[1]);
            bool ObserveEdge(byte[] packet)
            {
                var buff=Id(packet)==BuffPackets.AddMessage && packet.Length>=29
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))==effect
                || Id(packet)==BuffPackets.RemoveMessage && packet.Length>=19
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))==effect;
                // Project on the ordered wire callback, never replay an old
                // buffered Add after a later Remove or extend its expiry then.
                if(buff) JourneyObserveBuffSource(packet);
                if(IsJourneyReady(packet,mission.Id)) JourneyObserveQuestProgress(packet);
                return buff || IsJourneyReady(packet,mission.Id) || Id(packet)==RequestFailurePackets.FailureMessage;
            }
            using var changed=zone!.Observe(ObserveEdge,16);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while(journeyProgress.GetValueOrDefault(mission.Id)!=QuestStatus.Ready)
            {
                var state=JourneyBuffGoal(goal);
                Require(state.Known,"Task Buff source ambiguity after ordinary action: "+mission.Id);
                if(state.Satisfied) return;
                var packet=(await changed.ReadAsync(deadline.Token)).Payload;
                Require(Id(packet)!=RequestFailurePackets.FailureMessage,"Normal task producer was rejected; no Buff or Ready substituted.");
            }
        }

        private static bool IsJourneyReady(byte[] packet,uint mission)=>Id(packet)==QuestPackets.ProgressMessage && packet.Length>=13
            && packet[2]==0 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(3))==mission
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(11))==(ushort)QuestStatus.Ready;

        private async Task JourneyRefreshBuffQuestAtNpc(QuestDefinition mission,
            Impact.Server.Persistence.ClientData.ClientSceneCatalog scenes)
        {
            NativePacketObservation? ready=null;
            try
            {
                // JourneyNpc may use a real portal first. Register against the
                // resulting live Zone just before the ordinary NPC request.
                await JourneyNpc(mission.FinishNpcId,scenes,()=>ready=zone!.Observe(packet=>IsJourneyReady(packet,mission.Id)
                    || Id(packet)==RequestFailurePackets.FailureMessage,8));
                if(journeyProgress.GetValueOrDefault(mission.Id)!=QuestStatus.Ready)
                {
                    using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(25));
                    var packet=(await ready!.ReadAsync(deadline.Token)).Payload;
                    Require(IsJourneyReady(packet,mission.Id),"NPC did not confirm the recovered Buff task; no local Ready or retake substituted.");
                    // Consume the actual absolute server delta through the same
                    // observer; callback ordering cannot fabricate local state.
                    JourneyObserveQuestProgress(packet);
                }
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-checkbuff-npc-ready",
                    Mission=mission.Id,Npc=mission.FinishNpcId,Map=map,
                    Goals=mission.Scripts[QuestPhase.Objective].Instructions.Where(goal=>goal.Name=="CheckBuff")
                        .Select(JourneyBuffGoalEvidence).ToArray() });
            }
            finally { ready?.Dispose(); }
        }
    }
}
