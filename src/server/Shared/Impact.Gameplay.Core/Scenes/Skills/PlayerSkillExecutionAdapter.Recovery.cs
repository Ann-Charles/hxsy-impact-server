using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // Source category comes from the same .58 learned definition. Element7
    // denotes recovery; mode4/shape0 uses an exact friendly actor, never the
    // ordinary offensive-biology executor. The scene owns relationship/range.
    public static bool IsFriendlyTargetEffect(PlayerSkillDefinition? skill)
        => skill is { Kind: 2 or 18, Source.RawFields.Count: 87 } && skill.Source.RawFields[54] == "7"
            && skill.Source.RawFields[32] == "4" && skill.Source.RawFields[38] is "" or "0";

    private static IReadOnlyList<CandidateEffectWorldAction> CreateTopLevelRecovery(CurrentTargetedSkillDefinition definition,
        CombatEffectEntity caster, IReadOnlyList<CombatEffectEntity> recipients)
    {
        var input = definition.Damage;
        if (input.Attribute != 7 || input.AttackOffset == 0 && input.Damage == 0) return [];
        if (input.AttackOffset < 0 || input.Damage > short.MaxValue || input.AttrPlus != 0 || input.AttrPlusRate != 0
            || input.OnceDamage < 0 || definition.RegisteredFormulaSelection?.FormulaKey != definition.FormulaKey)
            throw new InvalidDataException("top-level-recovery-source-formula-unqualified");
        // Direct recovery reuses the public positive formula/attack HP path.
        // Its B2 formula is the registered master reference, distinct from a
        // periodic Enchant B5. No fabricated Buff or additional effect ID is
        // installed: this action retains the actual source skill identity.
        var action = new CandidateEffectPeriodicHealthAction(0, definition.SkillId, input.OnceDamage,
            checked((short)input.Damage), checked((short)input.Damage), 1, definition)
        {
            EffectKind = 1, TopLevelSpellRecovery = true,
            MinimumAttackRate = input.AttackOffset, MaximumAttackRate = input.AttackOffset
        };
        return Array.AsReadOnly(recipients.Select(target => new CandidateEffectWorldAction(caster, target, action)).ToArray());
    }
}
