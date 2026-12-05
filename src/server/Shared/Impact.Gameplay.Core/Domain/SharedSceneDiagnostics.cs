using System.Diagnostics;
using Impact.Service.Transport;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private long diagnosticUpdateActorsCount;
    private long diagnosticUpdateActorsTicks;

    // Monotonic observation counters only. They do not acquire the world gate,
    // advance clocks, reset another caller's window or expose business state.
    public (long Count, long ElapsedTicks) ReadUpdateActorsDiagnostics()
        => (Interlocked.Read(ref diagnosticUpdateActorsCount), Interlocked.Read(ref diagnosticUpdateActorsTicks));

    private void UpdateActors()
    {
        // Modern Map advances the entire world exactly at its scheduled frame
        // boundary. Role operations and the individual combat phases consume
        // that committed clock; they must not run another full AI/effect turn.
        if (scheduledSnapshots) return;
        AdvanceActorsMeasured();
    }

    public void AdvanceScheduledFrame()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!scheduledSnapshots)
                throw new InvalidOperationException("Only a scheduled scene owner can advance a scheduled frame.");
            AdvanceActorsMeasured();
        }
    }

    private void AdvanceActorsMeasured()
    {
        if (!ServicePerformanceDiagnostics.Enabled) { UpdateActorsCore(); return; }
        var started = Stopwatch.GetTimestamp();
        try { UpdateActorsCore(); }
        finally
        {
            Interlocked.Add(ref diagnosticUpdateActorsTicks, Stopwatch.GetTimestamp() - started);
            Interlocked.Increment(ref diagnosticUpdateActorsCount);
        }
    }
}
