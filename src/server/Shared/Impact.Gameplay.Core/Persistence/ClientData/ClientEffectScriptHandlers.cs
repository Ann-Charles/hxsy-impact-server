using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeActorCondition(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p.Any(v => v != decimal.Truncate(v)) || p[0] is < 0 or > ushort.MaxValue
            || p[1] is < 0 or > ushort.MaxValue || p[2] != 0 || p[3] != 0 || p[4] is < 0 or > 5 || p[5] is < 0 or > 100)
            throw new FormatException("actor-condition-level-or-controls-unqualified");
        var first = checked((ushort)p[0]); var last = checked((ushort)p[1]);
        if (first != 0 && last == 0) last = first;
        if (last != 0 && first == 0) first = last;
        if (first > last || first == 0 && p[4] == 0 && p[5] == 0) throw new FormatException("actor-condition-empty-range");
        // Current6024 P6 is corroborated by low-HP event descriptions across
        //20/30/40% rows. Strictly below is the explicit local boundary policy.
        output.ActorConditions.Add(new(macro.SourceSlot, first, last, checked((ushort)p[4]))
            { HpBelowPercent = checked((ushort)p[5]) });
    }

    private void DecodeScriptText(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 1 or > uint.MaxValue || p[1] is < 0 or > ushort.MaxValue || p.Skip(2).Any(v => v != 0))
            throw new FormatException("script-text-parameters-unqualified");
        var id = EffectId(p[0]);
        var text = definitions.ReadScreenText(id) ?? throw new InvalidDataException($"script-text/{id}-unavailable");
        if (macro.Kind == 1077) output.Once.Add(new CandidateEffectScreenMessageCommand(macro.SourceSlot, id, text, checked((ushort)Integer(p[1]))));
        else output.Once.Add(new CandidateEffectSayCommand(macro.SourceSlot, text));
    }

    private void DecodeHealthFloor(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // Current 7022 is NOT V15 CEC_HPLimit (which heals below a threshold).
        // Current resource names/rows distinguish percentage mode1 and HP mode2.
        // The floor and one boundary child below are an explicit server candidate.
        if (p.Any(v => v != decimal.Truncate(v)) || p[0] is not (1 or 2)
            || p[1] < 1 || p[1] > (p[0] == 1 ? 100 : ushort.MaxValue) || p[2] < 0
            || p[4] != 0 || p[5] != 0 || p[2] == 0 && p[3] != 0)
            throw new FormatException("health-floor-mode-or-controls-unqualified");
        var child = p[2] == 0 ? 0u : EffectId(p[2]);
        var duration = Integer(p[3]);
        if (child != 0 && (duration < -2 || duration == 0 || definitions.Get(child).Definition is null))
            throw new FormatException("health-floor-child-unavailable");
        output.HealthFloors.Add(new(macro.SourceSlot, checked((ushort)p[0]), checked((ushort)p[1]), child, duration));
    }
}
