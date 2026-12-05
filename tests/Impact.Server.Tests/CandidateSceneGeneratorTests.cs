using Impact.Server.Domain;

internal static class CandidateSceneGeneratorTests
{
    public static Task Run()
    {
        VerifyInitialBulkAndTickets();
        VerifyDeathTimingAndLateDispatch();
        VerifySuspendAndFullResume();
        VerifyCapacityAndFailures();
        VerifyZeroIntervalAndAtomicCallback();
        VerifyInputAndClock();
        VerifyRandomPointPopulation();
        return Task.CompletedTask;
    }

    private static void VerifyRandomPointPopulation()
    {
        var choices = new Queue<int>([1, 1, 0, 1]);
        var generator = new CandidateSceneGenerator(new(3, 5, true, [Slot(0), Slot(7)])
            { BirthPointMode = 2 }, TimeSpan.Zero, count => { Require(count == 2, "Wrong random bound."); return choices.Dequeue(); });
        var first = generator.Advance(TimeSpan.Zero, _ => true).Single();
        Require(first.SourceSlot == 7 && generator.State.CurrentAmount == 1
            && generator.State.NextDueAt == TimeSpan.FromSeconds(5), "Mode2 incorrectly bulk-filled at initialization.");
        Require(generator.Advance(TimeSpan.FromSeconds(4), _ => true).Count == 0, "Random generator ran early.");
        var second = generator.Advance(TimeSpan.FromSeconds(5), _ => true).Single();
        Require(second.SourceSlot == 7 && generator.State.PointCounts.SequenceEqual([0, 2]),
            "Random birth refused an occupied source point.");
        var third = generator.Advance(TimeSpan.FromSeconds(30), _ => true).Single();
        Require(third.SourceSlot == 0 && generator.State is { CurrentAmount: 3, NextDueAt: null },
            "Mode2 lost capacity above point count or caught up old timers.");
        Require(generator.Complete(first, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(30))
            && !generator.Complete(first, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(30))
            && generator.State.PointCounts.SequenceEqual([1, 1]), "Random slot death release was not exact once.");
        generator.Suspend(); generator.Resume(TimeSpan.FromSeconds(31));
        Require(generator.Advance(TimeSpan.FromSeconds(31), _ => false).Count == 0
            && generator.State.CurrentAmount == 2 && generator.State.PointCounts.SequenceEqual([1, 1])
            && generator.State.NextDueAt == TimeSpan.FromSeconds(36), "Random birth failure leaked a reservation or resume bulk-filled.");
        var zero = new CandidateSceneGenerator(new(2, 0, true, [Slot(4)]) { BirthPointMode = 2 }, TimeSpan.Zero, _ => 0);
        Require(zero.Advance(TimeSpan.Zero, _ => true).Count == 1
            && zero.Advance(TimeSpan.Zero, _ => true).Count == 0
            && zero.Advance(TimeSpan.FromSeconds(1), _ => true).Count == 1,
            "Mode2 ignored the repeat-event zero-interval floor.");
    }

    private static void VerifyInitialBulkAndTickets()
    {
        var slots = new[] { Slot(0), Slot(4), Slot(7) };
        // Repeated XY are independent source slots and must not be deduplicated.
        var generator = new CandidateSceneGenerator(new(3, 6, true, slots), TimeSpan.Zero);
        slots[1] = Slot(15);
        var before = generator.State;
        Require(before.CurrentAmount == 0 && before.Enabled && before.NextDueAt == TimeSpan.Zero
            && before.Cursor == 0 && before.BulkPending && before.PointCounts.All(count => count == 0),
            "Initial mode3 state lost its zero counts, immediate arm or one-shot bulk flag.");
        var requests = new List<SceneGeneratorBirthRequest>();
        var tickets = generator.Advance(TimeSpan.Zero, request => { requests.Add(request); return true; });
        Require(tickets.Select(ticket => ticket.SlotIndex).SequenceEqual([1, 2, 0])
            && tickets.Select(ticket => ticket.SourceSlot).SequenceEqual([4, 7, 0])
            && tickets.Select(ticket => ticket.Sequence).SequenceEqual([1L, 2L, 3L])
            && tickets.Select(ticket => ticket.GeneratorIncarnation).Distinct().Single() != Guid.Empty,
            "Bulk selection confused compressed indices with original source identity.");
        Require(requests.All(request => request.Slot.Position == new ScenePoint(100, 100))
            && generator.State is { CurrentAmount: 3, NextDueAt: null, BulkPending: false, Cursor: 0 }
            && generator.State.PointCounts.SequenceEqual([1, 1, 1]),
            "Full population retained a repeat event or repeated positions lost distinct occupancy.");
        Require(generator.Advance(TimeSpan.FromDays(1), _ => throw new Exception("Full event executed.")).Count == 0,
            "A full generator kept dispatching empty repeat events.");
        Require(before.PointCounts.All(count => count == 0) && before.CurrentAmount == 0,
            "A returned state snapshot mutated after births.");
        Expect<NotSupportedException>(() => ((IList<int>)generator.State.PointCounts)[0] = 7);
    }

