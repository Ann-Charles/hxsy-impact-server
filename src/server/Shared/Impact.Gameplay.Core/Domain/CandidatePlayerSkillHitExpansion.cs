using System.Globalization;

namespace Impact.Server.Domain;

public sealed record CandidatePlayerSkillHitKey(int Tenths, string Name, MotionTextKeyDefinition Source)
{
    public PlayerSkillDamageAllocation DamageAllocation { get; init; }
}

// V15 CKfm.CheckMultiEffect 569320 remains the damage-timeline candidate.
// Impact col46 owns a confirmed target-visual repeat window; that confirmation
// does not prove this candidate's per-hit damage timing or allocation policy.
public static class CandidatePlayerSkillHitExpansion
{
    public static bool TryCreate(CurrentTargetedSkillDefinition spell,
        IReadOnlyList<MotionTextKeyDefinition> hits,
        out IReadOnlyList<CandidatePlayerSkillHitKey> result, out string? reason)
    {
        var original = hits.Select(key => new CandidatePlayerSkillHitKey(
            (int)(key.TimeSeconds * 10f), key.Name, key)).ToArray();
        result = Array.AsReadOnly(original);
        reason = null;
        if (spell.AreaShapeMode != 8) return true;
        if (!Integer(spell.RawFields[41], out var count) || !Integer(spell.TargetVisualRepeatWindowRaw, out var spread)
            || count < 0 || spread < 0)
        {
            reason = $"C_Spell.ini {spell.SkillId}/formula{spell.FormulaKey} original col42='{spell.RawFields[41]}' "
                + $"and col46='{spell.TargetVisualRepeatWindowRaw}' require nonnegative multi-hit candidate inputs.";
            return false;
        }
        if (count <= 1 || spread == 0 || original.Length == 0) return true;
        // Bound runtime work, with a visible gap instead of truncating source data.
        if ((long)count * original.Length > 4096 || spread > 6000)
        {
            reason = $"C_Spell.ini {spell.SkillId}/formula{spell.FormulaKey} multi-hit expansion exceeds the local 4096-cut/600-second budget.";
            return false;
        }
        var anchor = original.FirstOrDefault(key => key.Name is "hit" or "hit_l" or "hit_r");
        if (anchor is not null)
        {
            var expanded = new CandidatePlayerSkillHitKey[count];
            expanded[0] = anchor with { Name = "fhit", DamageAllocation = PlayerSkillDamageAllocation.PerImpact };
            for (var i = 1; i < count; i++)
            {
                float fraction = (float)i / count;
                float delta = fraction * spread;
                expanded[i] = anchor with { Tenths = anchor.Tenths + (int)delta, Name = "_fhit",
                    DamageAllocation = PlayerSkillDamageAllocation.PerImpact };
            }
            result = Array.AsReadOnly(expanded);
        }
        else
        {
            // Native auxiliary-key branch keeps the original keys, orders by
            // integer time and searches five slots before omitting a collision.
            var expanded = new SortedDictionary<int, CandidatePlayerSkillHitKey>();
            foreach (var key in original) expanded.TryAdd(key.Tenths, key with { DamageAllocation = PlayerSkillDamageAllocation.PerImpact });
            foreach (var key in original)
            {
                for (var i = 1; i < count; i++)
                {
                    float fraction = (float)i / (count - 1);
                    float delta = fraction * spread;
                    var time = key.Tenths + (int)delta;
                    for (var attempt = 0; attempt < 5; attempt++, time++)
                        if (expanded.TryAdd(time, key with { Tenths = time, Name = "_fhit",
                            DamageAllocation = PlayerSkillDamageAllocation.PerImpact })) break;
                }
            }
            result = Array.AsReadOnly(expanded.Values.ToArray());
        }
        if (result.Any(key => key.Tenths > 6000))
        {
            reason = $"C_Spell.ini {spell.SkillId}/formula{spell.FormulaKey} expanded hit time exceeds the local 600-second budget.";
            return false;
        }
        return true;
    }

    private static bool Integer(string raw, out int value)
    {
        value = 0;
        return raw.Length == 0 || int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
