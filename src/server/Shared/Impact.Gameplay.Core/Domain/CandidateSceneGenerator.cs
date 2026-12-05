namespace Impact.Server.Domain;

// Position is the current source center. RangeRaw is retained for a future
// collision-qualified scatter consumer; local births explicitly use the center.
public sealed record SceneGeneratorSlot(int SourceSlot, ScenePoint Position, float RangeRaw = 0);
public sealed record SceneGeneratorProfile(
    int MaxAmount,
    int RebornSeconds,
    bool InitiallyEnabled,
    IReadOnlyList<SceneGeneratorSlot> Slots)
{ public int BirthPointMode { get; init; } = 3; }
public readonly record struct SceneGeneratorTicket(
    Guid GeneratorIncarnation,
    long Sequence,
    int SlotIndex,
    int SourceSlot);
public sealed record SceneGeneratorBirthRequest(SceneGeneratorTicket Ticket, SceneGeneratorSlot Slot);
public enum SceneGeneratorCompletionReason { Death, BirthFailure }
public sealed record SceneGeneratorState(
    int CurrentAmount,
    bool Enabled,
    TimeSpan? NextDueAt,
    IReadOnlyList<int> PointCounts,
    int Cursor,
    int NoPointCount,
    bool BulkPending);

// V15 Mission mode2 random points / mode3 free points, synchronous local births.
// Current data qualification, collision, actors, scripts and networking belong
// to the caller. Tickets add local exactly-once protection absent in old reports.
public sealed class CandidateSceneGenerator
{
    private readonly SceneGeneratorProfile profile;
    private readonly Guid incarnation = Guid.NewGuid();
    private readonly Dictionary<long, SceneGeneratorTicket> outstanding = [];
    private readonly int[] pointCounts;
    private readonly Func<int, int> choosePoint;
    private int currentAmount;
    private int cursor;
    private int noPointCount;
    private bool enabled;
    private bool bulkPending = true;
    private bool advancing;
    private long sequence;
    private TimeSpan lastNow;
    private TimeSpan? nextDueAt;

