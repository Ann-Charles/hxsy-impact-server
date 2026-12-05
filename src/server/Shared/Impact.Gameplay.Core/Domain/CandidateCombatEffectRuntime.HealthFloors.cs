namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    public bool HasHealthFloor(CombatEffectEntity target) => owners.TryGetValue(target, out var owner)
        && Floors(owner).Any();

    private IEnumerable<(CandidateCombatEffectInstance Instance, CandidateEffectHealthFloorCommand Command)> Floors(Owner owner)
        => owner.Effects.Snapshot.SelectMany(instance => (instance.Definition.RuntimeProgram ?? programs(instance.Definition.EffectId).Program)
            ?.HealthFloors.Select(command => (instance, command)) ?? []);

    private static uint FloorValue(CandidateEffectHealthFloorCommand command, uint maximum)
        => command.Mode == 1 ? Math.Max(1u, checked((uint)((ulong)maximum * command.Value / 100)))
            : Math.Min(maximum, command.Value);

    public uint PreviewHealthFloor(CombatEffectEntity target, uint current, uint maximum, uint damage)
    {
        if (!owners.TryGetValue(target, out var owner)) return damage;
        var floor = Floors(owner).Select(value => FloorValue(value.Command, maximum)).DefaultIfEmpty().Max();
        return Math.Min(damage, current > floor ? current - floor : 0);
    }

    private uint LimitHealthDamage(Work work, CombatEffectEntity target, uint before, uint maximum, uint damage)
    {
        var floors = Floors(work.Owners[target]).ToArray();
        if (floors.Length == 0) return damage;
        var floor = floors.Max(value => FloorValue(value.Command, maximum));
        var actual = Math.Min(damage, before > floor ? before - floor : 0);
        // A threshold guard is consumed by the cut that reaches it. Its End
        // program installs the next stage through the existing lifecycle; a
        // permanent floor here would make the final authored stage immortal.
        // This is a current-data server candidate, not V15 CEC_HPLimit.
        work.PreparedHealth[target] = before - actual;
        var reached = floors.Where(value => damage > 0 && before - actual <= FloorValue(value.Command, maximum)).ToArray();
        foreach (var instance in reached.Select(value => value.Instance).DistinctBy(value => value.InstanceId))
        {
            var owner = work.Write(target);
            Cleanup(work, target, owner, owner.Effects.RemoveInstance(instance.InstanceId));
        }
        foreach (var (instance, command) in reached)
        {
            if (command.ChildId == 0) continue;
            var child = ApplyRoot(work, new(command.ChildId, instance.Caster, target, instance.Level, 1, command.DurationTenths), work.Now);
            if (!child.Accepted && !child.Suppressed) throw new Gap($"health-floor-child/{command.ChildId}: {child.Reason}");
        }
        return actual;
    }
}
