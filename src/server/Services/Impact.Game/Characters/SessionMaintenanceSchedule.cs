namespace Impact.Server.Hosting;

// A failed responsibility has its own retry deadline. The caller still owns
// session ordering and each operation's receipt/commit semantics.
internal sealed class SessionMaintenanceSchedule(Func<Exception, bool> retryable,
    Action<string, Exception> fault, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<string, long> failures = new(StringComparer.Ordinal);

    internal async Task RunAsync(string responsibility, Func<Task> operation)
    {
        if (failures.TryGetValue(responsibility, out var failedAt)
            && clock.GetElapsedTime(failedAt) < TimeSpan.FromSeconds(1)) return;
        try
        {
            await operation();
            failures.Remove(responsibility);
        }
        catch (Exception error) when (retryable(error))
        {
            failures[responsibility] = clock.GetTimestamp();
            fault(responsibility, error);
        }
    }
}
