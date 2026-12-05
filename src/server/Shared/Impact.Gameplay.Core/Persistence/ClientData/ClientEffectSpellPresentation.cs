using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeSpellPresentation(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.RawParameters;
        if (p.Count != 6 || !ushort.TryParse(p[0], out var skill) || skill == 0 || !definitions.HasCurrentSpell(skill)
            || p[5] is not ("" or "0")) throw new FormatException("spell-presentation-input-domain");
        uint ReadActor(string raw)
        {
            if (raw is "" or "0") return 0;
            if (raw.StartsWith('s') && uint.TryParse(raw.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var fx)
                && fx <= int.MaxValue && definitions.HasActorPresentation((int)fx)) return fx;
            throw new FormatException($"spell-presentation-resource-unqualified:{raw}");
        }
        uint ReadExecution(string raw)
        {
            if (raw is "" or "0") return 0;
            if (raw[0] == 'E' && uint.TryParse(raw.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var fx)
                && fx is > 0 and <= 0xFFFFFF && raw == "E" + fx.ToString(CultureInfo.InvariantCulture)
                && definitions.HasDynamicPresentation((int)fx)) return fx;
            throw new FormatException($"spell-execution-presentation-resource-unqualified:{raw}");
        }
        // Current27 source slots use actor-s references in P2/P4/P5 and
        // dynamic-E references in P3. S23983 reader14113E190/owner1404CF120
        // retain four separate DWORD fields; enable1/rollback0 is unchanged.
        var command = new CandidateEffectSpellPresentationCommand(macro.SourceSlot, skill,
            ReadActor(p[1]), ReadExecution(p[2]), ReadActor(p[3]), ReadActor(p[4]), true);
        output.Once.Add(command); output.End.Add(command with { Enabled = false });
    }
}
