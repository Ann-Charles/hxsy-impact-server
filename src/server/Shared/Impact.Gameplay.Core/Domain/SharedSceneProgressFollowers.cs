namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Cosmetic progression follower: no owned partner, team slot, combat stats,
    // loot claim, cooldown or synthetic Buff. Uses the existing owned motion/AOI.
    public void SynchronizeProgressFollower(ScenePlayerLease owner, bool enabled,
        CandidateEffectSummonCommand? source, SceneMapActionReservation? reservation = null)
    {
        lock (gate)
        {
            if (!TryPlayer(owner, out var player)) throw new InvalidDataException("Progress follower lost its owner.");
            if (reservation is not null) RequireMapBusinessOwner(owner, out player);
            else if (!mapInitializingPlayers.Contains(owner))
                throw new InvalidDataException("Progress follower requires entry initialization or its retained Map reservation.");
            if ((player.ProgressFollower is not null) == enabled) return;
            if (!enabled)
            {
                var previous = player.ProgressFollower!;
                player.ProgressFollower = null;
                if (reservation is null) RetireEidolonActor(previous);
                else reservation.RetainUntilRelease(() => { lock (gate) { RetireEidolonActor(previous); version++; } });
                version++;
                return;
            }
            var command = source ?? throw new InvalidDataException("Progress follower source is unavailable.");
            var placement = prepareEffectSummon?.Invoke(command)
                ?? throw new InvalidDataException("Progress follower placement is unqualified.");
            if (placement.RunSpeed is not > 0)
                throw new InvalidDataException("Progress follower has no current sourced movement speed.");
            while (generators.ContainsKey(nextTemporaryPlacementId)
                || actors.Values.Any(e => e.Actor.PlacementId == nextTemporaryPlacementId)) nextTemporaryPlacementId--;
            placement = placement with { PlacementId = nextTemporaryPlacementId--, Position = player.Actor.Position };
            registerEffectSummon!(placement.PlacementId, command);
            var pet = AddBiology(placement, placement.InitialLevel!.Value, placement.InitialMaxHp!.Value, null, null);
            pet.Actor = pet.Actor with { OwnerActorId = owner.ActorId };
            pet.EidolonMotionAt = elapsed;
            player.ProgressFollower = pet;
            if (reservation is not null)
            {
                var entity = Entity(pet);
                mapActorReservations.Add(entity, reservation.OperationId); mapBusinessUnpublishedBirths.Add(entity);
                reservation.RetainUntilRelease(() =>
                {
                    lock (gate) { RevealMapBusinessBirths(reservation.OperationId, [pet.Actor]); version++; }
                });
            }
            version++;
        }
    }

    private void RemoveProgressFollower(Entry player)
    {
        if (player.ProgressFollower is not { } pet) return;
        player.ProgressFollower = null; RetireEidolonActor(pet); version++;
    }

    private void AdvanceProgressFollowers()
    {
        foreach (var owner in actors.Values.Where(e => e.ProgressFollower is not null).ToArray())
        {
            var pet = owner.ProgressFollower!;
            if (!owner.Actor.IsAlive || MapActorRetiring(owner) || ActorClockReserved(owner) || ActorClockReserved(pet))
            { pet.EidolonMotionAt = elapsed; continue; }
            var age = elapsed - pet.EidolonMotionAt; pet.EidolonMotionAt = elapsed;
            AdvanceOwnedSummonMotion(pet, owner.Actor.Position, policy.PlayerAiRadius, age);
        }
    }
}
