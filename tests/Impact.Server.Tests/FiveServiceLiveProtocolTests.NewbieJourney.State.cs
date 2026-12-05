using System.Buffers.Binary;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private volatile bool journeyInCombat;
        private volatile bool journeyEidolonActive;
        private ushort journeyActiveEidolonSlot;
        private float journeyMovementSpeed;
        internal void ResetJourneyNativeState()
        {
            journeyInCombat=false; journeyEidolonActive=false;
            journeyBuffSources.Clear();
        }
        internal async Task JourneyCaptureWorldCapabilities()
        {
            var packet=await world!.Read(p => Id(p)==GlobalPropertyPackets.PropertiesMessage);
            var reader=new PacketReader(packet); reader.U16(); var count=reader.U32();
            var values=new Dictionary<ushort,uint[]>();
            for(var n=0;n<count;n++)
            {
                var key=reader.U16(); var length=reader.U16();
                values[key]=Enumerable.Range(0,length).Select(_ => reader.U32()).ToArray();
            }
            reader.End();
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-world-capabilities",
                Values=values,Hex=Convert.ToHexString(packet) });
            Require(values.GetValueOrDefault(GlobalPropertyPackets.FateTowerCapability)?.FirstOrDefault()==1
                && values.GetValueOrDefault(GlobalPropertyPackets.WeaponInfusionCapability)?.FirstOrDefault()==1,
                "Actual World capability map lacks the expected public Fate Tower/infusion availability.");
        }
        private async Task JourneyOutOfCombat()
        {
            if(!journeyInCombat) return;
            using var exited=zone!.Observe(p => Id(p)==ActorStatePackets.ControlFlagsMessage && p.Length==11
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2))==Character.Id
                && (BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6))&ActorStatePackets.InCombatFlag)==0,4);
            if(!journeyInCombat) return;
            await zone.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build());
            await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(0).Build());
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await exited.ReadAsync(deadline.Token);
            journeyInCombat=false;
            Console.WriteLine("Journey observed the native out-of-combat edge before its gated action.");
        }
        private async Task JourneyRecallIfActive()
        {
            if(!journeyEidolonActive) return;
            using var recalled=zone!.Observe(p => Id(p)==EidolonPackets.StateMessage && p.Length>=5 && p[2]==0
                || Id(p)==RequestFailurePackets.FailureMessage,4);
            if(!journeyEidolonActive) return;
            await zone.Send(new PacketWriter(EidolonRequests.SpaceMessage).U16(journeyActiveEidolonSlot).U16(EidolonRequests.RecallOperation).Build());
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            Require(Id((await recalled.ReadAsync(deadline.Token)).Payload)==EidolonPackets.StateMessage,
                "Actual active Eidolon recall was rejected; feeding was not attempted.");
            journeyEidolonActive=false;
        }
    }
}
