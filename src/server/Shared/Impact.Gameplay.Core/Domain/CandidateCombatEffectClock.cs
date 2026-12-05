namespace Impact.Server.Domain;

public sealed record CandidateEffectClockDispatch(Guid InstanceId, Guid Generation,
    TimeSpan ScheduledAt, bool ExecutePeriodic, bool Final, int RemainingBudgetTenths);

// V15 CalculerNextTime B46B60 / OnExecuteCommands B51160 candidate policy.
// This clock accepts an explicitly qualified instance period (-1 or >0),
// not an unqualified raw current source value. The adapter executes commands
// before completing the final dispatch and settling lifecycle/end transitions.
// The separately qualified inherited-child branch is a current local policy:
// an exact finite source deadline stays fixed through delayed dispatches.
public sealed class CandidateCombatEffectClock
{
    private sealed record Schedule(Guid Generation, int PeriodTenths, int BudgetTenths,
        TimeSpan? Due, bool Pending, TimeSpan? FixedDeadline);
    private readonly Dictionary<Guid, Schedule> schedules = new();
    private TimeSpan lastNow;

    internal CandidateCombatEffectClock Fork()
    {
        var copy = new CandidateCombatEffectClock { lastNow = lastNow };
        foreach (var pair in schedules) copy.schedules.Add(pair.Key, pair.Value);
        return copy;
    }

    // Time observations without a due dispatch do not change effect state.
    internal bool SameSchedule(CandidateCombatEffectClock other)
        => schedules.Count == other.schedules.Count
            && schedules.All(p => other.schedules.TryGetValue(p.Key, out var value) && value == p.Value);

    public TimeSpan? NextAt => schedules.Values.Where(s => !s.Pending && s.Due.HasValue)
        .Select(s => s.Due).Min();

    internal IReadOnlyList<Guid> DueInstances(TimeSpan now) => schedules.Where(pair => !pair.Value.Pending
        && pair.Value.Due is { } due && due <= now).Select(pair => pair.Key).ToArray();

    public void Set(Guid instanceId, int durationTenths, int qualifiedPeriodTenths, TimeSpan now,
        TimeSpan? fixedDeadline = null)
    {
        ValidateTime(now);
        if (instanceId == Guid.Empty) throw new ArgumentException("An effect instance identity is required.");
        if (durationTenths == -1) throw new ArgumentOutOfRangeException(nameof(durationTenths),
            "Direct commands do not own a clock instance.");
        if (qualifiedPeriodTenths != -1 && qualifiedPeriodTenths is <= 0 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(qualifiedPeriodTenths));
        if (fixedDeadline is { } deadline && (durationTenths <= 0 || deadline <= now
            || deadline - now != Tenths(durationTenths)))
            throw new ArgumentOutOfRangeException(nameof(fixedDeadline), "An inherited clock requires its exact resolved finite deadline.");
        schedules[instanceId] = Calculate(new(Guid.NewGuid(), qualifiedPeriodTenths, durationTenths,
            null, false, fixedDeadline), now);
    }

    // Detach due instances before commands can create/remove/refresh effects.
    // No next event is queued until Complete; delayed dispatch does not catch
    // up a periodic instance multiple times in one scene advance.
    public IReadOnlyList<CandidateEffectClockDispatch> TakeDue(TimeSpan now)
    {
        ValidateTime(now);
        var events = new List<CandidateEffectClockDispatch>();
        foreach (var pair in schedules.Where(p => !p.Value.Pending && p.Value.Due is { } due && due <= now)
            .OrderBy(p => p.Value.Due).ThenBy(p => p.Key).ToArray())
        {
            var current = pair.Value;
            schedules[pair.Key] = current with { Pending = true };
            var final = current.FixedDeadline is { } deadline
                ? now >= deadline || current.Due!.Value >= deadline
                : current.PeriodTenths == -1 || current.BudgetTenths == 0;
            events.Add(new(pair.Key, current.Generation, current.Due!.Value,
                current.PeriodTenths != -1, final, current.BudgetTenths));
        }
        return events.AsReadOnly();
    }

    // Command failure, removal, refresh and ID reuse cannot requeue an old
    // generation. Return false for an already settled or stale dispatch.
    // The scene adapter must also check IsCurrent before executing a detached
    // command: a preceding command may have removed another due instance.
    public bool IsCurrent(CandidateEffectClockDispatch dispatch)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        return schedules.TryGetValue(dispatch.InstanceId, out var current) && current.Pending
            && current.Generation == dispatch.Generation && current.Due == dispatch.ScheduledAt;
    }

    public bool Complete(CandidateEffectClockDispatch dispatch, TimeSpan now, bool keepActive)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        ValidateTime(now);
        if (!IsCurrent(dispatch)) return false;
        var current = schedules[dispatch.InstanceId];
        if (keepActive && current.PeriodTenths != -1 && current.BudgetTenths != 0
            && (current.FixedDeadline is not { } deadline || now < deadline))
            schedules[dispatch.InstanceId] = Calculate(current with { Pending = false }, now);
        else schedules.Remove(dispatch.InstanceId);
        return true;
    }

    public bool Remove(Guid instanceId) => schedules.Remove(instanceId);

    internal TimeSpan? Deadline(Guid instanceId)
    {
        var schedule = schedules[instanceId];
        if (schedule.FixedDeadline is { } deadline) return deadline;
        return schedule.BudgetTenths == -2 ? null : schedule.PeriodTenths == -1
            ? schedule.Due : schedule.Due + Tenths(schedule.BudgetTenths);
    }

    // Set/refresh owns a new generation; ordinary settlement and detached
    // forks retain it even when the current late-dispatch deadline moves.
    internal Guid? ReadGeneration(Guid instanceId)
        => schedules.TryGetValue(instanceId, out var schedule) ? schedule.Generation : null;

    private static Schedule Calculate(Schedule schedule, TimeSpan now)
    {
        if (schedule.FixedDeadline is { } deadline)
        {
            if (schedule.PeriodTenths == -1) return schedule with { Due = deadline };
            // A source-bound child may delay its next real payment, but never
            // move the source's absolute end. The last interval can be partial;
            // a late observation still emits only one final dispatch.
            var remaining = deadline - now;
            var period = Tenths(schedule.PeriodTenths);
            var due = remaining <= TimeSpan.Zero ? deadline : now + (remaining < period ? remaining : period);
            var afterDue = (deadline - due).Ticks;
            var tenth = TimeSpan.TicksPerMillisecond * 100L;
            var budget = checked((int)(afterDue / tenth + (afterDue % tenth == 0 ? 0 : 1)));
            return schedule with { Due = due, BudgetTenths = budget };
        }
        if (schedule.PeriodTenths == -1)
            return schedule with { Due = schedule.BudgetTenths == -2 ? null : now + Tenths(schedule.BudgetTenths) };
        var delay = schedule.BudgetTenths == -2 ? schedule.PeriodTenths
            : Math.Min(schedule.BudgetTenths, schedule.PeriodTenths);
        return schedule with
        {
            Due = now + Tenths(delay),
            BudgetTenths = schedule.BudgetTenths == -2 ? -2 : schedule.BudgetTenths - delay
        };
    }

    private static TimeSpan Tenths(int value) => TimeSpan.FromMilliseconds(value * 100L);
    private void ValidateTime(TimeSpan now)
    {
        if (now < lastNow) throw new ArgumentOutOfRangeException(nameof(now), "Effect time must be monotonic.");
        lastNow = now;
    }
}
