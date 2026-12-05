using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeLinearBlock(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        // Current zero-parameter7014 descriptions explicitly block linear skills.
        // P1=1 exists too; its distinct mode is not silently collapsed to zero.
        if (definition.Kind is not (1 or 2) || macro.Command!.Parameters.Any(value => value != 0))
            throw new FormatException("linear-block-kind-or-mode-unqualified");
        output.LinearBlocks.Add(new(macro.SourceSlot));
    }
}
