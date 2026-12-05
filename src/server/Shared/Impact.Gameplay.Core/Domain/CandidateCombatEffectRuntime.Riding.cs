namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    internal (CandidateCombatEffectInstance Instance, CandidateRideCommand Ride)? ReadRide(CombatEffectEntity owner)
    {
        if (!owners.TryGetValue(owner, out var state)) return null;
        foreach (var instance in state.Effects.Snapshot.OrderByDescending(i => i.AppliedAt))
            if (ProgramOf(instance)?.Rides is { Count: 1 } rides) return (instance, rides[0]);
        return null;
    }
}
