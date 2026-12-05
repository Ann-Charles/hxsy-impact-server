using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeDeathProtection(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 1 or > short.MaxValue || p[1] is < 1 or > 100 || p.Skip(4).Any(v => v != 0))
            throw new FormatException("death-protection-count-percent-or-extra-controls-unqualified");
        var child = p[2] == 0 ? 0 : EffectId(p[2]);
        if (child != 0 && definitions.Get(child).Definition is null)
            throw new FormatException($"death-protection-child-unavailable/{child}");
        // V15 AEDA20/AED900 -> GetHurt A3D884..A3DC6F; current parameters
        // come from the canonical Impact row, not the old sample's constants.
        output.DeathProtections.Add(new(macro.SourceSlot, Integer(p[0]), checked((ushort)Integer(p[1])),
            child, Duration(p[3])));
    }
    private void DecodeTimesShield(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 0 or > int.MaxValue || p[1] is < 0 or > 100)
            throw new FormatException("times-shield-count-or-percent-domain");
        var broken = p[2] == 0 ? 0 : EffectId(p[2]);
        var expired = p[4] == 0 ? 0 : EffectId(p[4]);
        foreach (var id in new[] { broken, expired }.Where(id => id != 0))
            if (definitions.Get(id).Definition is null)
                throw new FormatException($"times-shield-follow-up-current-definition-missing/{id}");
        // B3AAF9/B3AA13 pass the integer duration unchanged to EffectToLife.
        // GetRestTime B47040 returns tenths; the rollback child level is1.
        output.Shields.Add(new(macro.SourceSlot, Integer(p[0]), checked((ushort)Integer(p[1])),
            broken, Duration(p[3]), expired, Duration(p[5])));
    }
}
