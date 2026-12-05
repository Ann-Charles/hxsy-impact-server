using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeAttentionTransfer(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        // Current zero-input1124 sources include decoy/puddle taunt and hate
        // transfer. Local candidate: the exact living source becomes the BIO
        // target for this real effect instance. P1=1 has distinct team-hate
        // sources and remains unknown; do not turn it into the zero selector.
        if (macro.Command!.Parameters.Any(value => value != 0) || definition.Kind is not (1 or 2))
            throw new FormatException("attention-transfer-zero-selector-active-effect-unqualified");
        output.Once.Add(new CandidateEffectTauntCommand(macro.SourceSlot));
    }

    private void DecodeTaunt(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // Current repeated descriptions say the bearer attacks the source for
        // this effect's lifetime. Selector0 has no current behavioral evidence.
        if ((macro.Kind == 2124 ? p.Any(value => value != 0)
                : p[0] != 1 || p.Skip(1).Any(value => value != 0)) || definition.Kind != 2)
            throw new FormatException("taunt-selector-or-active-debuff-unqualified");
        output.Once.Add(new CandidateEffectTauntCommand(macro.SourceSlot));
    }

    private void DecodeThreat(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (definition.Kind != 2 || p[0] != decimal.Truncate(p[0]) || p[0] is < int.MinValue or > int.MaxValue
            || macro.Kind == 1125 && p[0] <= 0
            || p.Skip(1).Any(value => value != 0)) throw new FormatException("threat-flat-active-target-domain-unqualified");
        // Current1121 hostile roots contain1 and99999 (with taunt text), while
        // its development rows contain signed100. Local candidate: the hostile
        // single-value shape joins this flat once-only outlet. Kind1 and extra
        // inputs remain diagnosed, not inferred as a persistent percentage.
        // Current shield hostile roots use the same signed single-value family.
        // Current1125 single-value hostile children are named taunt/intimidate
        // (50631/53114). Local candidate: add the raw amount once to that exact
        // biology's source threat. This is independent of forced target2124.
        output.Once.Add(new CandidateEffectThreatCommand(macro.SourceSlot, checked((int)p[0])));
    }
}
