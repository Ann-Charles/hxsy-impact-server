using System.Buffers.Binary;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        internal readonly HashSet<uint> journeyVerifiedMounts = new();
        internal Action<uint>? journeyMountVerified;
        private async Task JourneyMountReward(uint template, ClientResourceCatalog resources, ClientItemCatalog items)
        {
            if(journeyVerifiedMounts.Contains(template)) return;
            await JourneyOutOfCombat();
            var definition=items.GetItem(template) ?? throw new InvalidDataException("Mount reward item definition missing.");
            Require(definition is { ItemType:41,EquipmentSlot:16 },"Reward is outside the equipped ride family.");
            var source=journeyItems.Single(p => p.Value.Template==template && (p.Key.Kind==0
                || p.Key.Kind==1 && p.Key.Group==definition.EquipmentGroup && p.Key.Slot==16)).Key;
            if(source.Kind==0)
            {
                using var equipped=zone!.Observe(p => Id(p)==InventoryPackets.MoveReplyMessage,4);
                await zone.Send(new PacketWriter(InventoryRequests.MoveMessage).U16(source.Kind).U16(source.Slot).U16(source.Group)
                    .U16(1).U16(16).U16(definition.EquipmentGroup).Build());
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                Require((await equipped.ReadAsync(deadline.Token)).Payload[^1]!=0,"Normally rewarded mount equip rejected.");
            }
            var mount=new ClientMountCatalog(resources,new CurrentSkillEffectCatalog(resources).Programs).Get(template);
            var before=journeyMovementSpeed;
            Require(before>0,"Mount test lacks its actual native baseline movement speed.");
            async Task<(byte[] Frame,float Speed)> Change(bool ride)
            {
                bool NativeState(byte[] p) => Id(p)==CharacterAppearancePackets.StateMessage && p.Length>=25
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2))==Character.Id
                    && (BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(7))&2)!=0
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(13))==(ride?mount.Ride.PictureId:0);
                using var state=zone!.Observe(p => NativeState(p) || Id(p)==RequestFailurePackets.FailureMessage,4);
                using var speed=zone.Observe(p => Id(p)==ActorStatePackets.PropertyAbsoluteMessage && p.Length==13
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2))==Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6))==ActorStatePackets.MovementSpeedProperty
                    && (ride?BitConverter.ToSingle(p,8)/100f>before:Math.Abs(BitConverter.ToSingle(p,8)/100f-before)<.001f),4);
                await zone.Send(new PacketWriter(MountPackets.RequestMessage).Byte(ride?(byte)1:(byte)0).Build());
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var frame=(await state.ReadAsync(deadline.Token)).Payload;
                Require(NativeState(frame),"Normal mount state change rejected; ride="+ride);
                var rate=(await speed.ReadAsync(deadline.Token)).Payload;
                return(frame,BitConverter.ToSingle(rate,8)/100f);
            }
            var ridden=await Change(true);
            var dismounted=await Change(false);
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-mount-cycle",Template=template,EquipmentSlot=16,
                Effect=mount.EffectId,Picture=mount.Ride.PictureId,SpeedBefore=before,RiddenSpeed=ridden.Speed,RestoredSpeed=dismounted.Speed,
                RiddenState=Convert.ToHexString(ridden.Frame),DismountedState=Convert.ToHexString(dismounted.Frame) });
            journeyVerifiedMounts.Add(template);
            journeyMountVerified?.Invoke(template);
            Console.WriteLine($"Journey mount {template}: equipped16,actual ride model={mount.Ride.PictureId},speed={before}->{ridden.Speed}->{dismounted.Speed},effect={mount.EffectId}.");
        }
    }
}
