using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Impact.Server.Persistence;

internal static partial class MultiplayerProtocolLoadTests
{
    private sealed record PgObservation(DateTimeOffset At, int Players, string Layout, string Phase, long Active,
        long LockWaiting, double LongestLockWaitMs, long IdleInTransaction,
        IReadOnlyList<Impact.Server.Persistence.Postgres.PostgresPoolLaneStatus> Lanes, string? Error);

    private static async Task ObservePg(BusinessDatabaseTarget observer, BusinessDatabaseTarget measured,
        int players, string layout, Func<string> phase, ConcurrentQueue<PgObservation> values, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            do
            {
                await Task.Run(() =>
                {
                    try
                    {
                        using var db = BusinessDatabase.Open(observer, readOnly: true); db.DefaultTimeout = 2;
                        using var command = db.CreateCommand();
                        command.CommandText = """
                            SELECT count(*) FILTER(WHERE state='active'),
                                count(*) FILTER(WHERE wait_event_type='Lock'),
                                coalesce(max(extract(epoch FROM (clock_timestamp()-query_start))*1000)
                                    FILTER(WHERE wait_event_type='Lock'),0)::double precision,
                                count(*) FILTER(WHERE state='idle in transaction')
                            FROM pg_stat_activity WHERE datname=current_database() AND pid<>pg_backend_pid()
                                AND application_name='hxsy-pg-foundation';
                            """;
                        using var read = command.ExecuteReader(); read.Read();
                        values.Enqueue(new(DateTimeOffset.UtcNow, players, layout, phase(), read.GetInt64(0), read.GetInt64(1),
                            read.GetDouble(2), read.GetInt64(3), measured.Pool!.CapacityStatus, null));
                    }
                    catch (Exception error)
                    {
                        values.Enqueue(new(DateTimeOffset.UtcNow, players, layout, phase(), 0, 0, 0, 0,
                            measured.Pool!.CapacityStatus, error.GetType().Name));
                    }
                }, token);
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private static Task WriteManifest(string output, string prefix, IReadOnlyList<Role> roles, int[] counts, int rounds) =>
        File.WriteAllTextAsync(Path.Combine(output, "protocol-manifest.json"), JsonSerializer.Serialize(new
        {
            Prefix = prefix, Counts = counts, Rounds = rounds,
            GeneratorProcessId = Environment.ProcessId, ExistingLocalServer = ExistingLocalServer(),
            Accounts = roles.Select(r => new { r.Character.AccountId, CharacterId = r.Character.Id, r.Character.Name }).ToArray(),
            Scope = "Real loopback TCP, RSA/RC4, GameConnection.ReceiveAsync and ZoneSession; precreated authenticated role fixtures.",
            Limits = new[] { "No Login/World ticket flow; no real rendered client acceptance.",
                "Canonical Impact catalogs; controlled S002 placements and 100000000 target HP; monster attacking AI omitted.",
                "Completion marker measures native handler completion; success requires native result or inspected scene state where available.",
                "Same process client generator; observer pg_stat_activity aggregates all hxsy-pg-foundation sessions in the shared database.",
                "An existing LocalServer on this same development database contributes to PG aggregates. Its recorded PID is included separately; no server restart or process isolation is performed.",
                "No threshold PASS claim; handled/unconfirmed are distinct from gameplay success. Command counts are not SQL latency." },
            Source = new { ClientSha256 = Impact.Server.Domain.PlayerCombatCacheSnapshot.ClientSha256, IndexSha256 = IndexHash }
        }, Json), Encoding.UTF8);

    private static object ExistingLocalServer()
    {
        // Read just the process identity, never export the state file or options.
        try
        {
            using var state = JsonDocument.Parse(File.ReadAllText("work/runtime/local-server.json"));
            var pid = state.RootElement.GetProperty("processId").GetInt32();
            bool alive;
            try { using var process = Process.GetProcessById(pid); alive = !process.HasExited; }
            catch (ArgumentException) { alive = false; }
            return new { RecordedProcessId = (int?)pid, ProcessIsRunning = alive,
                IdentityEvidence = "work/runtime/local-server.json PID; process presence checked, command line and database connection not independently inspected" };
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return new { RecordedProcessId = (int?)null, ProcessIsRunning = false, IdentityEvidence = error.GetType().Name };
        }
    }

    private static string Assessment(Sample[] samples, PgObservation[] observations, string[] failures)
    {
        if (failures.Length != 0 || samples.Any(s => s.Outcome is "failure" or "timeout")) return "failed";
        if (samples.Length == 0 || observations.Length == 0 || observations.Any(o => o.Error is not null)
            || samples.Any(s => s.Outcome is "unconfirmed" or "handled" or "pending-at-unlock")) return "inconclusive";
        // Legitimate cooldown/qualification refusals remain distinct, but an
        // operation with no positive evidence in a stair cannot qualify coverage.
        if (samples.GroupBy(s => new { s.Players, s.Layout, s.Operation })
            .Any(g => !g.Any(s => s.Outcome == "success"))) return "inconclusive";
        return "observations-complete";
    }

    private static async Task WriteReports(string output, ConcurrentQueue<Sample> samples,
        ConcurrentQueue<PgObservation> observations, ConcurrentQueue<string> failures)
    {
        var snapshot = samples.ToArray();
        var pg = observations.ToArray();
        var errors = failures.ToArray();
        await File.WriteAllLinesAsync(Path.Combine(output, "protocol-samples.jsonl"), snapshot.Select(s => JsonSerializer.Serialize(s)), Encoding.UTF8);
        await File.WriteAllLinesAsync(Path.Combine(output, "protocol-pg-observations.jsonl"),
            pg.Select(s => JsonSerializer.Serialize(s)), Encoding.UTF8);
        var summary = snapshot.GroupBy(s => new { s.Players, s.Layout, s.Phase, s.Role, s.Operation, s.Outcome })
            .Select(g =>
            {
                var values = g.Select(v => v.Milliseconds).Order().ToArray();
                double P(double percentile) => values[Math.Clamp((int)Math.Ceiling(values.Length * percentile) - 1, 0, values.Length - 1)];
                return new { g.Key, Count = values.Length, Outcomes = g.GroupBy(s => s.Outcome).ToDictionary(v => v.Key, v => v.Count()),
                    P50Ms = P(.50), P95Ms = P(.95), P99Ms = P(.99), MaxMs = values[^1] };
            }).ToArray();
        await File.WriteAllTextAsync(Path.Combine(output, "protocol-summary.json"), JsonSerializer.Serialize(new
        {
            Updated = DateTimeOffset.UtcNow, Samples = snapshot.Length, Failures = errors,
            Assessment = Assessment(snapshot, pg, errors),
            AssessmentMeaning = "observations-complete only means every measured operation has positive evidence without failures or unconfirmed samples; it is not rendered-client acceptance or a latency SLA pass.",
            LatencyDefinition = "Encrypted client send through harness completion marker after the real native handler returns.",
            Results = summary
        }, Json), Encoding.UTF8);
    }
}
