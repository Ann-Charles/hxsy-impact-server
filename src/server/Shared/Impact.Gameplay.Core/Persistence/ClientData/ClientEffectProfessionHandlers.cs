using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeProfessionResource(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (macro.Kind is 3032 or 3033 or 3034)
        { DecodeBloodEnergy(definition, macro, output); return; }
        if (macro.Kind == 7016)
        {
            if (p.Take(3).Any(v => v is < 1 or > ushort.MaxValue) || p.Skip(3).Any(v => v != 0) || p[0] > p[1])
                throw new FormatException("summon-modifier-template-range-unqualified");
            output.PetModifiers.Add(new(macro.SourceSlot, checked((ushort)Integer(p[0])),
                checked((ushort)Integer(p[1])), checked((ushort)Integer(p[2]))));
        }
        else if (macro.Kind == 2136)
        {
            // V15 Decode2136 -> optional Transform(p1), AttrForm(p2).
            // Only the complete non-transform form family is qualified here.
            if (p[0] != 0 || p.Skip(2).Any(v => v != 0) || p[1] is < 1 or > 16)
                throw new FormatException("form-transform-or-extra-controls-unqualified");
            output.Forms.Add(new(macro.SourceSlot, checked((ushort)Integer(p[1]))));
        }
        else if (macro.Kind == 3025)
        {
            if (p[0] == 0 || p.Skip(1).Take(3).Any(v => v is < 0 or > short.MaxValue) || p[5] != 0)
                throw new FormatException("grudge-delta-or-removal-domain-unqualified");
            var first = checked((ushort)Integer(p[1])); var last = checked((ushort)Integer(p[2]));
            var command = new CandidateEffectGrudgeCommand(macro.SourceSlot, Integer(p[0]),
                Math.Min(first, last), Math.Max(first, last), checked((ushort)Integer(p[3])), p[4] == 0);
            output.Once.Add(command);
            output.Periodic.Add(command);
        }
        else if (macro.Kind == 3029)
        {
            if (p[0] is < -5 or > 5 || p[0] == 0 || p.Skip(1).Any(v => v != 0))
                throw new FormatException("shuriken-energy-delta-or-extra-controls-unqualified");
            output.Once.Add(new CandidateEffectShurikenEnergyCommand(macro.SourceSlot, Integer(p[0])));
        }
        else if (macro.Kind == 3027)
        {
            if (p.Skip(1).Any(v => v != 0)) throw new FormatException("holy-charge-extra-controls-unqualified");
            output.Once.Add(new CandidateEffectHolySwordChargeCommand(macro.SourceSlot, Integer(p[0])));
        }
        else
        {
            if (p.Any(v => v is < 0 or > ushort.MaxValue)) throw new FormatException("cooldown-reset-skill-domain");
            var skills = p.Where(v => v != 0).Select(v => checked((ushort)Integer(v))).ToArray();
            if (skills.Length == 0) throw new FormatException("cooldown-reset-skill-list-empty");
            output.Once.Add(new CandidateEffectCooldownResetCommand(macro.SourceSlot, skills));
        }
    }
}
