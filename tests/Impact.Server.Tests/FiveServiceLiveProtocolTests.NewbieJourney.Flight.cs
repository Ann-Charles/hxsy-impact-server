using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private async Task JourneyFlightTeaching(QuestDefinition mission, ClientResourceCatalog resources)
        {
            // Test itinerary: use only skills actually granted by this task's
            // canonical temporary effects and published in the native learned set.
            var effects = new CurrentSkillEffectCatalog(resources);
            var grants = mission.Scripts[QuestPhase.AcceptAction].Instructions.Where(i => i.Name == "AcceptTime")
                .Select(i => effects.Programs.Get(uint.Parse(i.Arguments[0])).Program)
                .Where(p => p is not null).SelectMany(p => p!.GrantedSkills).Distinct().ToArray();
            var spells = new ClientTargetedSkillCatalog(resources);
            CandidateEffectOnceCommand[] Commands(ushort skill)
            {
                Require(partyLearned.GetValueOrDefault(skill) != 0, "Task temporary skill was not natively registered: " + skill);
                var definition = spells.Get(skill, partyLearned[skill])
                    ?? throw new InvalidDataException("Temporary task skill definition is missing: " + skill);
                return definition.EffectIds.Select(id => effects.Programs.Get(id).Program)
                    .Where(p => p is not null).SelectMany(p => p!.Once).ToArray();
            }
            var glide = grants.Single(skill => Commands(skill).OfType<CandidateEffectActiveFloatCommand>().Any(c => c.Glide));
            var dive = grants.Single(skill => Commands(skill).OfType<CandidateEffectFloatDownCommand>().Any());
            var skills=new ClientSkillCatalog(resources);
            var glideDefinition=skills.GetByClientId(glide) ?? throw new InvalidDataException("Granted glide has no current skill source.");
            var diveDefinition=skills.GetByClientId(dive) ?? throw new InvalidDataException("Granted descent has no current skill source.");
            await WaitNativeProbeCooldown(glideDefinition);
            // The explicit journey endpoint is selected from the current scene
            // gateway, never by issuing its event or awarding its CheckBuff.
            var gateway = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(g => g.EventId == 47);
            var dx = x - gateway.Center.X; var dy = y - gateway.Center.Y;
            var distance = MathF.Sqrt(dx * dx + dy * dy);
            if (distance > gateway.Radius + 4)
                await JourneyMove(new(gateway.Center.X + dx / distance * (gateway.Radius + 4),
                    gateway.Center.Y + dy / distance * (gateway.Radius + 4)), "journey-flight-approach");
            Require(!gateway.Contains(new(x,y)), "Flight teaching endpoint was reached before its actual temporary action.");

            using var jump = zone!.Observe(p => Id(p) == JumpPackets.AirMotionMessage && p.Length == 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(18)) == 4
                || Id(p) == RequestFailurePackets.FailureMessage, 4);
            await zone.Send(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(BitConverter.SingleToUInt32Bits(0)).Build());
            await zone.Send(new PacketWriter(JumpRequests.ActionMessage).U16(JumpRequests.GroundJumpSkill).U32(0).U16(0).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var impulse = await jump.ReadAsync(deadline.Token);
            Require(Id(impulse.Payload) == JumpPackets.AirMotionMessage, "Ordinary native jump was rejected.");
            await Task.Delay(200, deadline.Token);
            var elapsed = (float)Stopwatch.GetElapsedTime(impulse.ReceivedAt).TotalSeconds;
            var height = BitConverter.ToSingle(impulse.Payload,6)
                + 17.5f * BitConverter.ToSingle(impulse.Payload,10) * elapsed - 17.5f * elapsed * elapsed;
            Require(height > 0, "Actual ordinary jump ended before glide input; no fabricated height substituted.");
            using var floating = zone.Observe(p => Id(p) == JumpPackets.AirMotionMessage && p.Length == 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(18)) == 8
                || Id(p) == RequestFailurePackets.FailureMessage, 4);
            await zone.Send(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(BitConverter.SingleToUInt32Bits(height)).Build());
            await zone.Send(new PacketWriter(CombatRequests.CenteredSkillMessage).U16(glide).U32(0).U16(0).Build());
            Require(Id((await floating.ReadAsync(deadline.Token)).Payload) == JumpPackets.AirMotionMessage,
                "Actually granted glide skill was rejected; no CheckBuff substituted.");
            Console.WriteLine($"Journey actual temporary flight: jump={JumpRequests.GroundJumpSkill},glide={glide},height={height}.");
            await JourneyMoveGateway(gateway,"journey-flight-destination");
            using var descending = zone.Observe(p => Id(p) == JumpPackets.AirMotionMessage && p.Length == 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(18)) == 6
                || Id(p) == RequestFailurePackets.FailureMessage,4);
            await WaitNativeProbeCooldown(diveDefinition);
            await zone.Send(new PacketWriter(CombatRequests.CenteredSkillMessage).U16(dive).U32(0).U16(0).Build());
            Require(Id((await descending.ReadAsync(deadline.Token)).Payload) == JumpPackets.AirMotionMessage,
                "Actually granted descent skill was rejected; no landing or task completion synthesized.");
            Console.WriteLine($"Journey actual temporary descent={dive}; original gateway={gateway.Id} owns the task credit.");
        }
    }
}
