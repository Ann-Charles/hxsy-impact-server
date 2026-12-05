namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private uint nextTemporaryPlacementId = uint.MaxValue;

    // Administrative births still use the ordinary actor allocator and lifecycle.
    // Presentation registration is pure and must not reenter the scene or transport.
    public IReadOnlyList<SharedSceneActor> SpawnTemporaryBiology(ScenePlayerLease source,
        LocalScenePlacement prototype, int count, Action<uint> registerPresentation,
        SceneMapActionReservation? commonReservation = null)
    {
        if (count is < 1 or > 20 || prototype.BiologyId is 0 or > ushort.MaxValue
            || prototype.InitialMaxHp is null or 0 || prototype.InitialLevel is null or 0
            || prototype.DeathCleanupProfile is null || !prototype.IsOffensiveTarget)
            throw new InvalidDataException("GM spawn requires 1..20 qualified ordinary monster definitions with HP, level and death lifecycle.");
        ArgumentNullException.ThrowIfNull(registerPresentation);
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive)
                throw new InvalidDataException("GM spawn requires a live current scene lease.");
            if (commonReservation is not null && (commonReservation.Source != source
                || commonReservation.OperationId != executingMapReservation))
                throw new InvalidDataException("GM spawn changed its actual common reservation.");
            if (nextBiologyActorId + (ulong)count > (ulong)uint.MaxValue + 1
                || nextTemporaryPlacementId < (uint)count)
                throw new InvalidDataException("Scene actor or placement identities exhausted.");
            var births = new List<SharedSceneActor>();
            if (commonReservation is not null)
                commonReservation.RetainUntilRelease(() => RevealMapBusinessBirths(commonReservation.OperationId, births));
            for (var i = 0; i < count; i++)
            {
                while (actors.Values.Any(entry => entry.Actor.PlacementId == nextTemporaryPlacementId)
                    || generators.ContainsKey(nextTemporaryPlacementId)) nextTemporaryPlacementId--;
                var placement = prototype with { PlacementId = nextTemporaryPlacementId--, Position = player.Actor.Position };
                registerPresentation(placement.PlacementId);
                var actorId = checked((uint)nextBiologyActorId);
                var ai = placement.AiProfile is { } profile ? new SceneOrdinaryAiController(placement, profile, policy) : null;
                AddBiology(placement, placement.InitialLevel!.Value, placement.InitialMaxHp!.Value, ai, null);
                if (commonReservation is not null)
                {
                    var entity = Entity(actors[actorId]);
                    mapActorReservations.Add(entity, commonReservation.OperationId);
                    mapBusinessUnpublishedBirths.Add(entity);
                }
                births.Add(actors[actorId].Actor);
            }
            return births.AsReadOnly();
        }
    }
}
