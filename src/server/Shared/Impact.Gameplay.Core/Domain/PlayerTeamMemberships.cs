namespace Impact.Server.Domain;

// Server-owned membership only. Chat and combat share this authority; a client
// target ID or proximity never establishes friendship. No party wire inference.
public sealed class PlayerTeamMemberships
{
    private readonly object gate = new();
    private readonly Dictionary<long, long> teams = new();

    public void Set(long characterId, long? team)
    {
        if (characterId <= 0 || team is < 0) throw new ArgumentOutOfRangeException(nameof(characterId));
        lock (gate)
            if (team is > 0 and var id) teams[characterId] = id;
            else teams.Remove(characterId);
    }

    public bool SameTeam(long first, long second)
    {
        lock (gate)
            return first == second || teams.TryGetValue(first, out var team)
                && teams.TryGetValue(second, out var other) && team == other;
    }

    public long? GetTeam(long characterId)
    {
        lock (gate) return teams.TryGetValue(characterId, out var team) ? team : null;
    }

    // Scene -> membership is the sole nested lock order. Writers never call
    // scenes while holding this gate. Keep selection and publication in one
    // synchronous admission, without a roster change halfway through a batch.
    internal IDisposable EnterAdmission()
    {
        Monitor.Enter(gate);
        return new Admission(gate);
    }

    private sealed class Admission(object gate) : IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Monitor.Exit(gate);
        }
    }
}
