using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private static void DecodeRide(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission plan)
    {
        _ = definition;
        var p = macro.Command!.Parameters;
        if (p.Any(value => decimal.Truncate(value) != value) || p[0] is <= 0 or > int.MaxValue || p[1] is < 0 or > 3 || p[2] is < 0 or > int.MaxValue
            || p[3] != 0 || p[4] is < 0 or > 127 || p[5] != 0)
            throw new InvalidDataException("ride-parameters-unqualified (pic/mode/range/behavior/seats/selector)");
        plan.Rides.Add(new(macro.SourceSlot, checked((uint)p[0]), (byte)(p[1] == 3 ? 1 : p[1]),
            checked((int)p[2]), checked((byte)Math.Max(1, p[4])), p[1] == 3));
    }
}
