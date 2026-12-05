using Impact.Server.Domain.Quests;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private async Task JourneyRetakeRequested(IReadOnlyList<QuestDefinition> chain,IReadOnlyList<uint> verifiedMissingBuffTasks)
        {
            var legacy=Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_RETAKE_MISSION");
            Environment.SetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_RETAKE_MISSION",null);
            if(!string.IsNullOrWhiteSpace(legacy))
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="legacy-retake-request-not-replayed",Requested=legacy });
            if(verifiedMissingBuffTasks.Count==0) return;
            Require(verifiedMissingBuffTasks.Count==1,"Several resumed Buff tasks are missing their sources; no implicit retake order selected.");
            var mission=verifiedMissingBuffTasks[0];
            var definition=chain.Single(q=>q.Id==mission);
            if(journeyProgress.GetValueOrDefault(mission) is QuestStatus.Ready or QuestStatus.Completed
                || definition.Scripts[QuestPhase.Objective].Instructions.Select(JourneyBuffGoal)
                    .Any(state=>!state.Known || state.Satisfied || state.Actual!=0))
            {
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="missing-buff-retake-cancelled-by-native-state",Mission=mission });
                return;
            }
            Require(journeyProgress.TryGetValue(mission,out var status) && status==QuestStatus.Active,
                "Ordinary missing-Buff retake requires the original observed Active task.");
            await JourneyOperation(mission,5,(QuestStatus)0);
            Require(!journeyProgress.ContainsKey(mission),"Native abandon receipt did not remove the task from the observed active list.");
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="normal-native-task-abandon",Mission=mission,
                Previous=QuestStatus.Active.ToString(),Map=map,RewardPolicy="existing rewards retained; all required positive Buff sources were actually absent" });
            Console.WriteLine($"Journey normally abandoned {mission}; reaccept will use its canonical NPC and actual prerequisites.");
        }
    }
}
