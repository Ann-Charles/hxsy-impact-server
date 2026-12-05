using Impact.Server.Domain;

internal static partial class SharedSceneMonsterSkillTests
{
    private static void VerifyStageSchedule()
    {
        SceneMonsterSkillPhase[] phases = [new(90, 50, 1, 10, [2, 3]), new(50, 30, 4, 10, [5, 6]), new(20, 0, 7, 10, [])];
        Require(CandidateMonsterSkillSchedule.SelectPhase(phases, 91) == -1
            && CandidateMonsterSkillSchedule.SelectPhase(phases, 90) == 0
            && CandidateMonsterSkillSchedule.SelectPhase(phases, 50) == 1
            && CandidateMonsterSkillSchedule.SelectPhase(phases, 20) == 2, "Stage priority/equality or absent first phase changed.");
        Require(CandidateMonsterSkillSchedule.SelectBattle(phases, 1, 29, _ => true) == 4
            && CandidateMonsterSkillSchedule.SelectBattle(phases, 1, 30, _ => true) == 1
            && CandidateMonsterSkillSchedule.SelectBattle(phases, 1, 50, _ => true) is null
            && CandidateMonsterSkillSchedule.SelectBattle(phases, 2, 0, _ => true) == 4,
            "Battle fallback must reuse one strict 0..99 roll and reject zero chance.");
        var schedule = new CandidateMonsterSkillSchedule();
        Require(schedule.TakeTimed(phases, 0, TimeSpan.FromSeconds(10), _ => true) is null
            && schedule.TakeTimed(phases, 0, TimeSpan.FromSeconds(11), _ => true) == 2,
            "Timed refill must use strict whole-second deadline.");
        // Caller may reject head2 for cooldown/range; next decision still consumes3.
        Require(schedule.TakeTimed(phases, 0, TimeSpan.FromSeconds(11.1), _ => true) == 3,
            "An uncastable defined timed head retained the queue.");
        // One incarnation has one queue bound to one phase; no cross-phase tail survives.
        Require(schedule.TakeTimed(phases, 1, TimeSpan.FromSeconds(12), _ => true) == 5
            && schedule.TakeTimed(phases, 0, TimeSpan.FromSeconds(12.1), _ => true) is null,
            "Stage transition restored a stale queue from another phase.");
        SceneMonsterSkillPhase[] zero = [new(100, 0, 0, 0, [8])];
        var immediate = new CandidateMonsterSkillSchedule();
        Require(immediate.TakeTimed(zero, 0, TimeSpan.Zero, _ => true) is null
            && immediate.TakeTimed(zero, 0, TimeSpan.FromSeconds(1), _ => true) == 8,
            "Zero interval was treated as disabled.");
        immediate.ClearQueue();
        Require(immediate.TakeTimed(zero, 0, TimeSpan.FromSeconds(1), _ => true) is null,
            "Queue cancellation reset this incarnation's phase clock.");
        var grouped = new CandidateMonsterSkillSchedule();
        Require(grouped.TakeTimedSelection(phases, 0, TimeSpan.FromSeconds(11), _ => false) is null
            && grouped.TakeTimedSelection(phases, 0, TimeSpan.FromSeconds(12), _ => true) is { SkillId: 3, Phase: 0, Refilled: true }
            && grouped.TakeTimedSelection(phases, 0, TimeSpan.FromSeconds(22), _ => true) is null,
            "Invalid head repeated or the first defined tail failed to activate one refill clock/shout.");

        SceneMonsterSkillPhase[] slow = [new(100, 100, 11, 8, [12, 13, 14])];
        var draining = new CandidateMonsterSkillSchedule();
        Require(draining.TakeTimedSelection(slow, 0, TimeSpan.FromSeconds(9), _ => true) is { SkillId: 12, Refilled: true }
            && draining.TakeTimedSelection(slow, 0, TimeSpan.FromSeconds(19), _ => true) is { SkillId: 13, Refilled: false }
            && draining.TakeTimedSelection(slow, 0, TimeSpan.FromSeconds(29), _ => true) is { SkillId: 14, Refilled: false }
            && draining.TakeTimedSelection(slow, 0, TimeSpan.FromSeconds(30), _ => true) is { SkillId: 12, Refilled: true },
            "A delayed decision replaced a valid vector suffix or prevented a completed vector refill.");
        draining.ObservePhase(-1);
        Require(draining.TakeTimed(slow, 0, TimeSpan.FromSeconds(31), _ => true) is null,
            "An absent phase retained its prior queued suffix or reset the phase clock.");
        Require(draining.TakeTimed(slow, 0, TimeSpan.FromSeconds(39), _ => true) == 12,
            "A cleared phase failed its next strict refill deadline.");
        draining.ClearQueue();
        Require(draining.TakeTimed(slow, 0, TimeSpan.FromSeconds(40), _ => true) is null
            && new CandidateMonsterSkillSchedule().TakeTimed(slow, 0, TimeSpan.FromSeconds(9), _ => true) == 12,
            "Clear/death reused a tail or a new incarnation inherited the old phase clock.");
        SceneMonsterSkillPhase[] repeats = [new(100, 0, 0, 0, [21, 21])];
        var duplicate = new CandidateMonsterSkillSchedule();
        Require(duplicate.TakeTimed(repeats, 0, TimeSpan.FromSeconds(1), _ => true) == 21
            && duplicate.TakeTimedSelection(repeats, 0, TimeSpan.FromSeconds(2), _ => true) is { SkillId: 21, Refilled: false },
            "A repeated source vector occurrence was deduplicated or overwritten.");
        Require(CandidateMonsterSkillSchedule.SelectBattleSelection(phases, 1, 30, _ => true) is { SkillId: 1, Phase: 0 },
            "Fallback skill lost its own dialogue group.");
        Require(grouped.TryStageShout(0) && !grouped.TryStageShout(0) && grouped.TryStageShout(1),
            "Stage shout repeated or blocked another phase.");
        Require(!grouped.TryQueueStageEffect(0, alreadyActive: true)
            && grouped.TryQueueStageEffect(0, alreadyActive: false) && !grouped.TryQueueStageEffect(0, false)
            && grouped.IsStageEffectPending(0), "Existing enchant or retry queued a duplicate stage effect.");
        grouped.CompleteStageEffect(0, committed: true);
        grouped.ClearQueue();
        Require(!grouped.TryStageShout(0) && !grouped.TryQueueStageEffect(0, false)
            && !grouped.IsStageEffectPending(0) && new CandidateMonsterSkillSchedule().TryStageShout(0),
            "Return reset a completed stage or a new incarnation inherited it.");
    }
}
