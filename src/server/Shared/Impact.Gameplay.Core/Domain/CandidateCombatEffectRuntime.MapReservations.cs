namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    [ThreadStatic] private static Guid executingMapReservation;
    private readonly HashSet<CombatEffectEntity> mapRetirementClocks = [];
    internal void PauseMapRetirementClock(object scene, CombatEffectEntity entity)
    {
        if (!ReferenceEquals(publishingScene, scene)) throw new InvalidDataException("Retirement clock belongs to another scene.");
        mapRetirementClocks.Add(entity);
    }
    internal void ForgetMapRetirementClock(object scene, CombatEffectEntity entity)
    {
        if (!ReferenceEquals(publishingScene, scene)) throw new InvalidDataException("Retirement clock belongs to another scene.");
        mapRetirementClocks.Remove(entity);
    }
    internal IDisposable? TryReserveMapOwners(object scene, Guid operation, IReadOnlyList<CombatEffectEntity> participants)
    {
        RequireNoBatchCommit();
        if (!ReferenceEquals(publishingScene, scene) || operation == Guid.Empty
            || participants.Any(entity => !owners.ContainsKey(entity) || storageReservations.ContainsKey(entity))) return null;
        foreach (var entity in participants) storageReservations.Add(entity, operation);
        return new MapScope(() =>
        {
            foreach (var entity in participants)
            {
                if (storageReservations.GetValueOrDefault(entity) != operation)
                    throw new InvalidDataException("Map effect reservation has a different original operation.");
                storageReservations.Remove(entity);
            }
        });
    }
    internal IDisposable EnterMapReservation(Guid operation)
    {
        var previous = executingMapReservation;
        executingMapReservation = operation;
        return new MapScope(() => executingMapReservation = previous);
    }
    private sealed class MapScope(Action release) : IDisposable
    {
        private bool disposed;
        public void Dispose() { if (disposed) return; disposed = true; release(); }
    }
}
