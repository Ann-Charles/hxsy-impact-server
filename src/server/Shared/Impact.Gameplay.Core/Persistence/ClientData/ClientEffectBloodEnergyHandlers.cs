using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeBloodEnergy(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (macro.Kind == 3032)
        {
            if (p[0] == 0 || p[1] is < 0 or > ushort.MaxValue || p[2] is < 0 or > ushort.MaxValue
                || p[3] is < 0 or > short.MaxValue || p[5] != 0)
                throw new FormatException("blood-energy-delta-or-removal-domain-unqualified");
            var first = checked((ushort)Integer(p[1])); var last = checked((ushort)Integer(p[2]));
            if (p[3] is not (0 or 99)) throw new FormatException("blood-energy-removal-mode-unqualified");
            var command = new CandidateEffectBloodEnergyCommand(macro.SourceSlot, Integer(p[0]),
                Math.Min(first, last), Math.Max(first, last), checked((ushort)Integer(p[3])), Integer(p[4]) == 0);
            output.Once.Add(command); output.Periodic.Add(command);
            return;
        }
        var count = macro.Kind == 3033 ? 3 : 2;
        if (macro.Kind == 3034 && p.Skip(4).Any(v => v != 0))
            throw new FormatException("blood-soul-extra-parameters-unqualified");
        var choices = new List<CandidateBloodSoulChoice>();
        for (var i = 0; i < count; i++)
        {
            var id = EffectId(p[i * 2]);
            var duration = Integer(p[i * 2 + 1]);
            if (id == 0 || duration is < 1 or > 9999 || definitions.Get(id).Definition is null)
                throw new FormatException("blood-soul-child-or-duration-unqualified");
            choices.Add(new(id, duration));
        }
        output.Once.Add(new CandidateEffectBloodSoulCommand(macro.SourceSlot,
            macro.Kind == 3033 ? (byte)1 : (byte)4, choices.AsReadOnly()));
    }
}
