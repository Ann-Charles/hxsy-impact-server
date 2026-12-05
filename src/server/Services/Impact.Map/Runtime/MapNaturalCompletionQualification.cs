using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// The retained recipient admission, rather than the death's final attacker,
// owns the ordinary first-hit reward participant. Final-hit task credit is a
// separate exact source for the actual killer.
public static class MapNaturalCompletionQualification
{
    public static void Require(MapNaturalDeath source, CommonOperationIdentity completion, MapActorAdmission admission)
    {
        if (source.RewardOwner is not { } owner || completion.Owner != owner
            || completion.Actor != admission.Actor || admission.Owner != owner
            || completion.Actor.Scene != source.Scene)
            throw new InvalidDataException("Natural completion changed its actual recipient admission or scene incarnation.");
        if (!source.TaskOnly && source.Death.RewardOwnerCharacterId is { } tappedOwner)
        {
            if (tappedOwner != owner.Key.CharacterId)
                throw new InvalidDataException("Natural completion changed the original first-hit reward recipient.");
            return;
        }
        if (source.Death.KillerLease is not { } killer || completion.Actor.ActorId != killer.ActorId
            || completion.Actor.LeaseToken != killer.Token)
            throw new InvalidDataException("Natural task or untapped reward completion changed its actual killer incarnation.");
    }
}
