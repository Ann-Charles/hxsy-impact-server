using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

/// <summary>One hash-checked canonical source; current IDs are resolved by their
/// complete four-tier macro family, then independently supported by current
/// official buff observations. No V15 parameter ID is used as a runtime key.</summary>
public sealed class ClientCurrentFuryCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<LookupResult> definition = new(() => Load(resources));

    public bool TryGetDefinition(out CurrentFuryDefinition? value, out string? reason)
    {
        var result = definition.Value;
        value = result.Definition;
        reason = result.Reason;
        return value is not null;
    }

    public bool TryGetDamageInputs(CurrentFuryDamageEffect effect, ushort casterValidLevel,
        out CandidatePlayerSkillDamageInputs? inputs, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(effect);
        inputs = null;
        var source = resources.GetSourceInfo("C_SpellFormula.ini");
        var rows = resources.GetByClientId("C_SpellFormula.ini", casterValidLevel);
        if (casterValidLevel == 0 || source?.ColumnCount != 22 || rows.Count != 1
            || rows[0].ClientId != casterValidLevel || rows[0].Fields.Length != 22)
        { reason = "missing-current-caster-valid-level-formula"; return false; }
        try
        {
            // Current14125D250 maps original2 to formula record+4. The lookup
            // key is the server actor's valid level, not a learned skill rank.
            inputs = effect.ToDamageInputs(checked((int)Integer(rows[0].Fields[1])));
            reason = null;
            return true;
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidOperationException)
        { reason = error.Message; return false; }
    }

    public static bool TryQualifyAreaBiologyDefinition(SceneBiologyDefinition biology,
        out SceneBiologyPlayerCombatProfile? target, out string? reason)
        => CandidateFuryAreaTargetPolicy.TryCreate(biology, out target, out reason);

    private static LookupResult Load(ClientResourceCatalog resources)
    {
        try
        {
            var source = resources.GetSourceInfo("C_Enchant.ini");
            if (source?.ColumnCount != 63) return new(null, "missing-current-enchant-layout");
            var candidates = resources.GetAll("C_Enchant.ini").Where(row => row.Fields.Length == 63
                && row.Fields[9] == "2085" && row.Fields[16] == "2034"
                && row.Fields[10] is "1" or "2" or "3" or "5"
                && row.Fields[38].Length != 0 && row.Fields[30] == "7001"
                && row.Fields[31] == "6"
                && Enumerable.Range(11, 5).All(index => Number(row.Fields[index]) == 0)).ToArray();
            if (candidates.Length != 4) return new(null, "ambiguous-current-fury-family");
            var tiers = candidates.Select(row => ReadTier(resources, row)).OrderBy(tier => tier.AttackPercent).ToArray();
            if (!tiers.Select(tier => tier.AttackPercent).SequenceEqual(new float[] { 1, 2, 3, 5 })
                || tiers.Select(tier => tier.ConflictGroup).Distinct().Count() != 1
                || tiers[0].ConflictGroup == 0 || tiers.Select(tier => tier.Priority).Distinct().Count() != 1
                || tiers.Take(3).Any(tier => tier.OnAttack is not null) || tiers[3].OnAttack is null)
                return new(null, "unsupported-current-fury-family-controls");
            return new(new(Array.AsReadOnly(tiers), source.Sha256,
                "Impact canonical C_Enchant macro family; current official tier buff observations; V15 D046E0/8D19D0/B52290/AF7090/B50E70 candidate"), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidOperationException)
        {
            return new(null, "unsupported-or-malformed-current-fury-definition: " + error.Message);
        }
    }

    private static CurrentFuryTierDefinition ReadTier(ClientResourceCatalog resources, ClientResourceRow row)
    {
        var f = row.Fields;
        if (row.ClientId is not { } id || Number(f[7]) != 1 || Number(f[8]) != 0)
            throw new FormatException("Fury requires an ordinary, non-special effect type and flags.");
        var macros = CurrentSkillEffectCatalog.ReadMacros(f);
        var attack = macros.Single(macro => macro.Kind == 2085).Parameters;
        var received = macros.Single(macro => macro.Kind == 2034).Parameters;
        if (attack.Skip(1).Any(value => value != 0) || received.Skip(2).Any(value => value != 0))
            throw new FormatException("Unsupported Fury attribute channels.");
        var period = checked((short)Integer(f[37]));
        var group = checked((ushort)Integer(f[38]));
        var priority = checked((sbyte)Integer(f[39]));
        var maxStack = checked((ushort)Integer(f[40]));
        if (maxStack == 0) maxStack = 1;
        if (period < 1 || maxStack != 1) throw new FormatException("Unsupported Fury period or stack.");
        var effectTargets = macros.Where(macro => macro.Kind == 7001).ToArray();
        var self = effectTargets.Single(macro => macro.Parameters[0] == 6);
        var p = self.Parameters;
        if (p[1] != 1 || p[2] != 1 || p[5] != 0) throw new FormatException("Unsupported periodic self selector.");
        var childId = checked((uint)Integer(p[3]));
        var selfChild = Unique(resources, childId);
        var selfMacros = CurrentSkillEffectCatalog.ReadMacros(selfChild.Fields);
        var gate = selfMacros.Single(macro => macro.Kind == 3103).Parameters;
        if (gate.Skip(3).Any(value => value != 0)) throw new FormatException("Unsupported self stack gate.");
        var conditionId = checked((uint)Integer(gate[0]));
        _ = Unique(resources, conditionId);
        var min = checked((short)Integer(gate[1]));
        var max = checked((short)Integer(gate[2]));
        if (min == 0) min = 1;
        if (max == 0) max = 1;
        if (min < 1 || max < min) throw new FormatException("Invalid self stack range.");
        var periodic = new CurrentFurySelfEffect(childId, checked((int)Integer(p[4])),
            new(conditionId, min, max, true, false), selfMacros);
        CurrentFuryAttackEffect? hit = null;
        var eventMacroSlot = checked((int)Integer(f[41]));
        var eventKind = checked((uint)Integer(f[42]));
        if (eventMacroSlot != 0 || eventKind != 0)
        {
            if (eventMacroSlot is < 1 or > 4 || eventKind != 1)
                throw new FormatException("Unsupported Fury event phase.");
            var slot = 9 + (eventMacroSlot - 1) * 7;
            if (Integer(f[slot]) != 7001) throw new FormatException("Fury on-attack requires its moved 7001 macro.");
            var values = Enumerable.Range(slot + 1, 6).Select(index => Number(f[index])).ToArray();
            if (values[0] != 4 || values[1] != 0 || values[2] < 1 || values[5] != 0)
                throw new FormatException("Unsupported Fury on-attack target/caster selector.");
            var damageRow = Unique(resources, checked((uint)Integer(values[3])));
            var damageMacros = CurrentSkillEffectCatalog.ReadMacros(damageRow.Fields);
            if (damageMacros.Count != 1 || damageMacros[0].Kind != 1003)
                throw new FormatException("Fury child requires the actual DamageOnce command.");
            var damage = damageMacros[0].Parameters;
            if (damage[3] != 0 || damage[4] != 0 || damage[5] != 1)
                throw new FormatException("Unsupported Fury DamageOnce flags/attribute/level.");
            var once = new CurrentFuryDamageEffect(damageRow.ClientId!.Value,
                checked((short)Integer(damage[0])), checked((ushort)Integer(damage[1])),
                checked((short)Integer(damage[2])), 0, false, true, false,
                checked((uint)Integer(damageRow.Fields[8])), Array.AsReadOnly(damageRow.Fields.ToArray()));
            var spellSource = resources.GetSourceInfo("C_Spell.ini");
            var spellRows = resources.GetAll("C_Spell.ini");
            if (spellSource?.ColumnCount != 87 || spellSource.Sha256.Length != 64
                || spellRows.Count == 0 || spellRows.Any(spell => spell.Fields.Length != 87)
                || spellRows.SelectMany(spell => EffectIds(spell.Fields[62])).Contains(once.EffectId))
                throw new FormatException("DamageOnce requires a complete current no-SSpellData effect-link qualification.");
            once = once with { NoAssociatedSpellConfirmed = true, SpellSourceSha256 = spellSource.Sha256 };
            hit = new(checked((short)Integer(f[43])), checked((int)Integer(f[44])),
                checked((int)Integer(f[54])), 4, 0, checked((short)Integer(values[2])),
                checked((int)Integer(values[4])), false, once);
            if (hit.ProbabilityPercent is < 0 or > 100 || hit.TransitionCooldownTenths < 0
                || hit.TransitionDurationTenths < 1 || hit.ChildDurationTenths < 1)
                throw new FormatException("Invalid Fury attack probability or timing.");
        }
        if (macros.Any(macro => macro.Kind is not (2085 or 2034 or 7001))
            || effectTargets.Length != (hit is null ? 1 : 2)) throw new FormatException("Unconsumed Fury macro.");
        return new(id, (float)attack[0], new(checked((short)Integer(received[0])),
            checked((short)Integer(received[1])), 0), period, group, priority, maxStack,
            periodic, hit, Array.AsReadOnly(f.ToArray()));
    }

    private static ClientResourceRow Unique(ClientResourceCatalog resources, uint id)
    {
        var rows = resources.GetByClientId("C_Enchant.ini", id);
        return rows.Count == 1 && rows[0].Fields.Length == 63 ? rows[0] :
            throw new FormatException("Missing or ambiguous referenced current effect.");
    }

    private static decimal Number(string value) => CurrentSkillEffectCatalog.Number(value);
    // Original63 is an effect-ID list. Audit every member of every canonical
    // row; another spell's multi-effect list is not a malformed scalar ID.
    private static IEnumerable<uint> EffectIds(string value)
        => value.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => checked((uint)Integer(part)));
    private static decimal Integer(string value) => Integer(Number(value));
    private static decimal Integer(decimal value) => CurrentSkillEffectCatalog.Integer(value);
    private sealed record LookupResult(CurrentFuryDefinition? Definition, string? Reason);
}
