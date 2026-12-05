namespace Impact.Server.Domain;

public sealed record CurrentFurySelfEffect(uint ChildEffectId, int DurationTenths,
    CandidateEnchantStackCondition Condition, IReadOnlyList<CurrentEnchantMacro> Macros);

public sealed record CurrentFuryDamageEffect(uint EffectId, short AttackOffset, ushort Damage,
    short InaccuracyRate, short Attribute, bool UseDefinitionLevel, bool HitTrigger,
    bool AttackTrigger, uint DefinitionFlags, IReadOnlyList<string> RawFields)
{
    public bool NoAssociatedSpellConfirmed { get; init; }
    public string? SpellSourceSha256 { get; init; }

    // CEC_Damage AE9017 chooses caster.GetValidLevel when p5 is zero,
    // then looks up that native formula reference. A missing SSpellData means
    // its hit/critical revisions and AttrPlus inputs are known identities.
    public CandidatePlayerSkillDamageInputs ToDamageInputs(int onceDamage)
    {
        if (!NoAssociatedSpellConfirmed || SpellSourceSha256?.Length != 64
            || UseDefinitionLevel || Attribute != 0 || !HitTrigger || AttackTrigger)
            throw new InvalidOperationException("Current DamageOnce requires the qualified no-spell/caster-level branch.");
        if (onceDamage < 0) throw new ArgumentOutOfRangeException(nameof(onceDamage));
        return new(AttackOffset, Damage, onceDamage, InaccuracyRate, Attribute, 0, 0, 0, 0);
    }
}

public sealed record CurrentFuryAttackEffect(short ProbabilityPercent, int TransitionDurationTenths,
    int TransitionCooldownTenths, byte TargetKind, byte Friendship, short Radius,
    int ChildDurationTenths, bool PreserveOriginalCaster, CurrentFuryDamageEffect Damage);

// 2034 emits separate native channel masks3 and8. These values are retained
// independently; the caller applies each at its qualified damage consumer.
public sealed record CandidateFuryReceivedRates(short Mask3Percent, short Mask8Percent,
    ushort AttributeIndex);

public sealed record CurrentFuryTierDefinition(uint EffectId, float AttackPercent,
    CandidateFuryReceivedRates ReceivedRates, short PeriodTenths, ushort ConflictGroup,
    sbyte Priority, ushort MaximumStack, CurrentFurySelfEffect PeriodicSelf,
    CurrentFuryAttackEffect? OnAttack, IReadOnlyList<string> RawFields);

public sealed record CurrentFuryDefinition(IReadOnlyList<CurrentFuryTierDefinition> Tiers,
    string SourceSha256, string Provenance);

public sealed record CandidateFuryEffectCommand(uint EffectId, bool Add);

public sealed record CandidateFuryResourceUpdate(int Value, bool NotifyValue,
    IReadOnlyList<CandidateFuryEffectCommand> EffectCommands,
    IReadOnlyList<uint> SuppressedPeriodicChildren, float ActiveAttackPercent,
    CandidateFuryReceivedRates? ReceivedRates, TimeSpan? NextTickAt);

public sealed record CandidateFuryAreaDamageRequest(uint SourceTierEffectId,
    CurrentFuryAttackEffect Definition);
