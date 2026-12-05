using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private CurrentSkillEffectCatalog? journeyControlPrograms;
        private bool JourneyEffectControls(uint effect, params CandidateEffectControl[] controls)
        {
            journeyControlPrograms ??= new(journeyResources!);
            return journeyControlPrograms.Programs.Get(effect).Program?.Controls.Any(command => controls.Contains(command.Control))==true;
        }
        private uint[] JourneyActiveControls(params CandidateEffectControl[] controls)
            => partyActiveBuffs.Keys.Where(key => key.Actor==Character.Id && JourneyEffectControls(key.Effect,controls))
                .Select(key => key.Effect).Distinct().ToArray();
        private async Task<bool> JourneyWaitControls(params CandidateEffectControl[] controls)
        {
            if(JourneyActiveControls(controls).Length==0) return false;
            var waited=false;
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while(JourneyActiveControls(controls) is { Length:>0 } active)
            {
                using var changed=zone!.Observe(packet => packet.Length>=11
                    && Id(packet) is BuffPackets.AddMessage or BuffPackets.RemoveMessage
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id,16);
                if(JourneyActiveControls(controls).Length==0) continue;
                if(!waited) journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-input-control-wait",
                    Map=map,Effects=active,Controls=controls.Select(control => control.ToString()).ToArray() });
                waited=true;
                // Wait for an actual state edge; no periodic gameplay/DB read,
                // no synthetic local expiration or removal is substituted.
                var edge=(await changed.ReadAsync(deadline.Token)).Payload;
                ObservePartyActor(edge); // Absolute add/remove; independent of observer callback ordering.
            }
            return waited;
        }
        private async Task<bool> JourneyRecoverNativeControlRace(WhipWireReceipt receipt)
        {
            if(!receipt.Rejected) return false;
            var sources=receipt.NativeBuffs.Where(buff => buff.Id==BuffPackets.AddMessage
                && buff.Actor==Character.Id && buff.Ms is >=0 and <=500
                && JourneyEffectControls(buff.Effect,CandidateEffectControl.NoMagic,CandidateEffectControl.NoKungfu))
                .Select(buff => buff.Effect).Distinct().ToArray();
            if(sources.Length==0) return false;
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-cast-control-race-rejected",
                Map=map,receipt.Skill,Effects=sources,
                Boundary="The rejected cast stays rejected. A newly observed native control edge authorizes only waiting and a later normal input." });
            await JourneyWaitControls(CandidateEffectControl.NoMagic,CandidateEffectControl.NoKungfu);
            return true;
        }
    }
}