    private static void VerifyDeathTimingAndLateDispatch()
    {
        var generator = Generator(3, 6);
        var tickets = generator.Advance(TimeSpan.Zero, _ => true);
        // Caller releases at actual death phase0 execution, never at HP0/AOI removal.
        Require(generator.Complete(tickets[0], SceneGeneratorCompletionReason.Death, TimeSpan.FromMilliseconds(500)),
            "The first generation-owned death ticket was rejected.");
        var firstDue = TimeSpan.FromMilliseconds(6500);
        Require(generator.State.NextDueAt == firstDue && generator.State.CurrentAmount == 2,
            "A full population death did not arm actual report time plus reborn seconds.");
        Require(generator.Complete(tickets[1], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2))
            && generator.State.NextDueAt == firstDue && generator.State.CurrentAmount == 1,
            "A second death postponed an already scheduled population event.");
        Require(!generator.Complete(tickets[0], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2))
            && !generator.Complete(tickets[2] with { SlotIndex = 16 }, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2))
            && !generator.Complete(tickets[2] with { SourceSlot = 15 }, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2)),
            "Duplicate or altered tickets released another occupied slot.");
        var other = Generator(3, 6);
        other.Advance(TimeSpan.Zero, _ => true);
        Require(!other.Complete(tickets[2], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2)),
            "A ticket from another generator instance released same-numbered local births.");
        var calls = 0;
        var replacement = generator.Advance(TimeSpan.FromSeconds(100), _ => { calls++; return true; });
        Require(calls == 1 && replacement.Single().SlotIndex == 1
            && generator.State is { CurrentAmount: 2, NoPointCount: 0 }
            && generator.State.NextDueAt == TimeSpan.FromSeconds(106),
            "Late ordinary refill replayed historical deadlines or reused initial bulk mode.");
        Require(generator.Advance(TimeSpan.FromSeconds(100), _ => throw new Exception("Same-clock event repeated.")).Count == 0,
            "One deadline executed twice at the same clock.");
        generator.Advance(TimeSpan.FromSeconds(106), _ => true);
        Require(generator.State is { CurrentAmount: 3, NextDueAt: null }, "Refilling to capacity failed to cancel the event.");
    }

    private static void VerifySuspendAndFullResume()
    {
        var generator = Generator(3, 6);
        var tickets = generator.Advance(TimeSpan.Zero, _ => true);
        generator.Suspend();
        generator.Resume(TimeSpan.FromSeconds(1));
        Require(generator.State is { CurrentAmount: 3, Enabled: false, NextDueAt: null, BulkPending: true }
            && generator.State.PointCounts.SequenceEqual([1, 1, 1]),
            "Resume at full capacity re-enabled a suspended generator or cleared its actors.");
        generator.Complete(tickets[0], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2));
        generator.Complete(tickets[1], SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2));
        Require(generator.State is { CurrentAmount: 1, Enabled: false, NextDueAt: null },
            "A death report restarted a suspended generator.");
        generator.Resume(TimeSpan.FromSeconds(3));
        var born = generator.Advance(TimeSpan.FromSeconds(3), _ => true);
        Require(born.Count == 2 && generator.State is { CurrentAmount: 3, Enabled: true, NextDueAt: null, BulkPending: false },
            "SetSuspend/Resume did not preserve and consume the one-shot refill flag.");
        var inactive = new CandidateSceneGenerator(new(1, 6, false, [Slot(0)]), TimeSpan.Zero);
        Require(inactive.Advance(TimeSpan.Zero, _ => throw new Exception("Inactive source spawned.")).Count == 0,
            "An initially disabled source acquired a birth event.");
        inactive.Resume(TimeSpan.Zero);
        Require(inactive.Advance(TimeSpan.Zero, _ => true).Count == 1, "Explicit resume could not enable an inactive source.");
    }

    private static void VerifyCapacityAndFailures()
    {
        var capacity = new CandidateSceneGenerator(new(3, 6, true, [Slot(0), Slot(1)]), TimeSpan.Zero);
        Require(capacity.Advance(TimeSpan.Zero, _ => true).Count == 2
            && capacity.State is { CurrentAmount: 2, NextDueAt: null, NoPointCount: 0, Enabled: true },
            "Mode3 exceeded free slots or treated no free slot as a reason1 location failure.");
        var failures = Generator(1, 0);
        SceneGeneratorTicket failed = default;
        for (var second = 0; second < 20; second++)
        {
            Require(failures.Advance(TimeSpan.FromSeconds(second), request =>
            {
                failed = request.Ticket;
                Require(failures.State.CurrentAmount == 1 && failures.State.PointCounts[0] == 1,
                    "The callback did not observe its pending count reservation.");
                return false;
            }).Count == 0, "A failed local birth was returned as a live actor.");
        }
        Require(failures.State is { CurrentAmount: 0, NoPointCount: 20, Enabled: true }
            && failures.State.NextDueAt == TimeSpan.FromSeconds(20)
            && !failures.Complete(failed, SceneGeneratorCompletionReason.BirthFailure, TimeSpan.FromSeconds(19)),
            "Failure release lost the cutoff count or allowed its ticket to complete twice.");
        failures.Advance(TimeSpan.FromSeconds(20), _ => throw new Exception("A 21st failure attempt ran."));
        Require(failures.State.NextDueAt is null && failures.State.Enabled && failures.State.NoPointCount == 20,
            "Born's 20-failure cutoff cleared enabled or kept an active retry event.");
        failures.Resume(TimeSpan.FromSeconds(21));
        Require(failures.State.NoPointCount == 0 && failures.Advance(TimeSpan.FromSeconds(21), _ => true).Count == 1,
            "Resume did not clear location failures and restart the halted generator.");
    }

    private static void VerifyZeroIntervalAndAtomicCallback()
    {
        var generator = Generator(1, 0);
        var original = generator.Advance(TimeSpan.Zero, _ => true).Single();
        generator.Complete(original, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(2));
        Require(generator.State.NextDueAt == TimeSpan.FromSeconds(2), "OneDie's first zero interval arm was rounded to 1s.");
        generator.Advance(TimeSpan.FromSeconds(2), _ => false);
        Require(generator.State.NextDueAt == TimeSpan.FromSeconds(3), "A repeating zero interval could busy loop at the same clock.");
        Expect<ApplicationException>(() => generator.Advance(TimeSpan.FromSeconds(3), _ => throw new ApplicationException("No actor committed.")));
        Require(generator.State is { CurrentAmount: 0, NoPointCount: 2 }
            && generator.State.PointCounts.Single() == 0 && generator.State.NextDueAt == TimeSpan.FromSeconds(4),
            "A failed atomic callback leaked its pending reservation or left no retry.");
        var born = generator.Advance(TimeSpan.FromSeconds(4), _ =>
        {
            Expect<InvalidOperationException>(() => generator.Resume(TimeSpan.FromSeconds(4)));
            Expect<InvalidOperationException>(generator.Suspend);
            Expect<InvalidOperationException>(() => generator.Advance(TimeSpan.FromSeconds(4), _ => true));
            return true;
        }).Single();
        Require(generator.Complete(born, SceneGeneratorCompletionReason.Death, TimeSpan.FromSeconds(5))
            && generator.State.NoPointCount == 0, "Ordinary death did not clear consecutive location failures.");
    }

    private static void VerifyInputAndClock()
    {
        foreach (var amount in new[] { 0, -1, short.MaxValue + 1 })
            Expect<ArgumentOutOfRangeException>(() => new CandidateSceneGenerator(new(amount, 0, true, [Slot(0)]), TimeSpan.Zero));
        Expect<ArgumentOutOfRangeException>(() => new CandidateSceneGenerator(new(1, -1, true, [Slot(0)]), TimeSpan.Zero));
        Expect<ArgumentOutOfRangeException>(() => new CandidateSceneGenerator(new(1, 0, true, [Slot(0)]), TimeSpan.FromTicks(-1)));
        Expect<ArgumentException>(() => new CandidateSceneGenerator(new(1, 0, true, []), TimeSpan.Zero));
        Expect<ArgumentException>(() => new CandidateSceneGenerator(new(1, 0, true, [Slot(0), Slot(0)]), TimeSpan.Zero));
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1, 4096, 65536 })
            Expect<ArgumentException>(() => new CandidateSceneGenerator(new(1, 0, true, [new(0, new(invalid, 1))]), TimeSpan.Zero));
        var generator = Generator(1, 6);
        generator.Advance(TimeSpan.FromSeconds(5), _ => true);
        var before = generator.State;
        Expect<ArgumentOutOfRangeException>(() => generator.Resume(TimeSpan.FromSeconds(4)));
        Expect<ArgumentOutOfRangeException>(() => generator.Advance(TimeSpan.MaxValue, _ => true));
        Expect<ArgumentOutOfRangeException>(() => generator.Complete(default, (SceneGeneratorCompletionReason)2, TimeSpan.FromSeconds(5)));
        Require(generator.State.CurrentAmount == before.CurrentAmount && generator.State.NextDueAt == before.NextDueAt,
            "An invalid clock or completion changed population state.");
    }

    private static CandidateSceneGenerator Generator(int max, int seconds) => new(
        new(max, seconds, true, Enumerable.Range(0, max).Select(Slot).ToArray()), TimeSpan.Zero);
    private static SceneGeneratorSlot Slot(int sourceSlot) => new(sourceSlot, new(100, 100));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
