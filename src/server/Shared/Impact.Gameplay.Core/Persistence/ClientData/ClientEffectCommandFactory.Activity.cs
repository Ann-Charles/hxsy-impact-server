using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeActivityChild(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p.Any(value => value != decimal.Truncate(value)) || p[0] is < 1 or > 3
            || p[1] is <= 0 or > uint.MaxValue || p[2] is < -2 or > int.MaxValue || p[2] == -1
            || p[3] is < 0 or > int.MaxValue || p[4] is <= 0 or > int.MaxValue || p[5] != 0)
            throw new InvalidDataException("activity-child-selector-duration-cooldown-or-positive-check-period-unqualified");
        var child = checked((uint)p[1]);
        if (definitions.Get(child).Definition is null) throw new InvalidDataException("activity-child-current-definition-unavailable/" + child);
        output.Once.Add(new CandidateEffectActivityChildCommand(macro.SourceSlot, checked((byte)p[0]), child,
            checked((int)p[2]), checked((int)p[3]), checked((int)p[4])));
    }
}
