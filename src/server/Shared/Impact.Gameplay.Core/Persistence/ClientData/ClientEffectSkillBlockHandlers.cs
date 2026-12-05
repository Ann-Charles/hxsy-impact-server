using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeSkillBlock(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p.Any(value => value is < 0 or > ushort.MaxValue || value != decimal.Truncate(value)))
            throw new FormatException("skill-block-id-vector-domain");
        var skills = p.Where(value => value != 0).Select(value => checked((ushort)value)).Distinct().ToArray();
        if (skills.Length == 0 || skills.Any(skill => !definitions.HasCurrentSpell(skill)))
            throw new FormatException("skill-block-current-spell-source-unavailable");
        // Current7015 rows10014/43452 explicitly forbid the listed abilities
        // while this source is held. No existing cast is replayed/interrupted
        // here; the ordinary source instance owns admission and expiry.
        output.SkillBlocks.Add(new(macro.SourceSlot, Array.AsReadOnly(skills)));
    }
}
