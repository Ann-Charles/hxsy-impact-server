using System.Collections.Concurrent;
using Impact.Server.Runtime;

internal static class CharacterCommandSchedulerFoundationTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(5);

    internal static async Task Run()
    {
        await FairnessAndLaneFifo();
        await ContextAuthorityAndNestedRejection();
        await AcceptanceAndFailureSemantics();
        await CancellationAndDeadline();
        await ShutdownDrain();
        await ShutdownTimeoutRetention();
    }

    internal static async Task FairnessAndLaneFifo()
    {
        var scheduler = NewScheduler();
        var release = Signal(); var entered = Signal();
        var order = new ConcurrentQueue<string>();
        try
        {
            var first = Submit(scheduler, 1, async () =>
            {
                AssertTurn(scheduler, 1);
                order.Enqueue("a-start"); entered.TrySetResult();
                await release.Task;
                AssertTurn(scheduler, 1);
                scheduler.NoteMemoryAcceptance(1, 1, 1);
                order.Enqueue("a-end"); return 1;
            });
            await entered.Task.WaitAsync(Bound);
            var second = Submit(scheduler, 1, () =>
            {
                AssertTurn(scheduler, 1);
                scheduler.NoteMemoryAcceptance(1, 1, 2);
                order.Enqueue("a-storage"); return Task.FromResult(2);
            }, CommandExecutionLane.LegacyStorage);
            Require(scheduler.TrySubmit(Envelope(1), context =>
            {
                context.AssertCurrent(); context.MarkAcceptedMemory(3, 0);
                order.Enqueue("a-typed");
                return CharacterCommandStep.Complete(new(CommandCompletionKind.AcceptedMemory, 3));
            }, out var third, out var typedFailure), $"Typed tail admission failed: {typedFailure}.");
            var healthy = Submit(scheduler, 2, () =>
            {
                order.Enqueue("b"); return Task.FromResult(99);
            });
            Require(await healthy.Result.WaitAsync(Bound) == 99 && !first.Result.IsCompleted
                && !second.Result.IsCompleted && !third!.Completion.IsCompleted,
                "An awaiting owner retained the sole CPU worker or its cross-lane FIFO tail overtook it.");
            release.TrySetResult();
            Require(await first.Result.WaitAsync(Bound) == 1 && await second.Result.WaitAsync(Bound) == 2,
                "The original async head or storage successor lost its result.");
            var thirdReceipt = await third!.Completion.WaitAsync(Bound);
            Require(order.SequenceEqual(["a-start", "b", "a-end", "a-storage", "a-typed"])
                && thirdReceipt.Accepted && thirdReceipt.AssetSequence == 3,
                "CPU and legacy-storage commands changed the same-owner order.");

            using var releaseStorage = new ManualResetEventSlim();
            var storageEntered = Signal();
            var blockedStorage = Submit(scheduler, 3, () =>
            {
                storageEntered.TrySetResult();
                if (!releaseStorage.Wait(Bound)) throw new TimeoutException("Storage-lane probe was not released.");
                return Task.FromResult(true);
            }, CommandExecutionLane.LegacyStorage);
            try
            {
                await storageEntered.Task.WaitAsync(Bound);
                var cpu = Submit(scheduler, 4, () => Task.FromResult(true));
                Require(await cpu.Result.WaitAsync(Bound) && !blockedStorage.Result.IsCompleted,
                    "A synchronous storage lane blocked an unrelated CPU owner.");
            }
            finally { releaseStorage.Set(); }
            await blockedStorage.Result.WaitAsync(Bound);
        }
        finally { release.TrySetResult(); await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }
    }

    internal static async Task ContextAuthorityAndNestedRejection()
    {
        var scheduler = NewScheduler();
        var escaped = Signal(); var releaseEscape = Signal();
        try
        {
            var captured = Submit(scheduler, 1, async () =>
            {
                AssertTurn(scheduler, 1);
                using (var borrowed = scheduler.TryEnterLegacyMutation(1, 1))
                {
                    Require(borrowed is { IsBorrowed: true }, "The actual async turn could not borrow its owner.");
                    borrowed!.AssertCurrent();
                }
                await Task.Yield();
                AssertTurn(scheduler, 1);
                Require(!scheduler.TrySubmitLegacyAsync(Envelope(1), () => Task.FromResult(false),
                    out _, out var nested) && nested == CommandAdmissionFailure.NestedOwnerCommand,
                    "An active owner could await a new successor on its own FIFO.");
                await CharacterCommandExecution.StartDetached(async () =>
                {
                    await Task.Yield();
                    Require(scheduler.CurrentExecution is null && scheduler.TryEnterLegacyMutation(1, 1) is null,
                        "Detached work retained a thread-bound character write capability.");
                });
                AssertTurn(scheduler, 1);
                return true;
            });
            Require(await captured.Result.WaitAsync(Bound), "Captured continuations did not return to the original owner.");

            var escape = Submit(scheduler, 1, async () =>
            {
                escaped.TrySetResult();
                await releaseEscape.Task.ConfigureAwait(false);
                Require(scheduler.CurrentExecution is null && scheduler.TryEnterLegacyMutation(1, 1) is null,
                    "ConfigureAwait(false) transferred mutation authority onto an external thread.");
                Require(!scheduler.TrySubmitLegacyAsync(Envelope(1), () => Task.FromResult(false),
                    out _, out var nested) && nested == CommandAdmissionFailure.NestedOwnerCommand,
                    "An escaped continuation queued and awaited its own role successor.");
                return true;
            });
            await escaped.Task.WaitAsync(Bound); releaseEscape.TrySetResult();
            Require(await escape.Result.WaitAsync(Bound), "The refusal-only escaped identity lost normal completion.");

            var resume = Signal(); var typedEntered = Signal(); CharacterCommandContext? oldTurn = null;
            Require(scheduler.TrySubmit(Envelope(2), context =>
            {
                oldTurn = context; typedEntered.TrySetResult();
                return CharacterCommandStep.Wait(resume.Task, next =>
                {
                    next.AssertCurrent();
                    Throws<InvalidOperationException>(() => oldTurn!.AssertCurrent());
                    return CharacterCommandStep.Complete(new(CommandCompletionKind.RejectedBeforeAcceptance));
                });
            }, out var typed, out var failure), $"Typed continuation probe was not admitted: {failure}.");
            await typedEntered.Task.WaitAsync(Bound); resume.TrySetResult();
            Require((await typed!.Completion.WaitAsync(Bound)).Kind == CommandCompletionKind.RejectedBeforeAcceptance,
                "The original synchronous turn remained reusable after an await boundary.");
        }
        finally { releaseEscape.TrySetResult(); await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }
    }

    internal static async Task AcceptanceAndFailureSemantics()
    {
        var scheduler = NewScheduler();
        try
        {
            var balance = 10;
            Require(scheduler.TrySubmit(Envelope(1), context =>
            {
                scheduler.RequireMemoryAcceptanceAvailable(1, 1);
                balance--; scheduler.NoteMemoryAcceptance(1, 1, 11);
                Throws<InvalidOperationException>(() => scheduler.RequireMemoryAcceptanceAvailable(1, 1));
                return CharacterCommandStep.Complete(new(CommandCompletionKind.AcceptedMemory, 11));
            }, out var typed, out var failure), $"Typed acceptance probe was not admitted: {failure}.");
            var typedReceipt = await typed!.Completion.WaitAsync(Bound);
            Require(balance == 9 && typedReceipt.Accepted && typedReceipt.AcceptedCommitCount == 1,
                "A prepared command allowed another mutation after its single atomic acceptance.");

            var multiple = Submit(scheduler, 1, async () =>
            {
                scheduler.RequireMemoryAcceptanceAvailable(1, 1); scheduler.NoteMemoryAcceptance(1, 1, 12);
                await Task.Yield();
                scheduler.RequireMemoryAcceptanceAvailable(1, 1); scheduler.NoteMemoryAcceptance(1, 1, 13);
                return 13;
            });
            Require(await multiple.Result.WaitAsync(Bound) == 13, "A legacy async operation lost its second atomic child commit.");
            var multipleReceipt = await multiple.Ticket.Completion.WaitAsync(Bound);
            Require(multipleReceipt.Kind == CommandCompletionKind.Executed && multipleReceipt.Accepted
                && multipleReceipt.AssetSequence == 13 && multipleReceipt.AcceptedCommitCount == 2
                && multipleReceipt.AcceptedCommitOrdinal > typedReceipt.AcceptedCommitOrdinal,
                "Executed incorrectly claimed durability or lost actual accepted child identities.");

            var rejected = Submit<int>(scheduler, 1, () => throw new InvalidDataException("qualified rejection"),
                expectedFailure: error => error is InvalidDataException);
            await Expect<InvalidDataException>(rejected.Result);
            var rejectedReceipt = await rejected.Ticket.Completion.WaitAsync(Bound);
            Require(rejectedReceipt.Kind == CommandCompletionKind.ExecutedFailure && !rejectedReceipt.Accepted
                && scheduler.Snapshot().FaultedOwners == 0,
                "An ordinary pre-acceptance rejection quarantined its owner or claimed acceptance.");

            var publicationFailure = Submit<int>(scheduler, 1, () =>
            {
                scheduler.NoteMemoryAcceptance(1, 1, 14);
                throw new IOException("output closed after acceptance");
            }, expectedFailure: error => error is IOException);
            await Expect<IOException>(publicationFailure.Result);
            var publicationReceipt = await publicationFailure.Ticket.Completion.WaitAsync(Bound);
            Require(publicationReceipt.Kind == CommandCompletionKind.ExecutedFailure && publicationReceipt.Accepted
                && publicationReceipt.AssetSequence == 14 && publicationReceipt.AcceptedCommitCount == 1,
                "A publication failure erased or repeated its existing memory acceptance.");
            Require(await Submit(scheduler, 1, () => Task.FromResult(true)).Result.WaitAsync(Bound),
                "Expected rejection or output closure permanently stopped a healthy owner.");
        }
        finally { await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }

        var faults = NewScheduler();
        try
        {
            var fatal = Submit<int>(faults, 1, () =>
            {
                faults.NoteMemoryAcceptance(1, 1, 20);
                throw new ApplicationException("uncertain internal failure");
            });
            await Expect<ApplicationException>(fatal.Result);
            var receipt = await fatal.Ticket.Completion.WaitAsync(Bound);
            Require(receipt.Kind == CommandCompletionKind.FaultedAfterAcceptance && receipt.Accepted
                && receipt.AssetSequence == 20, "A fatal result lost its true prior acceptance.");
            Require(!faults.TrySubmitLegacyAsync(Envelope(1), () => Task.FromResult(false), out _, out var refused)
                && refused == CommandAdmissionFailure.OwnerFaulted, "A fatal owner admitted new business before recovery.");
            Require(faults.TrySubmit(Envelope(2, persistence: CommandPersistencePolicy.DurableBeforeSuccess),
                _ => CharacterCommandStep.Complete(new(CommandCompletionKind.CommitUnknown)),
                out var unknown, out var failure), $"Unknown-commit probe admission failed: {failure}.");
            var unknownReceipt = await unknown!.Completion.WaitAsync(Bound);
            Require(unknownReceipt.Kind == CommandCompletionKind.CommitUnknown && !unknownReceipt.Accepted,
                "Unknown commit became a guessed committed or rejected receipt.");
            Require(await Submit(faults, 3, () => Task.FromResult(true)).Result.WaitAsync(Bound),
                "One uncertain owner stopped an unrelated character.");
            await Expect<InvalidOperationException>(faults.DisposeAsync().AsTask());
            Require(!faults.CanReleaseOwnerAfterShutdown(new(1, 1))
                && !faults.CanReleaseOwnerAfterShutdown(new(1, 2))
                && faults.CanReleaseOwnerAfterShutdown(new(1, 3)),
                "Shutdown allowed persistence release for a quarantined or unknown-commit owner.");
        }
        finally
        {
            try { await faults.DisposeAsync().AsTask().WaitAsync(Bound); }
            catch (InvalidOperationException) when (faults.Snapshot().FaultedOwners != 0) { }
        }
    }

    internal static async Task CancellationAndDeadline()
    {
        var scheduler = NewScheduler(); var release = Signal(); var entered = Signal();
        try
        {
            var head = Submit(scheduler, 1, async () => { entered.TrySetResult(); await release.Task; return true; });
            await entered.Task.WaitAsync(Bound);
            using var cancellation = new CancellationTokenSource();
            var called = 0;
            var cancelled = Submit(scheduler, 1, () => { Interlocked.Increment(ref called); return Task.FromResult(true); },
                cancellation: cancellation.Token);
            cancellation.Cancel();
            await Expect<OperationCanceledException>(cancelled.Result);
            Require(cancelled.Result.IsCanceled && (await cancelled.Ticket.Completion.WaitAsync(Bound)).Kind
                == CommandCompletionKind.CancelledBeforeExecution && Volatile.Read(ref called) == 0,
                "An unstarted cancellation executed business or became an unknown internal failure.");
            Require(scheduler.TrySubmitLegacyAsync(Envelope(1, deadlineMilliseconds: 80), () =>
            { Interlocked.Increment(ref called); return Task.FromResult(true); }, out var expired, out var failure),
                $"Deadline-tail probe admission failed: {failure}.");
            await Expect<TimeoutException>(expired!.Result);
            Require((await expired.Ticket.Completion.WaitAsync(Bound)).Kind == CommandCompletionKind.DeadlineBeforeExecution
                && called == 0 && !head.Result.IsCompleted, "A queued deadline erased or advanced the active head.");
            using var preCancelled = new CancellationTokenSource(); preCancelled.Cancel();
            Require(!scheduler.TrySubmitLegacyAsync(Envelope(2), () => Task.FromResult(true), out _, out var rejected,
                cancellation: preCancelled.Token) && rejected == CommandAdmissionFailure.Cancelled,
                "Pre-cancelled work was admitted as an executable operation.");
            release.TrySetResult(); await head.Result.WaitAsync(Bound);
        }
        finally { release.TrySetResult(); await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }
    }

    internal static async Task ShutdownDrain()
    {
        var scheduler = NewScheduler(shutdownMilliseconds: 1500);
        var release = Signal(); var entered = Signal(); var finalized = 0; var tailCalled = 0;
        try
        {
            var head = Submit(scheduler, 1, async () =>
            {
                try
                {
                    entered.TrySetResult(); await release.Task;
                    using var owner = scheduler.TryEnterLegacyMutation(1, 1);
                    Require(owner is { IsBorrowed: true }, "Closing admission removed the active head's cleanup authority.");
                    owner!.AssertCurrent(); scheduler.NoteMemoryAcceptance(1, 1, 4);
                    return true;
                }
                finally { Interlocked.Increment(ref finalized); }
            });
            await entered.Task.WaitAsync(Bound);
            var tail = Submit(scheduler, 1, () => { Interlocked.Increment(ref tailCalled); return Task.FromResult(true); });
            var draining = scheduler.DisposeAsync().AsTask();
            Require(!draining.IsCompleted && !scheduler.CanReleaseOwnerAfterShutdown(new(1, 1)),
                "Shutdown retired an actually waiting async head.");
            await Expect<OperationCanceledException>(tail.Result);
            Require(tail.Result.IsCanceled && tailCalled == 0
                && (await tail.Ticket.Completion.WaitAsync(Bound)).Kind == CommandCompletionKind.CancelledBeforeExecution,
                "Shutdown cancellation ran or fabricated a result for an unstarted tail.");
            Require(!scheduler.TrySubmitLegacyAsync(Envelope(2), () => Task.FromResult(true), out _, out var failure)
                && failure == CommandAdmissionFailure.Closed, "Shutdown admitted a new owner.");
            release.TrySetResult(); Require(await head.Result.WaitAsync(Bound), "The admitted head did not actually finish.");
            await draining.WaitAsync(Bound);
            var receipt = await head.Ticket.Completion.WaitAsync(Bound);
            Require(finalized == 1 && receipt.Kind == CommandCompletionKind.Executed && receipt.Accepted
                && receipt.AssetSequence == 4 && scheduler.CanReleaseOwnerAfterShutdown(new(1, 1))
                && scheduler.Snapshot().LiveWorkers == 0,
                "Graceful drain skipped finally, erased acceptance or retained execution workers.");
        }
        finally { release.TrySetResult(); await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }
    }

    internal static async Task ShutdownTimeoutRetention()
    {
        var scheduler = NewScheduler(shutdownMilliseconds: 120);
        var release = Signal(); var entered = Signal(); var finalized = 0;
        CharacterLegacyOperation<bool>? head = null;
        try
        {
            head = Submit(scheduler, 1, async () =>
            {
                try
                {
                    scheduler.NoteMemoryAcceptance(1, 1, 1);
                    entered.TrySetResult(); await release.Task;
                    AssertTurn(scheduler, 1); scheduler.NoteMemoryAcceptance(1, 1, 2);
                    return true;
                }
                finally { Interlocked.Increment(ref finalized); }
            });
            await entered.Task.WaitAsync(Bound);
            await Expect<TimeoutException>(scheduler.DisposeAsync().AsTask());
            var retained = scheduler.Snapshot();
            Require(retained.Commands == 1 && retained.WaitingOwners == 1 && !head.Result.IsCompleted
                && !head.Ticket.Completion.IsCompleted && !scheduler.CanReleaseOwnerAfterShutdown(new(1, 1))
                && finalized == 0, "A shutdown deadline fabricated completion, retired context or released an active owner.");
            release.TrySetResult(); Require(await head.Result.WaitAsync(Bound), "A late real completion lost its original continuation route.");
            var receipt = await head.Ticket.Completion.WaitAsync(Bound);
            await Until(() => scheduler.Snapshot().LiveWorkers == 0);
            Require(finalized == 1 && receipt.Kind == CommandCompletionKind.Executed && receipt.Accepted
                && receipt.AssetSequence == 2 && receipt.AcceptedCommitCount == 2
                && scheduler.CanReleaseOwnerAfterShutdown(new(1, 1)) && scheduler.Snapshot().Commands == 0,
                "Late real cleanup lost its accepted child identities or left closed execution workers alive.");
            await Expect<TimeoutException>(scheduler.DisposeAsync().AsTask());
        }
        finally
        {
            release.TrySetResult();
            if (head is not null) await head.Result.WaitAsync(Bound);
            try { await scheduler.DisposeAsync().AsTask().WaitAsync(Bound); }
            catch (TimeoutException) when (scheduler.Snapshot().Commands == 0) { }
        }
    }

    private static CharacterCommandScheduler NewScheduler(int shutdownMilliseconds = 1500)
        => new(new CharacterCommandSchedulerOptions(Shards: 2, Workers: 1, StorageWorkers: 1,
            MaintenanceIntervalMilliseconds: 10, ShutdownTimeoutMilliseconds: shutdownMilliseconds));

    private static CommandEnvelope Envelope(long character, CommandExecutionLane lane = CommandExecutionLane.Cpu,
        int deadlineMilliseconds = 10000, CommandPersistencePolicy persistence = CommandPersistencePolicy.DeferredSave)
    {
        var now = Environment.TickCount64;
        return new(new CommandDescriptor("foundation-test", CommandOwnerKind.Character, CommandDomain.Assets,
                CommandDomain.Assets, CommandDomain.Assets, persistence, executionLane: lane),
            new(1, character), 1, Guid.NewGuid(), Guid.NewGuid(), new("focused-test"), 256, now, now + deadlineMilliseconds);
    }

    private static CharacterLegacyOperation<T> Submit<T>(CharacterCommandScheduler scheduler, long character,
        Func<Task<T>> execute, CommandExecutionLane lane = CommandExecutionLane.Cpu,
        CancellationToken cancellation = default, Func<Exception, bool>? expectedFailure = null)
    {
        Require(scheduler.TrySubmitLegacyAsync(Envelope(character, lane), execute, out var operation,
            out var failure, cancellation, expectedFailure), $"Legacy probe was not admitted: {failure}.");
        return operation!;
    }

    private static void AssertTurn(CharacterCommandScheduler scheduler, long character)
        => Require(scheduler.CurrentExecution is { } current && current.Owner == new OwnerKey(1, character)
            && current.Mode == CommandExecutionMode.LegacyCoroutine, "Continuation has no current role execution turn.");

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Until(Func<bool> predicate)
    {
        using var budget = new CancellationTokenSource(Bound);
        while (!predicate()) await Task.Delay(10, budget.Token);
    }

    private static async Task Expect<T>(Task task) where T : Exception
    {
        try { await task.WaitAsync(Bound); }
        catch (T) when (task.IsCompleted) { return; }
        throw new Exception($"Expected {typeof(T).Name} was not raised.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name} was not raised.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new Exception(message); }
}
