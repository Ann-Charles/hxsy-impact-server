namespace Impact.Server.Runtime;

// The business result and scheduling receipt have different meanings. A
// successful old handler is Executed, even when it performed no asset change;
// it is never a scheduler proof that a legacy database transaction committed.
public sealed class CharacterLegacyOperation<T>
{
    public OperationTicket Ticket { get; }
    public Task<T> Result { get; }
    internal CharacterLegacyOperation(OperationTicket ticket, Task<T> result)
    { Ticket = ticket; Result = result; }
}

public sealed class CharacterCommandExecutionException(CommandReceipt receipt)
    : InvalidOperationException($"Character command {receipt.CommandId:N} ended with {receipt.Kind}: {receipt.Diagnostic}")
{
    public CommandReceipt Receipt { get; } = receipt;
}

public sealed partial class CharacterCommandScheduler
{
    // Only this compatibility entrance supports an async delegate. Every await
    // continuation must return through its private context and a fresh short
    // synchronous turn. ConfigureAwait(false) never carries mutation authority.
    public bool TrySubmitLegacyAsync<T>(CommandEnvelope envelope, Func<Task<T>> execute,
        out CharacterLegacyOperation<T>? operation, out CommandAdmissionFailure failure,
        CancellationToken cancellation = default, Func<Exception, bool>? expectedFailure = null)
        => TrySubmitCoroutine(envelope, execute, out operation, out failure, cancellation, expectedFailure,
            CommandExecutionMode.LegacyCoroutine);

    // This entrance is restricted to extracted scene algorithms whose complete
    // read/write qualification domains are declared by the public router.
    public bool TrySubmitSceneAsync<T>(CommandEnvelope envelope, Func<Task<T>> execute,
        out CharacterLegacyOperation<T>? operation, out CommandAdmissionFailure failure,
        CancellationToken cancellation = default, Func<Exception, bool>? expectedFailure = null)
        => TrySubmitCoroutine(envelope, execute, out operation, out failure, cancellation, expectedFailure,
            CommandExecutionMode.SceneCoroutine);

    private bool TrySubmitCoroutine<T>(CommandEnvelope envelope, Func<Task<T>> execute,
        out CharacterLegacyOperation<T>? operation, out CommandAdmissionFailure failure,
        CancellationToken cancellation, Func<Exception, bool>? expectedFailure, CommandExecutionMode mode)
    {
        ArgumentNullException.ThrowIfNull(envelope); ArgumentNullException.ThrowIfNull(execute);
        operation = null;
        var retained = checked(envelope.RetainedBytes
            + (long)options.MaximumContinuationsPerCommand * options.ContinuationRetainedBytes);
        var descriptor = envelope.Descriptor;
        if (mode == CommandExecutionMode.LegacyCoroutine)
            descriptor = new(descriptor.Kind, descriptor.OwnerKind, descriptor.Reads,
                descriptor.Writes | CommandDomain.LegacySession, descriptor.Qualifications, descriptor.Persistence,
                descriptor.Cancellation, descriptor.RequiresCommonCommit, descriptor.NaturalSourceKind, descriptor.ExecutionLane);
        var chargedEnvelope = new CommandEnvelope(descriptor, envelope.Owner, envelope.OwnerEpoch,
            envelope.CommandId, envelope.TraceId, envelope.Source, retained, envelope.AdmittedAtTick,
            envelope.DeadlineTick, envelope.Scene, envelope.RequestHash);
        var coroutine = new LegacyCoroutine<T>(this, execute, expectedFailure, options.MaximumContinuationsPerCommand, cancellation);
        if (!TrySubmitCore(chargedEnvelope, coroutine.Step, out var ticket, out failure, cancellation,
            mode, coroutine.Retire)) return false;
        coroutine.BindCompletion(ticket!);
        operation = new(ticket!, coroutine.Result);
        return true;
    }

    private sealed class LegacyCoroutine<T>
    {
        private sealed class ContinuationContext(LegacyCoroutine<T> owner) : SynchronizationContext
        {
            public override SynchronizationContext CreateCopy() => this;
            public override void Post(SendOrPostCallback callback, object? state) => owner.Post(callback, state);
            public override void Send(SendOrPostCallback callback, object? state)
                => throw new InvalidOperationException("A character continuation cannot synchronously wait for its own execution queue.");
        }

        private readonly object continuationGate = new();
        private readonly Queue<(SendOrPostCallback Callback, object? State)> continuations = new();
        private readonly Func<Task<T>> execute;
        private readonly CharacterCommandScheduler scheduler;
        private readonly Func<Exception, bool>? expectedFailure;
        private readonly int maximumContinuations;
        private readonly CancellationToken cancellation;
        private readonly ContinuationContext context;
        private readonly TaskCompletionSource<T> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource changed = NewSignal();
        private Task<T>? businessTask;
        private Exception? failure;
        private bool started, retired;
        private T? value;

        internal Task<T> Result => result.Task;

