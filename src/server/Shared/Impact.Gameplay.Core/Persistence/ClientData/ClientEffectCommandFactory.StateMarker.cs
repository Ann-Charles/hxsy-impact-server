using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeStateMarker(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        // Local server mapping for current marker-form 2003(1,0,0,0,0,0).
        // The common effect instance owns stack, lifetime and CheckBuff facts;
        // there is no independent stat/control operation to invent here.
        var p = macro.Command!.Parameters;
        if (definition.Kind != 1 || definition.EventMacroSlots.Contains(macro.SourceSlot)
            || p[0] != 1 || p.Skip(1).Any(value => value != 0))
            throw new FormatException("state-marker-2003-unsupported-shape");
    }
}
