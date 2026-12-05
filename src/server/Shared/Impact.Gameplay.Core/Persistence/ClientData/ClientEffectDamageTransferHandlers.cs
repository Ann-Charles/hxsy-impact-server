using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeDamageTransfer(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // Current51410/53120/61987 describe transfer to the formal effect's
        // source and share P2=1. P2=0 and extra controls remain unqualified;
        // neither a known-stack marker nor the recipient identifies a caster.
        if (definition.Kind != 1 || p[0] is < 1 or > 100 || p[0] != decimal.Truncate(p[0])
            || p[1] != 1 || p.Skip(2).Any(value => value != 0))
            throw new FormatException("damage-transfer-kind-rate-mode-unqualified");
        output.DamageTransfers.Add(new(macro.SourceSlot, (ushort)p[0], (ushort)p[1]));
    }
}
