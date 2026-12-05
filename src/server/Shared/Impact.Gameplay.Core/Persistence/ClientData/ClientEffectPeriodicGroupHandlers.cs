using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeSiphon(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p.Take(2).Any(value => value is < 0 or > 100 || value != decimal.Truncate(value))
            || p.Skip(2).Any(value => value != 0))
            throw new FormatException("siphon-rate-or-extra-parameters-unqualified");
        output.Once.Add(new CandidateEffectSiphonCommand(macro.SourceSlot, definition.EffectId,
            checked((ushort)Math.Min(p[0], p[1])), checked((ushort)Math.Max(p[0], p[1]))));
    }
    private void DecodeSpellHit(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        var count = 0;
        for (var offset = 0; offset < 6; offset += 3)
        {
            if (p.Skip(offset).Take(3).All(v => v == 0)) continue;
            if (p[offset] is < 1 or > ushort.MaxValue || !definitions.HasCurrentSpellGroup((ushort)p[offset]))
                throw new FormatException("spell-hit-group-unqualified");
            var child = EffectId(p[offset + 1]);
            if (definitions.Get(child).Definition is null) throw new FormatException("spell-hit-child-current-definition-missing");
            output.SpellHits.Add(new(macro.SourceSlot, (ushort)p[offset], child, Duration(p[offset + 2])));
            count++;
        }
        if (count == 0 && !(definition.Kind == 1 && definition.PeriodTenths == 0 && definition.EventMacroSlots.Count == 0
            && definition.Macros.All(item => item.Kind == 2215 && item.Command?.Parameters is { Count: 6 } values
                && values.All(value => value == 0))))
            throw new FormatException("spell-hit-empty-group-vector");
    }
    private void DecodeDamageOnce(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (p[3] is < 0 or > 6 || p[4] is not (0 or 1))
            throw new FormatException("damage-once-element-level-domain");
        var control = CandidateDamageOnceCapabilities.Decode(p[5]);
        output.Once.Add(new CandidateEffectDamageOnceCommand(macro.SourceSlot, definition.EffectId,
            checked((short)Integer(p[0])), checked((ushort)Integer(p[1])), checked((short)Integer(p[2])),
            checked((short)Integer(p[3])), p[4] == 1, control, definitions.ReadCandidateOnceDamageBasis));
    }
    private void DecodeExpiryDamage(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        // Current1005 has no period; the same-family text explicitly describes
        // extra damage when time ends. Local candidate: reuse the qualified1003
        // numeric basis once at natural expiry, never on install or dispel.
        // Raw7 is retained as an explicit source-weapon-element candidate, not
        // a physical-zero default or a confirmed current server enum meaning.
        if (definition.Kind != 2 || definition.PeriodTenths != 0
            || p[0] < 0 || p[1] <= 0 || p[3] is < 0 or > 7 || p[4] is not (0 or 1))
            throw new FormatException("expiry-damage-active-hostile-no-period-domain-unqualified");
        output.End.Add(new CandidateEffectDamageOnceCommand(macro.SourceSlot, definition.EffectId,
            checked((short)Integer(p[0])), checked((ushort)Integer(p[1])), checked((short)Integer(p[2])),
            checked((short)Integer(p[3])), p[4] == 1, CandidateDamageOnceCapabilities.Decode(p[5]),
            definitions.ReadCandidateOnceDamageBasis)
            { NaturalExpiryOnly = true, SourceWeaponElement = p[3] == 7 });
    }
    private void DecodeSpellGroup(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        foreach (var row in ProjectSharedModifier(definition, macro).Contributions)
            output.SpellGroups.Add(new(macro.SourceSlot, row.Definition.Condition.SkillGroup!.Value, checked((int)row.Value)));
    }

    private AttributeMacroProjection ProjectSharedModifier(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var projection = PlayerAttributeMacroFactory.Project(definition with { Macros = [macro], EventMacroSlots = [] },
            new(AttributeSourceKind.Buff, "compile"), factory, spellGroupExists: definitions.HasCurrentSpellGroup,
            resolveSpellGroupSelector: definitions.ResolveCurrentSpellGroupSelector);
        if (!projection.Complete) throw new InvalidDataException(projection.Gaps[0].Reason);
        return projection;
    }

    private void DecodePeriodicHealth(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var p = macro.Command!.Parameters;
        if (macro.Kind == 3023)
        {
            // B372B0/B37A20: signed B5 coefficient and integer recovery
            // percentage, not a lower/upper damage range. Recovery may exceed100.
            if (definition.Kind != 2 || definition.CandidatePeriodTenths <= 0
                || p[0] is < short.MinValue or >= 0 || p[1] is < 0 or > int.MaxValue
                || p.Skip(2).Any(v => v != 0))
                throw new FormatException("periodic-siphon-sign-attack-or-extra-owner-unavailable");
            var rate = checked((short)Integer(p[0]));
            output.PeriodicHealth.Add(new(macro.SourceSlot, rate, rate)
                { CasterRecoveryRate = Integer(p[1]) });
            return;
        }
        var minimum = checked((short)Integer(p[0]));
        var maximum = checked((short)Integer(p[1]));
        if (macro.Kind == 3024)
        {
            if (p.Skip(2).Any(v => v != 0) || maximum < minimum || minimum < 0 && maximum > 0)
                throw new FormatException("periodic-max-hp-rate-domain-unavailable");
            if (definition.CandidatePeriodTenths == -1 && definition.Kind == 1)
            {
                output.Once.Add(new CandidateEffectPeriodicHealthAction(macro.SourceSlot, definition.EffectId,
                    0, minimum, maximum, 1, null) { EffectKind = definition.Kind, UsesTargetMaxHp = true });
                return;
            }
            if (definition.CandidatePeriodTenths <= 0) throw new FormatException("periodic-max-hp-rate-domain-unavailable");
            output.PeriodicHealth.Add(new(macro.SourceSlot, minimum, maximum) { UsesTargetMaxHp = true });
            return;
        }
        if (p[4] != 0 || p[5] != 0) throw new FormatException("periodic-health-extra-parameters-unavailable");
        var attackMinimum = checked((short)Integer(p[2]));
        var attackMaximum = checked((short)Integer(p[3]));
        // V15 enables this range only when both parameters are nonzero.
        // A one-sided or mixed-sign range is not silently omitted.
        if ((attackMinimum == 0) != (attackMaximum == 0) || attackMaximum < attackMinimum
            || attackMinimum < 0 && attackMaximum > 0
            || minimum < 0 && attackMaximum > 0 || maximum > 0 && attackMinimum < 0)
            throw new FormatException("periodic-health-attack-range-unqualified");
        // Current same-sign negative3001 rows also store endpoints in
        // descending numeric order. Preserve those raw signed values; only
        // a complete kind2 formula-only periodic graph may order its derived
        // random domain later. Other signs, kinds and extra terms stay gated.
        var candidateNegativeEndpoints = macro.Kind == 3001
            && CandidatePeriodicHealthMath.CanOrderCandidateNegativeEndpoints(definition.Kind,
                minimum, maximum, attackMinimum, attackMaximum);
        if (maximum < minimum && !candidateNegativeEndpoints || minimum < 0 && maximum > 0)
            throw new FormatException("periodic-health-signed-range-unqualified");
        if (definition.CandidatePeriodTenths <= 0)
            throw new FormatException("periodic-health-positive-period-required");
        output.PeriodicHealth.Add(new(macro.SourceSlot, minimum, maximum, attackMinimum, attackMaximum));
    }
}
