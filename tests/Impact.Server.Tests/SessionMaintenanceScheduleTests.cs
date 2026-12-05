using Impact.Server.Hosting;

internal static class SessionMaintenanceScheduleTests
{
    internal static async Task ResponsibilityIsolation()
    {
        var clock = new ManualClock();
        var failures = 0;
        var attempts = 0;
        var healthy = 0;
        var schedule = new SessionMaintenanceSchedule(error => error is IOException,
            (_, _) => failures++, clock);
        Task Failing() { attempts++; throw new IOException("Transient storage failure."); }
        await schedule.RunAsync("A", Failing);
        await schedule.RunAsync("B", () => { healthy++; return Task.CompletedTask; });
        await schedule.RunAsync("A", Failing);
        Require(attempts == 1 && failures == 1 && healthy == 1, "Failure crossed duty or retry deadline.");
        clock.Advance(TimeSpan.FromSeconds(1));
        await schedule.RunAsync("A", () => { attempts++; return Task.CompletedTask; });
        await schedule.RunAsync("A", () => { attempts++; return Task.CompletedTask; });
        Require(attempts == 3, "Successful retry did not clear its deadline.");
        try
        {
            await schedule.RunAsync("fatal", () => throw new InvalidOperationException("Fatal duty failure."));
            throw new Exception("Fatal error was swallowed.");
        }
        catch (InvalidOperationException) { }
    }

    private sealed class ManualClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        internal void Advance(TimeSpan elapsed) => timestamp += elapsed.Ticks;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
