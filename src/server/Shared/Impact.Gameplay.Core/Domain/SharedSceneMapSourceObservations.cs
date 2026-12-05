namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // These original source capabilities delay only retirement. They neither
    // reserve combat/effect owners nor hide a mutable actor behind an image.
    private readonly Dictionary<Guid, (Entry Entry, ScenePlayerLease Lease)> mapSourceObservations = new();

    public SceneMapActionReservation? TryObserveMapSource(Guid operation, ScenePlayerLease lease)
    {
        if (operation == Guid.Empty) throw new ArgumentException("A source observation requires its original root.");
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || MapActorRetiring(player)
                || ActorReserved(player) || PlayerResourcesPending(lease)) return null;
            if (mapSourceObservations.ContainsKey(operation) || mapReservationCompletions.ContainsKey(operation))
                throw new InvalidDataException("A source observation cannot replace its original capability.");
            mapSourceObservations.Add(operation, (player, lease));
            var captured = player.Actor;
            return new(operation, lease, Array.AsReadOnly(new[] { new CombatEffectEntity(lease.ActorId, lease.Token) }), captured,
                inspect =>
                {
                    // Capture all source facts in one short scene turn. Later
                    // completion may update the application projection only.
                    lock (gate)
                    {
                        if (!mapSourceObservations.TryGetValue(operation, out var held) || held.Lease != lease
                            || !ReferenceEquals(held.Entry, player) || !TryPlayer(lease, out var live)
                            || !ReferenceEquals(live, player))
                            throw new InvalidDataException("The original observed source incarnation is no longer owned.");
                        var previous = executingMapReservation;
                        executingMapReservation = operation;
                        try { return inspect(); }
                        finally { executingMapReservation = previous; }
                    }
                }, _ =>
                {
                    lock (gate)
                    {
                        if (!mapSourceObservations.Remove(operation, out var held) || held.Lease != lease
                            || !ReferenceEquals(held.Entry, player))
                            throw new InvalidDataException("Source observation release changed its original owner.");
                    }
                }, isObservation: true);
        }
    }

    private bool OwnsMapSourceObservation(ScenePlayerLease lease, Entry player)
        => mapSourceObservations.TryGetValue(executingMapReservation, out var held)
            && held.Lease == lease && ReferenceEquals(held.Entry, player);

    private bool HasMapSourceObservation(Entry player)
        => mapSourceObservations.Values.Any(value => ReferenceEquals(value.Entry, player));
}
