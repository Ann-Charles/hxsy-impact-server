using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeCharmCondition(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 1 or > ushort.MaxValue || p[0] != decimal.Truncate(p[0])
            || p.Skip(1).Any(value => value != 0))
            throw new FormatException("charm-level-condition-parameters-unqualified");
        // Current descriptions express a target level bound (#B1$100).
        // Local policy: the effect reference level is that bound, capped by
        // the original maximum. The raw999 sentinel remains raw provenance;
        // this does not rename its dictionary field or claim an official formula.
        output.ActorConditions.Add(new(macro.SourceSlot, 0, 0, 0)
        { MaximumLevel = checked((ushort)p[0]), BoundToEffectLevel = true, RequiresCharmableBiology = true });
    }

    private void DecodeCharm(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (definition.Kind != 2 || p[0] != 0 || p[1] is < 1 or > ushort.MaxValue
            || p[1] != decimal.Truncate(p[1]) || p.Skip(2).Any(value => value != 0))
            throw new FormatException("charm-action-or-level-controls-unqualified");
        // All current described charm/recruit roots use this full shape.
        // The separate2010 action-shaped rows remain diagnosed rather than
        // being converted into the same control by a sampled-ID exception.
        output.ActorConditions.Add(new(macro.SourceSlot, 0, 0, 0)
        { MaximumLevel = checked((ushort)p[1]), RequiresCharmableBiology = true });
        output.Once.Add(new CandidateEffectCharmCommand(macro.SourceSlot, checked((ushort)p[1])));
    }
}
