using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeMultiStroke(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        var parts = new List<CandidateMultiStrokePart>();
        for (var i = 0; i < 6; i += 2)
        {
            if (p[i] is < 0 or > 100 || p[i + 1] is < 0 or > 999)
                throw new FormatException("multi-stroke-probability-or-rate-domain");
            parts.Add(new(checked((ushort)Integer(p[i])), checked((double)p[i + 1])));
        }
        // Native enchant flag0x4000 limits this command to the first part.
        // Its current behavior has not been mapped: do not infer from the bit.
        if ((definition.Flags & 0x4000) != 0)
            throw new FormatException("multi-stroke-special-parent-flag-unqualified");
        output.Once.Add(new CandidateEffectMultiStrokeCommand(macro.SourceSlot, definition.EffectId, parts.AsReadOnly()));
    }
}
