namespace Impact.Server.Domain;

// Columns and identities come from the current Impact resource catalog.
// Formula composition and durability chance are separately marked V15 candidates.
public sealed record WeaponAttributePercentages(float Attack, float Critical, float Speed,
    float MaxHp, float Defence, float Dodge);

public sealed record WeaponStrengthMilestone(byte StrengthLevel, uint EffectId,
    WeaponAttributePercentages Percentages, float HitRatePercent)
{
    public IReadOnlyList<EquipmentEffectMacro> Effects { get; init; } = [];
    public bool RequiresEffectLifecycle { get; init; }
}

public sealed record MainWeaponDefinition(uint ItemId, int ItemType, uint WeaponClassMask,
    byte RequiredLevel, byte MaximumLevel, ushort MaximumDurability, int EquipmentWave,
    float BaseRange, ushort AttackIntervalTenths, int Attack,
    WeaponAttributePercentages Percentages, IReadOnlyList<WeaponStrengthMilestone> StrengthMilestones,
    string Provenance)
{
    public int OrdinaryActionId { get; init; } = CurrentMainWeaponActions.OrdinaryActionId(ItemType);
    public uint TemplateClassMask { get; init; } = WeaponClassMask;
    public EquipmentAttributeValues BaseAttributes { get; init; } = new(Attack, 0, 0, 0, 0, 0);
    // Keep the source macros even when a downstream consumer is not implemented.
    // A definition identity is not a grant of combat/effect qualification.
    public IReadOnlyList<EquipmentEffectMacro> BaseEffects { get; init; } = [];
    public float BaseHitRatePercent { get; init; }
    public bool RequiresEffectLifecycle { get; init; }
    public bool HasStrengtheningDefinition { get; init; }
    public IReadOnlyList<string> NativeParameters { get; init; } = [];
}

public sealed record MainWeaponAttributeContribution(int Attack, int Critical, int Speed,
    int EquipmentWave, float BaseRange, ushort AttackIntervalTenths,
    WeaponAttributePercentages Percentages, string Provenance)
{
    public int MaxHp { get; init; }
    public int Defence { get; init; }
    public int Dodge { get; init; }
    public ushort AttackAttribute { get; init; }
    public float HitRatePercent { get; init; }
    public IReadOnlyList<EquipmentEffectMacro> Effects { get; init; } = [];
    public IReadOnlyList<UnappliedEquipmentEffect> UnappliedEffects { get; init; } = [];
}

public sealed record PlayerSkillAttackComposition(int MainAttackBeforePercentage,
    int SubAttackBeforePercentage, int CriticalBeforePercentage, int SpeedBeforePercentage,
    WeaponAttributePercentages NativePercentages, WeaponAttributePercentages ActivePercentages,
    string Provenance)
{
    public int DamagePointBasisPoints { get; init; }
}

// Equipment-instance adapters supply already mapped clone contributions. The
// shared weapon flow owns qualification, final profile composition and resources.
public interface IMainWeaponContributionAdapter
{
    bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
        out MainWeaponAttributeContribution? contribution, out string? reason);
}

// A single weapon cannot describe armor/HP/hit milestones. An adapter that
// implements the complete equipment projection supplies all current caches and
// retains effect macros whose consumers are not implemented yet.
public interface IPlayerEquipmentContributionAdapter : IMainWeaponContributionAdapter
{
    bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        out StrengtheningAttributeProjection? projection, out string? reason);

    bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        out PlayerUnarmedCombatCapability? capability, out string? reason);
}

public sealed record PlayerUnarmedCombatCapability(CharacterInitialProfile Profile,
    PlayerOffensiveCacheSnapshot SourceCache, PlayerCombatCacheSnapshot DefensiveCache,
    CandidatePlayerMeleeAttacker Attacker, int ActionId, float EffectiveBaseRange,
    PlayerSkillAttackComposition AttackComposition,
    IReadOnlyList<StrengthenedItemContribution> EquipmentContributions,
    IReadOnlyList<UnappliedEquipmentEffect> UnappliedEffects, string Provenance)
{
    public bool CanResolveIncomingCombat => UnappliedEffects.Count == 0;
}

public sealed record MainWeaponCombatCapability(InventoryItem Weapon, MainWeaponDefinition Definition,
    CharacterInitialProfile Profile, PlayerOffensiveCacheSnapshot SourceCache,
    CandidatePlayerMeleeAttacker Attacker, int ActionId, int FinalMagicDamage)
{
    // Current combo original21 -> runtime item+344. V15 ordinary attack uses
    // attributes1..6 for presentation; non-element spell51501 has no matching
    // weapon-element bonus. Retain separately from EQWave/attack fluctuation.
    public ushort AttackAttribute { get; init; }
    public uint CandidateOrdinaryAttackType => AttackAttribute is >= 1 and <= 6 ? 0x08000001u : 1u;
    public float EffectiveBaseRange { get; init; } = Definition.BaseRange;
    public PlayerSkillAttackComposition? AttackComposition { get; init; }
    public IReadOnlyList<StrengthenedItemContribution> EquipmentContributions { get; init; } = [];
    public IReadOnlyList<UnappliedEquipmentEffect> UnappliedEffects { get; init; } = [];
    // Until an effect has an independently mapped consumer, its influence on
    // outgoing and incoming combat is not silently assumed to be zero.
    public bool CanResolveOutgoingCombat => UnappliedEffects.Count == 0;
    public bool CanResolveIncomingCombat => UnappliedEffects.Count == 0;
    // V15 CheckWeapon returns immediately for mask0 (no weapon requirement).
    // A nonzero mask independently requires a live matching main hand and levels.
    public bool MeetsSkillWeapon(uint requiredMask, ushort level) => requiredMask == 0
        || (Definition.WeaponClassMask & requiredMask) != 0
        && unchecked((short)Weapon.Durability) > 0
        && level >= Definition.RequiredLevel
        && (Definition.MaximumLevel == 0 || level <= Definition.MaximumLevel);
}

public sealed record PlayerWeaponResourceReceipt(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, MainWeaponCombatCapability? Capability,
    bool DurabilityChanged, bool AttributesChanged)
{
    public StrengtheningAttributeProjection? EquipmentProjection { get; init; }
    public PlayerUnarmedCombatCapability? UnarmedCapability { get; init; }
    public bool PersistentAttributesChanged { get; init; }
    public WeaponAttributePercentages? ActiveAttributePercentages { get; init; }
}
