using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeHurtCount(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[0] is < 1 or > short.MaxValue || p[3] is not (0 or 1) || p[4] is not (0 or 1) || p[5] != 0)
            throw new FormatException("hurt-count-controls-unqualified");
        var child = EffectId(p[1]);
        if (definitions.Get(child).Definition is null) throw new FormatException($"hurt-count-child-unavailable/{child}");
        // V15 8BC495 -> AF6160/AF7650: threshold, child, duration (0 ->
        // direct), participant switch, level0 switch. Counter belongs to bearer.
        output.Once.Add(new CandidateEffectHurtCountCommand(macro.SourceSlot, Integer(p[0]), child,
            p[2] == 0 ? -1 : Duration(p[2]), p[3] == 1, p[4] == 1));
    }

    private void DecodePetAttack(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p.Skip(1).Any(v => v != 0)) throw new FormatException("pet-instruction-extra-controls-unqualified");
        // V15 Decode1072 8B8757 emits PetInstruction literal100,P1;
        // Init B1ED90 maps that selector to a controller slot, not a count.
        var type = Integer(p[0]) switch
        {
            1 => 0, 2 => 5, 3 => 6, 4 => 11, 5 => 12, 6 => 13, 7 => 8, 8 => 14, 9 => 9,
            _ => throw new FormatException("pet-instruction-controller-selector-unqualified")
        };
        output.Once.Add(new CandidateEffectPetAttackCommand(macro.SourceSlot, (ushort)type));
    }

    private void DecodeFormulaHealthOnce(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (definition.Kind is not (1 or 2) || p.Take(4).Any(v => v is < short.MinValue or > short.MaxValue
            || v != decimal.Truncate(v)) || p.Skip(4).Any(v => v != 0)
            || p[0] > p[1] || p[2] > p[3] || p[0] * p[1] < 0 || p[2] * p[3] < 0)
            throw new FormatException("formula-hp-once-range-or-controls-unqualified");
        // V15 Decode1002 8BA406 emits HP P1 P2 mode1 P3 P4.
        // Mode1 selects SpellFormula original2 (#B2); 3001 uses original5.
        // Both reuse the public HP calculator, critical, shield and commit path.
        output.Once.Add(new CandidateEffectFormulaHealthCommand(macro.SourceSlot, definition.EffectId, definition.Kind,
            (short)p[0], (short)p[1], (short)p[2], (short)p[3], definitions.ReadCandidateOnceDamageBasis));
    }
}
