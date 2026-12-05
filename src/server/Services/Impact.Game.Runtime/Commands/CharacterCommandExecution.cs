namespace Impact.Server.Runtime;

// Starting a background loop is not a child business operation. Its timer,
// refill or save awaits must not capture the originating command's context or
// execution-local transaction reservation. Its future mutations use a new
// explicit owner entrance; this helper creates no per-command Task.Run.
public static class CharacterCommandExecution
{
    // This ambient value is a refusal guard only. It detects a continuation
    // that escaped its private context and tries to await a successor on the
    // same FIFO. It never permits mutation, borrowing or inline execution.
    private sealed record Reservation(CharacterCommandScheduler Scheduler, OwnerKey Owner, Guid CommandId);
    private static readonly AsyncLocal<Reservation?> reservation = new();

    internal static bool HasOwnerReservation(CharacterCommandScheduler scheduler, OwnerKey owner)
        => reservation.Value is { } current && ReferenceEquals(current.Scheduler, scheduler) && current.Owner == owner;

    internal static IDisposable EnterReservation(CharacterCommandScheduler scheduler, OperationTicket ticket)
    {
        var previous = reservation.Value;
        reservation.Value = new(scheduler, ticket.Owner, ticket.CommandId);
        return new ReservationScope(previous);
    }

    private sealed class ReservationScope(Reservation? previous) : IDisposable
    {
        public void Dispose() => reservation.Value = previous;
    }

    public static Task StartDetached(Func<Task> start) => StartDetachedCore(start);
    public static Task<T> StartDetached<T>(Func<Task<T>> start) => StartDetachedCore(start);

    private static TTask StartDetachedCore<TTask>(Func<TTask> start) where TTask : Task
    {
        ArgumentNullException.ThrowIfNull(start);
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            if (ExecutionContext.IsFlowSuppressed()) return start();
            using (ExecutionContext.SuppressFlow()) return start();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
