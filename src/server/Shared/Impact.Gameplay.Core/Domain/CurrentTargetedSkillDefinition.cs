namespace Impact.Server.Domain;

public sealed record CandidateSpellPairedChargeEffects(uint FirstEffect, int FirstDurationTenths,
    uint SecondEffect, int SecondDurationTenths, ushort Capacity);
public sealed record CurrentSpellGroundField(string Effect, TimeSpan Period, TimeSpan Lifetime);

// Current C_Spell original66..68 is a second root struct distinct from the
// original63..65 root: vector<int>+568, BYTE+592 and DWORD+596. Only the one
// fully qualified single-effect shape is mapped here. The recipient (caster vs
// target) and the native execution stage of the column are not proven for all
// current rows, so this mapping is data only: the execution adapter must
// qualify the referenced program as a self root before anything is applied.
public sealed record CurrentSpellAdditionalRootEffect(uint EffectId, ushort ProbabilityPercent,
    int DurationTenths, string Provenance);

// Current .58 source identity and native field widths, independently mapped
// from V15 business algorithms. FormulaKey is selected by learned master state.
public sealed record CurrentSkillResultPresentation(uint ReactionSelector, byte Field56, byte Field57);

// Source-faithful raw presentation parameters. Native eligibility, resource
// scale compounds and model-event timing are separate from damage execution.
public sealed record CurrentSkillNativePresentationFields(string ExecutionImpactVisualRaw,
    string ExecutionImpactDelayTenthsRaw, string ExecutionImpactSecondaryVisualRaw,
    string TargetHitVisualRaw, string TargetHitSecondaryVisualRaw,
    string TargetHitSoundRaw, string CastPreparationColorIdsRaw,
    string ExecutionSourceSecondaryVisualRaw, string TargetHitActionIdRaw, string SkillCutsceneKeyRaw,
    string IconResourceNamesRaw);

public sealed record CurrentTargetedSkillDefinition(ushort SkillId, uint WeaponMask,
    uint AnimationSelector, ushort SharedCooldownKey, int CooldownTenths,
    uint AreaShapeMode, float MaximumRange, float AreaShapeExtent, uint EnchantId,
    ushort FormulaKey, CandidatePlayerSkillDamageInputs Damage,
    string SpellSha256, string FormulaSha256, IReadOnlyList<string> RawFields)
{
    // A self root can delegate its entire attack loop and presentation to the
    // effect graph. An absent actor action is then source data, not action0.
    public bool IsActionlessSelfEffect => AnimationSelector == 0 && TargetMode == 1 && AreaShapeMode == 0
        && Damage.AttackOffset == 0 && Damage.Damage == 0 && Damage.AttrPlus == 0 && Damage.AttrPlusRate == 0
        && EffectIds.Count > 0 && RawFields.Count == 87 && RawFields[3] is "" or "-1";
    // A positive actor action can carry a pure self graph too. Zero damage is
    // not recovery element7; every referenced graph still needs qualification.
    public bool IsEffectOnlySelf => TargetMode == 1 && AreaShapeMode == 0
        && Damage.AttackOffset == 0 && Damage.Damage == 0 && Damage.AttrPlus == 0 && Damage.AttrPlusRate == 0
        && EffectIds.Count > 0;
    public bool IsFriendlyTargetEffectCast => TargetMode == 4 && AreaShapeMode == 0 && Damage.Attribute == 7 && Kind is 2 or 18;
    public bool IsSelfEffectCast => TargetMode <= 3 && (Damage.Attribute == 7 || IsEffectOnlySelf) || IsFriendlyTargetEffectCast;
    public bool IsActionlessTargetCommand { get; internal init; }
    // Current normal and hidden-replacement cast-time rows retain a positive
    // warning and actual preparation action. The timing catalog validates the
    // selected model action; a dedicated resource/held owner remains separate.
    public bool HasOrdinaryPreparation => PlayerSkillPreparationPolicy.IsOrdinary(Kind, DefinitionFlags, RawFields);
    // Definition qualification only; the execution adapter must also compile
    // an active-air root, and the scene validates flight/report/control state.
    public bool IsSelfMovementUtility => Kind == 13 && WeaponMask == 0 && TargetMode == 1
        && Damage.Attribute == 7 && Damage.AttackOffset == 0 && Damage.Damage == 0
        && Damage.AttrPlus == 0 && Damage.AttrPlusRate == 0
        && EffectIds.Count != 0;
    // Current original75 serves both the shared cooldown and group key.
    public ushort SpellGroup => SharedCooldownKey;
    // Impact native visual timing. Damage hit expansion remains an explicit
    // candidate consumer, separate from the client target-visual schedule.
    public string TargetVisualRepeatWindowRaw => RawFields[45];
    // Native client cast-interval input; the server gate policy remains separate.
    public string ClientCastIntervalTenthsRaw => RawFields[9];
    // Text expansion family12; a separate consumer from active cast/death notices.
    public string SkillTextMacro12Raw => RawFields[53];
    public CurrentSkillResultPresentation? Presentation { get; init; }
    public CurrentSkillNativePresentationFields? NativePresentationFields { get; init; }
    // These are mapped source controls, not permission to execute the skill.
    public uint Kind { get; init; } = 2;
    public EidolonComboBinding? EidolonCombo { get; init; }
    public uint CombatEffectCategory { get; init; }
    // Native client known-skill UI dependency and auto-use list replacement.
    // Server learning and cast eligibility remain separately qualified.
    public uint ClientDependencySkillId { get; init; }
    public ulong DefinitionFlags { get; init; }
    public uint TargetMode { get; init; } = 4;
    public IReadOnlyList<uint> EffectIds { get; init; } = Array.Empty<uint>();
    public CurrentSpellRootEffectFields? RootEffects { get; init; }
    public CurrentSpellAdditionalRootEffect? AdditionalRootEffects { get; init; }
    public bool ReactionFromMotion { get; init; }
    public string PresentationProvenance { get; init; } = "";
    public CurrentPlayerSkillFormulaSelection? RegisteredFormulaSelection { get; init; }
    public CandidateSpellPairedChargeEffects? PairedChargeEffects { get; init; }
    public CurrentSpellGroundField? GroundField { get; init; }
}
