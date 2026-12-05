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
        private async Task JourneySceneBuffObjective(QuestDefinition mission, QuestInstruction goal,
            ClientResourceCatalog resources, ClientItemCatalog items)
        {
            Require(goal.Arguments.Count>=5,"Scene CheckBuff has no declared destination node.");
            var effect=uint.Parse(goal.Arguments[1]); var destination=uint.Parse(goal.Arguments[4]);
            await JourneyRecoverBeforeCombat(resources,items,journeyScenes!,TimeSpan.FromMinutes(10));
            if(map!=destination) await JourneyTravelToMap(destination,resources);
            var scene=journeyScenes!.GetMap(map)!;
            bool Gives(SceneEventAction action) => action is ScenePlayerBuff buff && buff.EffectId==effect
                || action is SceneAudienceAction audience && Gives(audience.Action);
            var sources=CandidateSceneGeneratorLifecycle.QualifyPopulation(scene)
                // Modern population plans keep the qualified whole death
                // closure in hook column10. DeathProgram is only the older
                // patrol/death-only fallback and is normally null here.
                .Where(pair => (pair.Value.Hooks.TryGetValue(10,out var graph) ? graph.Events.Values
                    : pair.Value.DeathProgram is { } death ? new[] {death} : Enumerable.Empty<SceneEventProgram>())
                    .SelectMany(program => program.Branches).SelectMany(branch => branch.Actions).Any(Gives))
                .Select(pair => scene.Biology.Single(p => p.ClientId==pair.Key)).ToArray();
            Require(sources.Length==1,$"Scene CheckBuff has no unique actual death producer: mission={mission.Id},map={map},effect={effect}.");
            var producer=sources[0];
            var events=new ClientQuestSceneEventCatalog(resources);
            var entrance=new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Where(g => !g.RequiresNativeActivation
                && events.GetForMap(map,g.EventId).Graph is { } graph
                && !graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions).OfType<ScenePlayerTransport>().Any()).ToArray();
            Require(entrance.Length==1,"Scene teaching has no unique canonical automatic opening gateway.");
            await JourneyMoveGateway(entrance[0],"journey-scene-teaching-entrance");
            var target=await JourneyActor(producer.BiologyClientId,producer);
            var skills=new ClientSkillCatalog(resources);
            var learned=partyLearned.Where(p => p.Value>0).Select(p => skills.GetByClientId(p.Key))
                .Where(s => s?.Targeting?.TargetMode==4 && s.ClassMask!=0 && (s.ClassMask&Character.ClassId)!=0)
                .Select(s => s!).OrderBy(s => s.MainRequiredLevel).ThenBy(s => s.SkillId).ToArray();
            Require(learned.Length!=0,"Scene combat has no actually learned targeted skill; no grant substituted.");
            var uses=new ClientItemUseCatalog(resources,itemCatalog:items);
            var budget=Stopwatch.GetTimestamp();
            for(var round=0;round<180 && Stopwatch.GetElapsedTime(budget).TotalMinutes<10
                && journeyProgress.GetValueOrDefault(mission.Id)!=QuestStatus.Ready
                && partyTargetHp.GetValueOrDefault(target)>0;round++)
            {
                Require(BossOwnHp>0,"Natural scene teaching killed the player; no GM recovery.");
                await JourneyWaitControls(CandidateEffectControl.NoMagic,CandidateEffectControl.NoKungfu);
                await JourneyDrinkIfNeeded(uses);
                await JourneyMove(JourneyPosition(target),"journey-scene-combat");
                var skill=learned[round%learned.Length]; var before=partyTargetHp.GetValueOrDefault(target);
                var receipt=await ProbeWhipSkill(skill,[target],round+1,3500);
                if(await JourneyRecoverNativeControlRace(receipt)) continue;
                Require(!receipt.Rejected,"Actual scene teaching skill rejected: "+skill.SkillId);
                Console.WriteLine($"Journey scene combat skill={skill.SkillId},biology={producer.BiologyClientId},HP={before}->{partyTargetHp.GetValueOrDefault(target)},ownHP={BossOwnHp}.");
            }
            Require(journeyProgress.GetValueOrDefault(mission.Id)==QuestStatus.Ready || partyTargetHp.GetValueOrDefault(target)==0,
                "Natural scene combat budget ended without the canonical task result.");
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="scene-checkbuff-natural-producer",Mission=mission.Id,
                Map=map,Producer=producer.BiologyClientId,Placement=producer.ClientId,Actor=target,ExpectedEffect=effect,
                TargetHp=partyTargetHp.GetValueOrDefault(target),OwnHp=BossOwnHp });
        }
    }
}
