namespace Impact.Server.Runtime;

// The delegate is in-process preparation/execution only. It is deliberately a
// synchronous short step: a wait registers completion and returns the worker.
// Neither this delegate nor its context is an Archive wire contract.
public sealed class CharacterCommandStep
{
    internal enum StepKind { Complete, Yield, Wait }
    internal StepKind Kind { get; }
    internal CharacterCommandResult? Result { get; }
    internal Task? Dependency { get; }
    internal Func<CharacterCommandContext, CharacterCommandStep>? Next { get; }

    private CharacterCommandStep(StepKind kind, CharacterCommandResult? result, Task? dependency,
        Func<CharacterCommandContext, CharacterCommandStep>? next)
    { Kind = kind; Result = result; Dependency = dependency; Next = next; }

    public static CharacterCommandStep Complete(CharacterCommandResult result)
    { ArgumentNullException.ThrowIfNull(result); return new(StepKind.Complete, result, null, null); }

    public static CharacterCommandStep Yield(Func<CharacterCommandContext, CharacterCommandStep> next)
    { ArgumentNullException.ThrowIfNull(next); return new(StepKind.Yield, null, null, next); }

    // The continuation executes later in a fresh role turn. It must inspect the
    // completed dependency, including unknown-commit outcomes, rather than turn
    // an arbitrary task fault into a claim that business work never happened.
    public static CharacterCommandStep Wait(Task dependency, Func<CharacterCommandContext, CharacterCommandStep> next)
    {
        ArgumentNullException.ThrowIfNull(dependency); ArgumentNullException.ThrowIfNull(next);
        return new(StepKind.Wait, null, dependency, next);
    }
}

public readonly record struct CharacterExecutionIdentity(OwnerKey Owner, long CommandOrdinal,
    Guid? CommandId, bool IsLegacyBridge, long? OwnerEpoch = null,
    CommandExecutionMode Mode = CommandExecutionMode.PreparedSteps);

public sealed class CharacterCommandContext
{
    private readonly CharacterCommandScheduler scheduler;
    private readonly CharacterCommandScheduler.ExecutionTurn turn;
    private readonly Action<CommandCompletionKind, long, long> accept;
    private readonly CancellationToken cancellation;
    public CommandEnvelope Envelope { get; }
    public OperationTicket Ticket { get; }
    public Task? ExternalCompletion { get; }
    public CharacterCommandAcceptance Acceptance => scheduler.ReadAcceptance(turn);
    public bool CancellationRequested => cancellation.IsCancellationRequested || Ticket.CancellationRequested
        || Environment.TickCount64 >= Envelope.DeadlineTick;

    internal CharacterCommandContext(CharacterCommandScheduler scheduler,
        CharacterCommandScheduler.ExecutionTurn turn, CommandEnvelope envelope, OperationTicket ticket,
        Task? externalCompletion, CancellationToken cancellation,
        Action<CommandCompletionKind, long, long> accept)
    {
        this.scheduler = scheduler; this.turn = turn; Envelope = envelope; Ticket = ticket;
        ExternalCompletion = externalCompletion; this.cancellation = cancellation; this.accept = accept;
    }

    public void AssertCurrent() => scheduler.AssertTurn(turn);

    // Call at the existing common atomic acceptance/commit point. This does not
    // perform that commit and does not replace asset/scene/database validation.
    public void MarkAcceptedMemory(long assetSequence, long commitSequence)
        => Mark(CommandCompletionKind.AcceptedMemory, assetSequence, commitSequence);
    public void MarkCommittedDurable(long assetSequence, long commitSequence)
        => Mark(CommandCompletionKind.CommittedDurable, assetSequence, commitSequence);

    private void Mark(CommandCompletionKind kind, long assetSequence, long commitSequence)
    {
        AssertCurrent();
        if (assetSequence < 0 || commitSequence < 0) throw new ArgumentOutOfRangeException(nameof(assetSequence));
        accept(kind, assetSequence, commitSequence);
    }
}

// A single scope, confined to the actual synchronous thread and live turn.
// Capturing it in Task.Run/async continuations never transfers write authority.
public sealed class CharacterMutationLease : IDisposable
{
    private readonly CharacterCommandScheduler scheduler;
    private readonly CharacterCommandScheduler.ExecutionTurn turn;
    private readonly bool borrowed;
    private bool disposed;
    public OwnerKey Owner => turn.Identity.Owner;
    public long CommandOrdinal => turn.Identity.CommandOrdinal;
    public bool IsBorrowed => borrowed;

    internal CharacterMutationLease(CharacterCommandScheduler scheduler,
        CharacterCommandScheduler.ExecutionTurn turn, bool borrowed)
    { this.scheduler = scheduler; this.turn = turn; this.borrowed = borrowed; }

    public void AssertCurrent()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        scheduler.AssertTurn(turn);
    }

    public void Dispose()
    {
        if (disposed) return;
        AssertCurrent();
        scheduler.ReleaseLegacy(turn, borrowed);
        disposed = true;
    }
}
