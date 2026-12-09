namespace Impact.Server.Hosting;

// Retains admitted business frames after the input pump advances its cursor.
// Factories only decode/admit to the common owner scheduler; they never execute
// legacy algorithms on the receiver and never create a Task.Run per request.
internal sealed class ConnectionGameplayDispatch(Action<Exception> failed)
{
    private readonly object gate = new();
    private readonly Dictionary<long, (Task Task, long Bytes)> pending = new();
    private TaskCompletionSource changed = Signal();
    private long sequence, bytes;
    private bool closed;
    private Exception? failure;
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private void Pulse() { var previous = changed; changed = Signal(); previous.TrySetResult(); }

    internal bool TrySubmit(long retainedBytes, Func<Task> admit)
    {
        long id;
        lock (gate)
        {
            if (closed || failure is not null) return false;
            if (retainedBytes < 0 || retainedBytes > 2 * 1024 * 1024 - bytes || pending.Count >= 256)
                throw new InvalidDataException("The connection gameplay admission budget is exhausted.");
            id = ++sequence; bytes += retainedBytes;
            pending.Add(id, (Task.CompletedTask, retainedBytes));
        }
        Task operation;
        try { operation = admit() ?? throw new InvalidOperationException("Gameplay admission returned no task."); }
        catch (Exception error) { Completed(id, error); return true; }
        lock (gate) if (pending.TryGetValue(id, out var retained)) pending[id] = (operation, retained.Bytes);
        _ = operation.ContinueWith(static (completed, boxed) =>
        {
            var registration = ((ConnectionGameplayDispatch Owner, long Id))boxed!;
            Exception? error = completed.IsCanceled ? new OperationCanceledException("The admitted gameplay operation was cancelled.")
                : completed.Exception?.GetBaseException();
            registration.Owner.Completed(registration.Id, error);
        }, (this, id), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return true;
    }

    private void Completed(long id, Exception? error)
    {
        var notify = false;
        lock (gate)
        {
            if (!pending.Remove(id, out var retained)) return;
            bytes -= retained.Bytes;
            if (error is not null && failure is null) { failure = error; closed = true; notify = true; }
            Pulse();
        }
        if (notify) failed(error!);
    }

    internal async Task DrainAsync(CancellationToken cancellationToken = default, bool close = false,
        int? timeoutMilliseconds = 5000)
    {
        if (timeoutMilliseconds is <= 0) throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds));
        var deadline = timeoutMilliseconds is { } duration ? checked(Environment.TickCount64 + duration) : long.MaxValue;
        while (true)
        {
            Task waiting;
            lock (gate)
            {
                if (close) closed = true;
                if (pending.Count == 0) return;
                waiting = changed.Task;
            }
            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) throw new TimeoutException("Connection gameplay operations remain live during lifecycle drain.");
            if (timeoutMilliseconds is null) await waiting.WaitAsync(cancellationToken);
            else await waiting.WaitAsync(TimeSpan.FromMilliseconds(remaining), cancellationToken);
        }
    }
}
