namespace Impact.Server.Domain;

// V15 Zone A72D50/A76180/A763A0 control flow applied to qualified current data.
// The monotonic scene age replaces wall-clock seconds; no Impact server algorithm is claimed.
// Current native163 exposed suffix starvation under slow action recovery.
// The local timed-vector policy now drains one exact phase queue before refill.
public sealed class CandidateMonsterSkillSchedule
{
    private readonly Queue<ushort> pending = new();
    private int pendingPhase = -1;
    private bool refillAwaitingDefinedHead;
    private readonly long[] lastRefillSeconds = new long[3];
    private readonly bool[] stageShouted = new bool[3];
    // 0=eligible, 1=queued, 2=committed, 3=diagnosed permanent failure.
    private readonly byte[] stageEffects = new byte[3];

    public bool TryStageShout(int phase)
    {
        if (phase is < 0 or > 2 || stageShouted[phase]) return false;
        stageShouted[phase] = true;
        return true;
    }
    public bool TryQueueStageEffect(int phase, bool alreadyActive)
    {
        if (phase is < 0 or > 2 || alreadyActive || stageEffects[phase] != 0) return false;
        stageEffects[phase] = 1;
        return true;
    }
    public void CompleteStageEffect(int phase, bool committed)
    {
        if (phase is < 0 or > 2 || stageEffects[phase] != 1) throw new InvalidOperationException("AI stage effect is not pending.");
        stageEffects[phase] = committed ? (byte)2 : (byte)3;
    }
    public bool IsStageEffectPending(int phase) => phase is >= 0 and <= 2 && stageEffects[phase] == 1;
    public bool CanQueueStageEffect(int phase) => phase is >= 0 and <= 2 && stageEffects[phase] == 0;

    public static int SelectPhase(IReadOnlyList<SceneMonsterSkillPhase> phases, float hpPercent)
    {
        if (!float.IsFinite(hpPercent) || hpPercent < 0 || hpPercent > 100) return -1;
        for (var i = Math.Min(2, phases.Count - 1); i >= 0; i--)
            if (phases[i].HpThreshold >= hpPercent) return i;
        return -1;
    }

    public ushort? TakeTimed(IReadOnlyList<SceneMonsterSkillPhase> phases, int phase, TimeSpan age,
        Func<ushort, bool> hasDefinition)
        => TakeTimedSelection(phases, phase, age, hasDefinition)?.SkillId;

    public CandidateMonsterSkillSelection? TakeTimedSelection(IReadOnlyList<SceneMonsterSkillPhase> phases, int phase, TimeSpan age,
        Func<ushort, bool> hasDefinition)
    {
        if (age < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(age));
        ObservePhase(phase);
        if (phase is < 0 or > 2 || phase >= phases.Count) { ClearQueue(); return null; }
        var current = phases[phase];
        if (current.TimedSkills.Count == 0) { ClearQueue(); return null; }
        var seconds = age.Ticks / TimeSpan.TicksPerSecond;
        // Cooldown, an action or participant reservation may keep the caller
        // away longer than the interval. Never replace its still-valid suffix.
        if (pending.Count == 0 && seconds > lastRefillSeconds[phase] + current.TimingSeconds)
        {
            foreach (var id in current.TimedSkills) pending.Enqueue(id);
            refillAwaitingDefinedHead = true;
        }
        // Preserve head consumption before definition/cast admission. A defined but
        // cooling/unexecutable skill must not block every later queued skill.
        if (!pending.TryDequeue(out var selected) || !hasDefinition(selected)) return null;
        // A missing head does not start the phase clock or repeat a shout.
        // The first defined selection activates this batch exactly once, even
        // when earlier source entries were consumed with no definition.
        var refill = refillAwaitingDefinedHead;
        if (refill) { lastRefillSeconds[phase] = seconds; refillAwaitingDefinedHead = false; }
        return new(selected, phase, refill);
    }

    // A phase with no admissible stage may return before TakeTimedSelection.
    // Observe it explicitly so returning to an old phase cannot revive its tail.
    public void ObservePhase(int phase)
    {
        if (phase is < 0 or > 2) phase = -1;
        if (phase == pendingPhase) return;
        ClearQueue();
        pendingPhase = phase;
    }

    public static ushort? SelectBattle(IReadOnlyList<SceneMonsterSkillPhase> phases, int phase, int draw,
        Func<ushort, bool> admitted)
        => SelectBattleSelection(phases, phase, draw, admitted)?.SkillId;

    public static CandidateMonsterSkillSelection? SelectBattleSelection(IReadOnlyList<SceneMonsterSkillPhase> phases, int phase, int draw,
        Func<ushort, bool> admitted)
    {
        if (draw is < 0 or >= 100) throw new ArgumentOutOfRangeException(nameof(draw));
        if (phase is < 0 or > 2 || phase >= phases.Count) return null;
        for (var i = phase; i >= 0; i--)
            if (draw < phases[i].BattleChance && admitted(phases[i].BattleSkillId)) return new(phases[i].BattleSkillId, i, false);
        return null;
    }

    // Return/death cancels pending work; phase clocks belong to this incarnation.
    public void ClearQueue()
    {
        pending.Clear();
        pendingPhase = -1;
        refillAwaitingDefinedHead = false;
    }
}

public sealed record CandidateMonsterSkillSelection(ushort SkillId, int Phase, bool Refilled);
