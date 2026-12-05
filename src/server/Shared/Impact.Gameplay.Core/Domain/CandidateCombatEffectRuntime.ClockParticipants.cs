namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // A finite plain attribute/control expiry only deletes already owned
    // producers. It needs no new participant discovery, whose unrelated
    // registration failures must not retain expired runtime markers forever.
    // Any periodic/End/shield follow-up keeps full graph/recipient admission.
    internal bool ClockRequiresParticipantDiscovery(CombatEffectEntity entity, TimeSpan now)
    {
        if (!owners.TryGetValue(entity, out var owner)) return true;
        if (owner.ActivityChecks.Values.Any(value => value.NextAt <= now)) return true;
        foreach (var id in owner.Clock.DueInstances(now))
        {
            if (!owner.Effects.TryGetInstance(id, out var instance) || ProgramOf(instance) is not { Gaps.Count: 0 } program)
                return true;
            if (program.PeriodicCommands.Count != 0 || program.PeriodicHealth.Count != 0 || program.End.Count != 0
                || program.Shields.Count != 0) return true;
        }
        return false;
    }

    internal string DescribeClockOwner(CombatEffectEntity entity, TimeSpan now)
    {
        if (!owners.TryGetValue(entity, out var owner)) return "runtime-owner-missing";
        var due = owner.Clock.DueInstances(now).ToHashSet();
        return $"runtimeRevision={revision}; faulted={faultedClocks.Contains(entity)}; reserved={OwnerClockReserved(entity, owner)}; "
            + $"reservation={storageReservations.GetValueOrDefault(entity):N}; controls=[{string.Join(',', ControlState(owner).Counts.Select(pair => $"{pair.Key}:{pair.Value}"))}]; "
            + $"roots=[{string.Join(';', owner.Effects.Snapshot.Select(instance => $"{instance.Definition.EffectId}/{instance.InstanceId:N}/"
                + $"end={instance.ExpiresAt}/due={due.Contains(instance.InstanceId)}/caster={instance.Caster.ActorId:X8}:{instance.Caster.Incarnation:N}/"
                + $"casterReservation={storageReservations.GetValueOrDefault(instance.Caster):N}"))}]";
    }
}
