using Impact.Service.Hosting;

internal static class ServiceApplicationRetirementTests
{
    internal static async Task Run()
    {
        var authenticationFailure = new InvalidDataException("original peer authentication rejection");
        var secondFailure = new IOException("second original startup failure");
        var observed = new List<Exception>();
        var startup = Task.WhenAll(Task.FromException(authenticationFailure), Task.FromException(secondFailure));
        await ServiceApplicationRetirement.ObserveProducerAsync(startup, CancellationToken.None, observed.Add);
        Require(observed.Single() is AggregateException original
            && original.Flatten().InnerExceptions.Contains(authenticationFailure)
            && original.Flatten().InnerExceptions.Contains(secondFailure), "Original startup failures were lost or rewritten.");

        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanupCount = 0;
        async Task StopAfterProducer()
        {
            var retirement = new ServiceApplicationRetirement();
            await retirement.CleanupAsync("observe startup", () => ServiceApplicationRetirement.ObserveProducerAsync(
                pending.Task, CancellationToken.None, observed.Add));
            await retirement.CleanupAsync("real resource", () => { cleanupCount++; return Task.CompletedTask; });
            retirement.RequireComplete();
        }
        var stopping = StopAfterProducer();
        Require(!stopping.IsCompleted && cleanupCount == 0, "A pending producer was treated as retired.");
        pending.SetException(authenticationFailure);
        await stopping;
        Require(cleanupCount == 1 && observed.Count == 2, "A settled startup fault blocked actual cleanup.");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await ServiceApplicationRetirement.ObserveProducerAsync(Task.FromCanceled(cancelled.Token), cancelled.Token,
            _ => throw new InvalidOperationException("Expected lifetime cancellation is not a producer fault."));
        try
        {
            await ServiceApplicationRetirement.ObserveProducerAsync(Task.FromCanceled(cancelled.Token), CancellationToken.None, observed.Add);
            throw new InvalidOperationException("Cancellation without actual shutdown was swallowed.");
        }
        catch (OperationCanceledException) { }

        var cleanup = new ServiceApplicationRetirement();
        var firstCleanupFailure = new IOException("first cleanup failure");
        var lastCleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task CompleteCleanup()
        {
            await cleanup.CleanupAsync("first", () => throw firstCleanupFailure);
            await cleanup.CleanupAsync("second", () => Task.FromException(secondFailure));
            await cleanup.CleanupAsync("remaining", () => { cleanupCount++; return lastCleanup.Task; });
            cleanup.RequireComplete();
        }
        var failedStop = CompleteCleanup();
        Require(cleanupCount == 2 && !failedStop.IsCompleted, "Cleanup stopped early or skipped an unfinished resource.");
        lastCleanup.SetResult();
        try
        {
            await failedStop;
            throw new InvalidOperationException("Cleanup errors became a successful stop.");
        }
        catch (AggregateException errors)
        {
            Require(errors.InnerExceptions.Count == 2 && errors.InnerExceptions[0].InnerException == firstCleanupFailure
                && errors.InnerExceptions[1].InnerException == secondFailure, "Cleanup failure identities were not retained.");
        }
        Console.WriteLine("PASS service application retirement: exact producer settlement, original faults, cancellation and complete failing cleanup.");
    }

    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }
}
