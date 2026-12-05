namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private bool EidolonWithinOwnerLeash(Entry owner, ScenePoint position)
        => float.IsFinite(policy.EidolonRecallDistance) && policy.EidolonRecallDistance > 0
            && LocalScenePatrolPosition.DistanceSquared(owner.Actor.Position, position)
                <= policy.EidolonRecallDistance * policy.EidolonRecallDistance;

    // Current C_Parameter has no identified follow/recall threshold. Thirty
    // scene units is an explicit local Map policy, not an official formula.
    // Only real Eidolons enter this path; traps and profession summons keep
    // their own movement/lifetime rules.
    private bool KeepEidolonNearOwner(Entry pet, Entry owner)
    {
        var summon = pet.Summon!;
        if (ActorClockReserved(owner) || MapActorRetiring(owner))
        { summon.LastMotionAt = elapsed; return true; }
        var distance = policy.EidolonRecallDistance;
        if (!float.IsFinite(distance) || distance <= 0) return false;
        if (LocalScenePatrolPosition.DistanceSquared(pet.Actor.Position, owner.Actor.Position) <= distance * distance)
            return false;
        summon.LastMotionAt = elapsed;
        CancelOwnedSummonAction(pet);
        summon.CommandedTarget = null;
        StopOwnedSummonMotion(pet);
        // Defer while movement is controlled or another displacement owns it.
        // NoAttack/NoMagic alone do not immobilize a follower.
        if (sceneCollision is null || pet.IsMovingInvulnerable || !MovementAllowed(pet.CombatControls)
            || elapsed < pet.NativeFloatUntil || elapsed < pet.ForcedMoveUntil) return true;
        // Match S44113's 1/16 coordinate precision before collision admission.
        // Test the landing cell rather than walking the line through walls.
        var destination = new ScenePoint(MathF.Round(owner.Actor.Position.X * 16) / 16,
            MathF.Round(owner.Actor.Position.Y * 16) / 16);
        if (destination.X < 0 || destination.Y < 0 || destination.X > ushort.MaxValue / 16f
            || destination.Y > ushort.MaxValue / 16f || sceneCollision.IsBlocked(destination)) return true;
        var before = pet.Actor.Position;
        var revision = (pet.Actor.PatrolMotion?.Revision ?? 0) + 1;
        pet.Actor = pet.Actor with
        {
            Position = destination,
            PatrolMotion = new(destination, pet.Placement?.RunSpeed ?? 0, false, revision, -1),
            MovementStopSequence = pet.Actor.MovementStopSequence + 1
        };
        summon.LastApproachFailure = null;
        // Publish through the common ordered world journal. Existing observers
        // receive native mode101; new AOI observers spawn at the final position.
        var entity = Entity(pet);
        RecordWorldEffect(entity, entity, destination, 0, 0, null, authoritativeRelocation: true);
        version++;
        Console.WriteLine(FormattableString.Invariant($"[{DateTimeOffset.Now:O}] eidolon follow recall: actor={pet.Actor.ActorId}:{pet.Incarnation:N}, owner={summon.Owner.ActorId}:{summon.Owner.Token:N}, from={before.X:R},{before.Y:R}, to={destination.X:R},{destination.Y:R}, threshold={distance:R}, policy=local-map-distance"));
        return true;
    }
}