    public CandidateSceneGenerator(SceneGeneratorProfile profile, TimeSpan initializedAt, Func<int, int>? choosePoint = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.MaxAmount is <= 0 or > short.MaxValue || profile.RebornSeconds < 0 || profile.BirthPointMode is not (2 or 3))
            throw new ArgumentOutOfRangeException(nameof(profile));
        if (profile.Slots is null || profile.Slots.Count is < 1 or > 16
            || profile.Slots.Any(slot => slot is null || slot.SourceSlot is < 0 or >= 16
                || !float.IsFinite(slot.Position.X) || !float.IsFinite(slot.Position.Y)
                || !float.IsFinite(slot.RangeRaw) || slot.RangeRaw < 0
                || slot.Position.X < 0 || slot.Position.Y < 0
                || slot.Position.X > ushort.MaxValue / 16f || slot.Position.Y > ushort.MaxValue / 16f)
            || profile.Slots.Select(slot => slot.SourceSlot).Distinct().Count() != profile.Slots.Count)
            throw new ArgumentException("Generation requires valid distinct source slots.", nameof(profile));
        if (initializedAt < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(initializedAt));
        this.profile = profile with { Slots = Array.AsReadOnly(profile.Slots.ToArray()) };
        this.choosePoint = choosePoint ?? Random.Shared.Next;
        pointCounts = new int[profile.Slots.Count];
        enabled = profile.InitiallyEnabled;
        lastNow = initializedAt;
        nextDueAt = enabled ? initializedAt : null;
    }

    public SceneGeneratorState State => new(currentAmount, enabled, nextDueAt,
        Array.AsReadOnly(pointCounts.ToArray()), cursor, noPointCount, bulkPending);

    // A true callback atomically created one actor and retains its ticket.
    // False/throw means no actor was created. A callback must never commit an
    // actor and then throw; the caller owns that atomic publication contract.
    // Synchronous failure releases the reservation immediately and retries from
    // actual dispatch time, with the old repeat-event zero-interval floor of 1s.
    public IReadOnlyList<SceneGeneratorTicket> Advance(TimeSpan now,
        Func<SceneGeneratorBirthRequest, bool> birth)
    {
        ArgumentNullException.ThrowIfNull(birth);
        CheckMutation(now);
        if (!enabled || nextDueAt is null || now < nextDueAt.Value) return [];
        nextDueAt = null;
        if (noPointCount > 19 || currentAmount >= profile.MaxAmount) return [];

        var budget = bulkPending && profile.BirthPointMode == 3 ? profile.MaxAmount - currentAmount : 1;
        bulkPending = false;
        var born = new List<SceneGeneratorTicket>();
        advancing = true;
        try
        {
            for (var remaining = budget; remaining > 0; remaining--)
            {
                var selected = profile.BirthPointMode == 2 ? choosePoint(pointCounts.Length) : FindEmptyPoint();
                if (profile.BirthPointMode == 2 && (selected < 0 || selected >= pointCounts.Length))
                    throw new InvalidOperationException("Random birth point is outside the qualified source vector.");
                if (selected < 0) return Array.AsReadOnly(born.ToArray());
                cursor = selected;
                var slot = profile.Slots[selected];
                var ticket = new SceneGeneratorTicket(incarnation, checked(++sequence), selected, slot.SourceSlot);
                pointCounts[selected]++;
                currentAmount++;
                outstanding.Add(ticket.Sequence, ticket);
                bool accepted;
                try { accepted = birth(new(ticket, slot)); }
                catch
                {
                    Release(ticket, SceneGeneratorCompletionReason.BirthFailure);
                    ScheduleRepeat(now);
                    throw;
                }
                if (accepted) born.Add(ticket);
                else Release(ticket, SceneGeneratorCompletionReason.BirthFailure);
                if (currentAmount >= profile.MaxAmount) break;
            }
            ScheduleRepeat(now);
            return Array.AsReadOnly(born.ToArray());
        }
        finally { advancing = false; }
    }

    public bool Complete(SceneGeneratorTicket ticket, SceneGeneratorCompletionReason reason, TimeSpan now)
    {
        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));
        CheckMutation(now);
        if (ticket.GeneratorIncarnation != incarnation
            || !outstanding.TryGetValue(ticket.Sequence, out var pending) || pending != ticket) return false;
        Release(ticket, reason);
        // OneDie never postpones an existing event. The first arm accepts zero;
        // the 1s floor applies only after a still-valid event executes.
        if (enabled && currentAmount < profile.MaxAmount && nextDueAt is null)
            nextDueAt = AddSeconds(now, profile.RebornSeconds);
        return true;
    }

    // Corresponds to the ordinary CNode.SetSuspend wrapper, which also sets
    // the one-shot bulk flag. Existing actors, reservations and cursor survive.
    public void Suspend()
    {
        CheckReentry();
        enabled = false;
        nextDueAt = null;
        bulkPending = true;
    }

    public void Resume(TimeSpan now)
    {
        CheckMutation(now);
        if (currentAmount >= profile.MaxAmount) return;
        enabled = true;
        noPointCount = 0;
        nextDueAt ??= now;
    }

    private int FindEmptyPoint()
    {
        for (var index = cursor + 1; index < pointCounts.Length; index++)
            if (pointCounts[index] == 0) return index;
        for (var index = 0; index <= cursor; index++)
            if (pointCounts[index] == 0) return index;
        return -1;
    }

    private void Release(SceneGeneratorTicket ticket, SceneGeneratorCompletionReason reason)
    {
        outstanding.Remove(ticket.Sequence);
        pointCounts[ticket.SlotIndex]--;
        currentAmount--;
        noPointCount = reason == SceneGeneratorCompletionReason.BirthFailure
            ? checked(noPointCount + 1) : 0;
    }

    private void ScheduleRepeat(TimeSpan now)
    {
        if (enabled && currentAmount < profile.MaxAmount)
            nextDueAt = AddSeconds(now, Math.Max(profile.RebornSeconds, 1));
    }

    private void CheckMutation(TimeSpan now)
    {
        CheckReentry();
        if (now < lastNow) throw new ArgumentOutOfRangeException(nameof(now), "Generator time must be monotonic.");
        // Reserve room for any arm before callbacks can publish an actor.
        if (now.Ticks > TimeSpan.MaxValue.Ticks - (long)Math.Max(profile.RebornSeconds, 1) * TimeSpan.TicksPerSecond)
            throw new ArgumentOutOfRangeException(nameof(now), "Generator deadlines must fit the local clock.");
        lastNow = now;
    }

    private void CheckReentry()
    {
        if (advancing) throw new InvalidOperationException("Generator birth callbacks cannot reenter mutation.");
    }

    private static TimeSpan AddSeconds(TimeSpan now, int seconds) =>
        new(checked(now.Ticks + checked((long)seconds * TimeSpan.TicksPerSecond)));
}
