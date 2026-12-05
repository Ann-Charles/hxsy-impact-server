using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class BuffDisplayLifecycleTests
{
    public static Task Run()
    {
        VerifyPeriodicObservation();
        VerifySourcesAndRenewal();
        VerifyLastSourceBatch();
        VerifyClockAndRecovery();
        VerifyValidationAndPublication();
        return CombatEffectBuffNotificationTests.Run();
    }

    private static readonly CombatEffectEntity Owner = new(90, Guid.NewGuid());
    private static readonly BuffDisplayTime At = BuffDisplayTime.FromUtcMilliseconds(1000, TimeSpan.FromSeconds(1));
    private static BuffDisplayState View(BuffSourceKind kind, string origin, uint source = 90, uint effect = 70000,
        bool multi = false) => new(new(kind, Owner, origin), effect, source, new(1, 0, 1, 10, 0),
            BuffClockDomain.Scene, TimeSpan.FromSeconds(5).Ticks, multi);
    private static uint Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string reason) { if (!condition) throw new Exception(reason); }

    private static void VerifyPeriodicObservation()
    {
        var lifecycle = new BuffDisplayLifecycle(); byte revision = 0;
        byte Next() => ++revision;
        var view = View(BuffSourceKind.Combat, "periodic-instance") with
            { DeadlineTicks = TimeSpan.FromSeconds(10).Ticks, Periodic = true, Generation = 12 };
        var initial = lifecycle.Prepare(BuffSourceKind.Combat, [view], new(At.UtcTicks, TimeSpan.Zero), TimeSpan.Zero, _ => true, Next);
        Require(initial.Packets.Count == 1, "Periodic registration did not publish."); initial.Commit();
        for (var tick = 1; tick <= 3; tick++)
        {
            var now = TimeSpan.FromMilliseconds(tick * 1007);
            view = view with { DeadlineTicks = TimeSpan.FromMilliseconds(10000 + tick * 7).Ticks };
            var observation = lifecycle.Prepare(BuffSourceKind.Combat, [view], new(At.UtcTicks, now), now, _ => true, Next);
            Require(observation.Packets.Count == 0 && revision == 1, "Periodic dispatch drift replayed its native add or consumed a revision.");
            observation.Commit();
        }
        var reentry = new BuffDisplayLifecycle().Prepare(BuffSourceKind.Combat, [view],
            new(At.UtcTicks, TimeSpan.FromMilliseconds(3021)), TimeSpan.Zero, _ => true, Next);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(reentry.Packets.Single().AsSpan(10)) == 70,
            "Periodic re-entry did not retain the current remaining lifetime.");
        var renewed = view with { Generation = 13, DeadlineTicks = TimeSpan.FromSeconds(15).Ticks };
        var refresh = lifecycle.Prepare(BuffSourceKind.Combat, [renewed], new(At.UtcTicks, TimeSpan.FromSeconds(4)), TimeSpan.FromSeconds(4), _ => true, Next);
        Require(refresh.Packets.Count == 1 && Id(refresh.Packets[0]) == 17501, "A real periodic renewal lost its add."); refresh.Commit();
        renewed = renewed with { Presentation = renewed.Presentation with { StackCount = 2 } };
        refresh = lifecycle.Prepare(BuffSourceKind.Combat, [renewed], new(At.UtcTicks, TimeSpan.FromSeconds(5)), TimeSpan.FromSeconds(5), _ => true, Next);
        Require(refresh.Packets.Count == 1, "A periodic stack change was suppressed."); refresh.Commit();
        var removal = lifecycle.Prepare(BuffSourceKind.Combat, [], new(At.UtcTicks, TimeSpan.FromSeconds(15)), TimeSpan.FromSeconds(15), _ => true, Next);
        Require(removal.Packets.Count == 1 && Id(removal.Packets[0]) == 28356, "Periodic expiry lost authoritative removal."); removal.Commit();
        Require(lifecycle.PrepareRefresh(TimeSpan.FromMilliseconds(15250), _ => true).Packets.Count == 1,
            "Periodic expiry lost deferred UI cleanup.");
        var nonPeriodic = view with { Periodic = false };
        lifecycle = new();
        initial = lifecycle.Prepare(BuffSourceKind.Combat, [nonPeriodic], new(At.UtcTicks, TimeSpan.Zero), TimeSpan.Zero, _ => true, Next); initial.Commit();
        refresh = lifecycle.Prepare(BuffSourceKind.Combat, [nonPeriodic with { DeadlineTicks = TimeSpan.FromSeconds(12).Ticks }],
            new(At.UtcTicks, TimeSpan.FromSeconds(1)), TimeSpan.FromSeconds(1), _ => true, Next);
        Require(refresh.Packets.Count == 1, "An ordinary duration change was suppressed.");
    }

    private static void VerifySourcesAndRenewal()
    {
        var lifecycle = new BuffDisplayLifecycle(); byte revision = 0;
        byte Next() => ++revision;
        bool Visible(CombatEffectEntity entity) => entity == Owner;
        var a = View(BuffSourceKind.Combat, "caster-a", 901, multi: true);
        var b = View(BuffSourceKind.ItemRecovery, "persistent-row", 902, multi: true) with
        { Clock = BuffClockDomain.Utc, DeadlineTicks = 2101 * TimeSpan.TicksPerMillisecond };
        var initial = lifecycle.Prepare(BuffSourceKind.Combat, [a], At, TimeSpan.Zero, Visible, Next);
        Require(initial.Packets.Count == 1 && Id(initial.Packets[0]) == 17501, "First combat source missing."); initial.Commit();
        var other = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [b], At, TimeSpan.Zero, Visible, Next); other.Commit();
        var removal = lifecycle.Prepare(BuffSourceKind.Combat, [], At, TimeSpan.Zero, Visible, Next);
        Require(removal.Packets.Count == 3 && Id(removal.Packets[0]) == 28356
            && BinaryPrimitives.ReadUInt32LittleEndian(removal.Packets[0].AsSpan(15)) == 901
            && Id(removal.Packets[1]) == 28356 && BinaryPrimitives.ReadUInt32LittleEndian(removal.Packets[1].AsSpan(15)) == 902
            && Id(removal.Packets[2]) == 17501 && BinaryPrimitives.ReadUInt32LittleEndian(removal.Packets[2].AsSpan(25)) == 902
            && BinaryPrimitives.ReadUInt32LittleEndian(removal.Packets[2].AsSpan(10)) == 12,
            "Removing a combat origin removed another native source."); removal.Commit();
        var remaining = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(1), Visible);
        Require(remaining.Packets.Count == 0, "Effect-wide cleanup deleted the other provider's live secondary index."); remaining.Commit();
        removal = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [], At, TimeSpan.FromSeconds(1), Visible, Next);
        var removeRevision = removal.Packets.Single()[10]; removal.Commit();
        var early = lifecycle.PrepareRefresh(TimeSpan.FromMilliseconds(1249), Visible);
        Require(early.Packets.Count == 0, "Cleanup ran in the deletion's dirty UI turn."); early.Commit();
        var due = lifecycle.PrepareRefresh(TimeSpan.FromMilliseconds(1250), Visible);
        Require(due.Packets.Count == 1 && Id(due.Packets[0]) == 28336 && due.Packets[0][10] == removeRevision,
            "Last-source cleanup lost its removal revision or deadline."); due.Commit();
        var once = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(2), Visible);
        Require(once.Packets.Count == 0, "Cleanup replayed."); once.Commit();

        var renew = lifecycle.Prepare(BuffSourceKind.Combat, [a], At, TimeSpan.FromSeconds(2), Visible, Next); renew.Commit();
        removal = lifecycle.Prepare(BuffSourceKind.Combat, [], At, TimeSpan.FromSeconds(2), Visible, Next); removal.Commit();
        renew = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [b], At, TimeSpan.FromMilliseconds(2100), Visible, Next); renew.Commit();
        var cancelled = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(3), Visible);
        Require(cancelled.Packets.Count == 0, "A different provider's renewal did not cancel stale effect-wide cleanup."); cancelled.Commit();
        var moved = b with { SourceKey = 903, Generation = 1 };
        var refresh = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [moved], At, TimeSpan.FromSeconds(3), Visible, Next);
        Require(refresh.Packets.Select(Id).SequenceEqual(new uint[] { 28356, 17501 }), "Source migration lost remove-before-add order."); refresh.Commit();
        cancelled = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(4), Visible);
        Require(cancelled.Packets.Count == 0, "Source migration cleared the replacement's secondary index."); cancelled.Commit();
        var replacement = moved with { Identity = moved.Identity with { Origin = "new-instance" } };
        refresh = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [replacement], At, TimeSpan.FromSeconds(4), Visible, Next);
        Require(refresh.Packets.Select(Id).SequenceEqual(new uint[] { 28356, 17501 }), "A multisource replacement failed to refresh its native slot."); refresh.Commit();
    }

    private static void VerifyClockAndRecovery()
    {
        var lifecycle = new BuffDisplayLifecycle(); byte revision = 0;
        byte Next() => ++revision;
        var item = View(BuffSourceKind.ItemRecovery, "sql-row") with
        { Clock = BuffClockDomain.Utc, DeadlineTicks = 2101 * TimeSpan.TicksPerMillisecond };
        var entry = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [item], At, TimeSpan.Zero, _ => true, Next);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(entry.Packets.Single().AsSpan(10)) == 12,
            "UTC remaining duration used scene time or rounded a live fraction down."); entry.Commit();
        var age = BuffDisplayTime.FromUtcMilliseconds(1600, TimeSpan.FromSeconds(99));
        var unchanged = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [item], age, TimeSpan.FromMilliseconds(100), _ => true, Next);
        Require(unchanged.Packets.Count == 0, "A remaining-time observation refreshed the original lifetime."); unchanged.Commit();
        var reconnect = new BuffDisplayLifecycle().Prepare(BuffSourceKind.ItemRecovery, [item], age, TimeSpan.Zero, _ => true, Next);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(reconnect.Packets.Single().AsSpan(10)) == 6,
            "Re-entry restarted a durable buff.");
        var removed = lifecycle.Prepare(BuffSourceKind.ItemRecovery, [], age, TimeSpan.FromMilliseconds(100), _ => true, Next); removed.Commit();
        // A reused actor ID must not receive a previous incarnation's cleanup.
        var newOwner = Owner with { Incarnation = Guid.NewGuid() };
        var forgotten = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(1), entity => entity == newOwner);
        Require(forgotten.Packets.Count == 0, "An old lease cleared a replacement actor's buff."); forgotten.Commit();
        var permanent = View(BuffSourceKind.Fury, "tier") with { DeadlineTicks = null };
        var forever = lifecycle.Prepare(BuffSourceKind.Fury, [permanent], age, TimeSpan.FromSeconds(1), _ => true, Next);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(forever.Packets.Single().AsSpan(10)) == unchecked((uint)-2),
            "Permanent lifetime borrowed a finite potion duration."); forever.Commit();
        lifecycle.Clear();
        var cleared = lifecycle.PrepareRefresh(TimeSpan.FromSeconds(2), _ => true);
        Require(cleared.Packets.Count == 0, "Disconnect retained delayed work."); cleared.Commit();
    }

    private static void VerifyLastSourceBatch()
    {
        var lifecycle = new BuffDisplayLifecycle(); byte revision = 0;
        byte Next() => ++revision;
        var a = View(BuffSourceKind.Combat, "a", 901, multi: true);
        var b = View(BuffSourceKind.Combat, "b", 902, multi: true);
        var initial = lifecycle.Prepare(BuffSourceKind.Combat, [a, b], At, TimeSpan.Zero, _ => true, Next); initial.Commit();
        var remove = lifecycle.Prepare(BuffSourceKind.Combat, [], At, TimeSpan.Zero, _ => true, Next);
        Require(remove.Packets.Count == 2 && remove.Packets.All(packet => Id(packet) == 28356),
            "A source family was collapsed into one native removal.");
        var lastRevision = remove.Packets.Last()[10]; remove.Commit();
        var cleanup = lifecycle.PrepareRefresh(TimeSpan.FromMilliseconds(250), _ => true);
        Require(cleanup.Packets.Count == 1 && cleanup.Packets.Single()[10] == lastRevision,
            "Last-source batch repeated effect-wide cleanup or lost its final removal revision."); cleanup.Commit();
    }

    private static void VerifyValidationAndPublication()
    {
        var lifecycle = new BuffDisplayLifecycle(); byte revision = 0;
        byte Next() => ++revision;
        var a = View(BuffSourceKind.Combat, "a");
        var accepted = lifecycle.Prepare(BuffSourceKind.Combat, [a], At, TimeSpan.Zero, _ => true, Next); accepted.Commit();
        var before = revision;
        Reject(() => lifecycle.Prepare(BuffSourceKind.ItemRecovery, [View(BuffSourceKind.ItemRecovery, "b", 91)], At, TimeSpan.Zero, _ => true, Next));
        Require(revision == before, "A native collision was discovered after publishing/revising part of the batch.");
        Reject(() => lifecycle.Prepare(BuffSourceKind.Combat, [a, a], At, TimeSpan.Zero, _ => true, Next));
        Reject(() => lifecycle.Prepare(BuffSourceKind.Combat, [a with { DeadlineTicks = At.SceneElapsed.Ticks }], At, TimeSpan.Zero, _ => true, Next));
        Reject(() => lifecycle.Prepare(BuffSourceKind.Combat, [a with { Presentation = new(1, 1, 1, 10, 0) }], At, TimeSpan.Zero, _ => true, Next));
        var unchanged = lifecycle.Prepare(BuffSourceKind.Combat, [a], At, TimeSpan.Zero, _ => true, Next);
        Require(unchanged.Packets.Count == 0, "Rejected batch changed committed state."); unchanged.Commit();
        var unsent = lifecycle.Prepare(BuffSourceKind.Combat, [], At, TimeSpan.Zero, _ => true, Next);
        // Simulate transport failure: no Commit. A state-only retry emits removal again,
        // without calling the original effect/HP/SQLite mutation.
        var retry = lifecycle.Prepare(BuffSourceKind.Combat, [], At, TimeSpan.Zero, _ => true, Next);
        Require(retry.Packets.Select(Id).SequenceEqual(new uint[] { 28356 }), "Failed transport acknowledged unsent state."); retry.Commit();
        try { unsent.Commit(); throw new Exception("Stale publication committed."); }
        catch (InvalidOperationException) { }
        try { retry.Commit(); throw new Exception("Publication committed twice."); }
        catch (InvalidOperationException) { }
    }

    private static void Reject(Action action)
    { try { action(); throw new Exception("Invalid buff projection accepted."); } catch (InvalidDataException) { } }
}