        internal LegacyCoroutine(CharacterCommandScheduler scheduler, Func<Task<T>> execute,
            Func<Exception, bool>? expectedFailure, int maximumContinuations, CancellationToken cancellation)
        {
            this.scheduler = scheduler;
            this.execute = execute; this.expectedFailure = expectedFailure;
            this.maximumContinuations = maximumContinuations; context = new(this);
            this.cancellation = cancellation;
        }

        internal void BindCompletion(OperationTicket ticket)
        {
            // Receipt completion is asynchronous and runs no business. The
            // caller only gets its handler result once its head was retired.
            _ = ticket.Completion.ContinueWith(static (completed, boxed) =>
            {
                ((LegacyCoroutine<T>)boxed!).CompleteResult(completed.GetAwaiter().GetResult());
            }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private void CompleteResult(CommandReceipt receipt)
        {
            Exception? error;
            T? completedValue;
            lock (continuationGate) { error = failure; completedValue = value; }
            if (receipt.Kind == CommandCompletionKind.Executed && error is null)
                result.TrySetResult(completedValue!);
            else if (receipt.Kind == CommandCompletionKind.CancelledBeforeExecution)
                result.TrySetCanceled(cancellation.IsCancellationRequested ? cancellation : new CancellationToken(true));
            else if (receipt.Kind == CommandCompletionKind.DeadlineBeforeExecution)
                result.TrySetException(new TimeoutException($"Character command {receipt.CommandId:N} expired before execution."));
            else if (error is not null) result.TrySetException(error);
            else result.TrySetException(new CharacterCommandExecutionException(receipt));
        }

        private void PulseContinuation()
        { var previous = changed; changed = NewSignal(); previous.TrySetResult(); }

        private void Post(SendOrPostCallback callback, object? state)
        {
            ArgumentNullException.ThrowIfNull(callback);
            lock (continuationGate)
            {
                // A retired command never regains authority. A forgotten
                // background loop must use StartDetached and a new entrance.
                if (retired) return;
                if (continuations.Count >= maximumContinuations)
                    failure ??= new InvalidOperationException("Character continuation budget is exhausted; the original operation needs recovery.");
                else if (failure is null) continuations.Enqueue((callback, state));
                PulseContinuation();
            }
        }

        private void SignalCompletion()
        {
            lock (continuationGate)
            {
                if (!retired) PulseContinuation();
            }
        }

        private void Start()
        {
            businessTask = execute() ?? throw new InvalidOperationException("A legacy character handler returned no task.");
            _ = businessTask.ContinueWith(static (completed, boxed) =>
            {
                // Observe only. Completion itself cannot run the next business
                // continuation on a database, socket or thread-pool caller.
                _ = completed.Exception;
                ((LegacyCoroutine<T>)boxed!).SignalCompletion();
            }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        internal CharacterCommandStep Step(CharacterCommandContext command)
        {
            command.AssertCurrent();
            (SendOrPostCallback Callback, object? State)? next = null;
            var initial = false;
            lock (continuationGate)
            {
                if (failure is not null) throw failure;
                if (!started) { started = true; initial = true; }
                else if (continuations.TryDequeue(out var continuation)) next = continuation;
            }
            var previous = SynchronizationContext.Current;
            using var reservation = CharacterCommandExecution.EnterReservation(scheduler, command.Ticket);
            try
            {
                SynchronizationContext.SetSynchronizationContext(context);
                if (initial) Start();
                else if (next is { } continuation) continuation.Callback(continuation.State);
            }
            catch (Exception error)
            {
                lock (continuationGate) failure ??= error;
                return FinishOrThrow(command, error);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }

            lock (continuationGate)
            {
                if (failure is not null) throw failure;
                if (businessTask is not { IsCompleted: true })
                    return continuations.Count != 0 ? CharacterCommandStep.Yield(Step)
                        : CharacterCommandStep.Wait(changed.Task, Step);
            }
            try
            {
                var completed = businessTask!.GetAwaiter().GetResult();
                lock (continuationGate) value = completed;
                return Completed(command, CommandCompletionKind.Executed);
            }
            catch (Exception error)
            {
                lock (continuationGate) failure ??= error;
                return FinishOrThrow(command, error);
            }
        }

        private CharacterCommandStep FinishOrThrow(CharacterCommandContext command, Exception error)
        {
            if (expectedFailure?.Invoke(error) == true)
                return Completed(command, CommandCompletionKind.ExecutedFailure, Diagnostic(error));
            throw error;
        }

        private static CharacterCommandStep Completed(CharacterCommandContext command,
            CommandCompletionKind kind, string? diagnostic = null)
        {
            var accepted = command.Acceptance;
            return CharacterCommandStep.Complete(new(kind, accepted.AssetSequence, accepted.CommitSequence, diagnostic));
        }

        private static string Diagnostic(Exception error)
        {
            var text = $"{error.GetType().Name}: {error.Message}";
            return text.Length <= 1024 ? text : text[..1024];
        }

        internal void Retire()
        {
            lock (continuationGate)
            {
                retired = true; continuations.Clear();
                // No awaiting producer gains authority from this notification.
                PulseContinuation();
            }
        }
    }
}
