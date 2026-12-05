using System.Buffers.Binary;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private async Task JourneyTeaching(QuestDefinition mission, QuestInstruction goal, ClientResourceCatalog resources, ClientItemCatalog items)
        {
            await JourneyOutOfCombat();
            await JourneyRecallIfActive();
            using var ready = zone!.Observe(p => Id(p) == QuestPackets.ProgressMessage && p.Length >= 13 && p[2] == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(3)) == mission.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == (ushort)QuestStatus.Ready
                || Id(p) == RequestFailurePackets.FailureMessage,8);
            var supplied = mission.Scripts[QuestPhase.AcceptAction].Instructions.Where(i => i.Name == "AcceptInventoryItem")
                .Select(i => uint.Parse(i.Arguments[0])).ToArray();
            switch (ushort.Parse(goal.Arguments[0]))
            {
                case 6:
                {
                    var food = supplied.Single(id => items.GetItem(id)?.ItemType == 69);
                    var source = journeyItems.Single(p => p.Key.Kind == 0 && p.Value.Template == food).Key;
                    var partner = journeyPartners.OrderBy(p => p.Key).First();
                    var packet = new PacketWriter(EidolonRequests.GenericMessage).U32(112).U16(0).U16(0).U16(partner.Key);
                    foreach(var value in new ushort[] {0,source.Group,source.Slot,1}) packet.U16(1).U16(value);
                    packet.U16(0).U16(0);
                    await zone.Send(packet.Build());
                    Console.WriteLine($"Journey actual Eidolon feed: slot={partner.Key},partner={partner.Value},food={food},quantity=1.");
                    break;
                }
                case 26:
                {
                    var partner = journeyPartners.OrderBy(p => p.Key).First();
                    using var infused=zone.Observe(p => JourneyHasInfusion(p,0,0,checked((ushort)partner.Value))
                        || Id(p)==RequestFailurePackets.FailureMessage,4);
                    await zone.Send(new PacketWriter(WeaponInfusionPackets.RequestMessage).U16(0).U16(0).U16(checked((ushort)partner.Value)).Build());
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    var native=(await infused.ReadAsync(timeout.Token)).Payload;
                    Require(JourneyHasInfusion(native,0,0,checked((ushort)partner.Value)),
                        "Owned-partner infusion lacks its actual native source state; teaching alone is insufficient.");
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-owned-partner-infusion",
                        Slot=0,Tier=0,Partner=partner.Value,Hex=Convert.ToHexString(native) });
                    Console.WriteLine($"Journey actual weapon infusion: weapon-skill-slot0,tier0,owned-partner={partner.Value}.");
                    break;
                }
                case 27:
                {
                    var weapons = new ClientMainWeaponCatalog(resources);
                    var weapon = journeyItems.Single(p => p.Key.Kind == 1 && p.Key.Group == 0
                        && weapons.GetDefinition(p.Value.Template) is { } definition && definition.WeaponClassMask == Character.ClassId);
                    var material = supplied.Select(id => journeyItems.Single(p => p.Key.Kind == 0 && p.Value.Template == id)).Single();
                    await zone.Send(new PacketWriter(StrengtheningPackets.RequestMessage).U16(StrengtheningPackets.Kind).U32(6)
                        .U16(weapon.Key.Group).U16(weapon.Key.Slot).U16(material.Key.Group).U16(material.Key.Slot).U16(2)
                        .U16(ushort.MaxValue).U16(ushort.MaxValue).U16(ushort.MaxValue).U16(ushort.MaxValue).U16(1).U16(1).Build());
                    Console.WriteLine($"Journey actual strengthening: owned weapon={weapon.Value.Template},material={material.Value.Template},quantity=1,target=1.");
                    break;
                }
                default: throw new InvalidDataException($"Teaching producer is not yet in the native itinerary: mission={mission.Id},type={goal.Arguments[0]}.");
            }
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = (await ready.ReadAsync(deadline.Token)).Payload;
            Require(Id(result) == QuestPackets.ProgressMessage,"Native authoritative teaching action was rejected; no completion ACK substituted.");
            journeyProgress[mission.Id] = QuestStatus.Ready;
        }
        private bool JourneyHasInfusion(byte[] packet,ushort expectedSlot,ushort tier,ushort expectedPartner)
        {
            if(Id(packet)!=WeaponInfusionPackets.StateMessage) return false;
            var reader=new PacketReader(packet); reader.U16();
            if(reader.U32()!=Character.Id) return false;
            var groups=reader.U16(); var found=false;
            for(var group=0;group<groups;group++)
            {
                var actor=reader.U32(); var weapons=reader.U16();
                for(var weapon=0;weapon<weapons;weapon++)
                {
                    var mask=reader.U32(); var slots=reader.U16();
                    for(var slotIndex=0;slotIndex<slots;slotIndex++)
                    {
                        var slot=reader.U16();
                        for(ushort at=0;at<3;at++)
                        {
                            var partner=reader.U16();
                            if(actor==Character.Id && mask==Character.ClassId && slot==expectedSlot
                                && at==tier && partner==expectedPartner) found=true;
                        }
                        reader.U32();
                    }
                }
            }
            reader.End(); return found;
        }
    }
}
