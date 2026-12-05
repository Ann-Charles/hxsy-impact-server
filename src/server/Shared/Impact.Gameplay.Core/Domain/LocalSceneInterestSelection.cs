namespace Impact.Server.Domain;

public sealed record LocalSceneInterestCandidate(uint ActorId, ScenePoint Position, bool Retained, bool MayEnter = true);

// Shared interest policy, independent of a native actor codec. Biology owns its
// published/fade membership; player business interest owns exact live leases.
public static class LocalSceneInterestSelection
{
    public static IReadOnlyList<uint> Select(IEnumerable<LocalSceneInterestCandidate> candidates,
        ScenePoint observer, LocalScenePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(candidates); ArgumentNullException.ThrowIfNull(policy);
        if (!float.IsFinite(observer.X) || !float.IsFinite(observer.Y)
            || !float.IsFinite(policy.SpawnRadius) || policy.SpawnRadius <= 0
            || !float.IsFinite(policy.DespawnRadius) || policy.DespawnRadius < policy.SpawnRadius
            || policy.MaximumVisibleActors is <= 0 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(policy), "Scene interest requires a finite observer and valid current AOI policy.");
        var enter = (double)policy.SpawnRadius * policy.SpawnRadius;
        var retain = (double)policy.DespawnRadius * policy.DespawnRadius;
        return candidates.Where(candidate => candidate.ActorId != 0
                && float.IsFinite(candidate.Position.X) && float.IsFinite(candidate.Position.Y))
            .Select(candidate => (Candidate: candidate, Distance: DistanceSquared(observer, candidate.Position)))
            .Where(value => value.Candidate.Retained ? value.Distance <= retain : value.Candidate.MayEnter && value.Distance <= enter)
            .OrderBy(value => value.Distance).ThenBy(value => value.Candidate.ActorId)
            .Take(policy.MaximumVisibleActors).Select(value => value.Candidate.ActorId).ToArray();
    }

    private static double DistanceSquared(ScenePoint left, ScenePoint right)
        => ((double)left.X - right.X) * ((double)left.X - right.X)
            + ((double)left.Y - right.Y) * ((double)left.Y - right.Y);
}
