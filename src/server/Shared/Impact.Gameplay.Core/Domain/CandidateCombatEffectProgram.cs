namespace Impact.Server.Domain;

public enum CandidateEffectElementField { SelfSpellRate, AttackAgainstElementRate, ReceivedSpellRate, CriticalRate, CriticalDamage }
public sealed record CandidateEffectElementCommand(int SourceSlot, byte Element,
    CandidateEffectElementField Field, short Value, bool MultiplyStackDelta);
public abstract record CandidateEffectOnceCommand(int SourceSlot);
public sealed record CandidateEffectSiphonCommand(int Slot, uint EffectId, ushort MinimumRate, ushort MaximumRate)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectMultiStrokeCommand(int Slot, uint EffectId,
    IReadOnlyList<CandidateMultiStrokePart> Parts) : CandidateEffectOnceCommand(Slot);
// Already resolved through the public calculator and absorbed in the staged
// Runtime graph. The common HP batch must not calculate or absorb it again.
public sealed record CandidateEffectMultiStrokeHit(int Slot, uint EffectId, int Damage)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectSpellPresentationCommand(int Slot, ushort Skill, uint First, uint Second,
    uint Third, uint Fourth, bool Enabled) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectActorPresentationCommand(int Slot, int EffectId, short Bone)
    : CandidateEffectOnceCommand(Slot);
// Range recipients have independent native EffectToLife calls. Keep their
// execution outside the parent's effect/HP transaction.
public sealed record CandidateEffectAreaChildCommand(int Slot, CandidateCombatEffectApplication Application)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectSpellGroupCommand(int SourceSlot, ushort Group, int PercentagePoints);
public sealed record CandidateEffectSkillBlockCommand(int SourceSlot, IReadOnlyList<ushort> Skills);
public sealed record CandidateEffectTimesShieldCommand(int SourceSlot, int Hits, ushort AbsorbPercent,
    uint BreakEffectId, int BreakDurationTenths, uint ExpireEffectId, int ExpireDurationTenths);
public sealed record CandidateEffectDeathProtectionCommand(int SourceSlot, int Hits, ushort RecoveryPercent,
    uint ChildId, int DurationTenths);
public sealed record CandidateEffectHealthFloorCommand(int SourceSlot, ushort Mode, ushort Value,
    uint ChildId, int DurationTenths);
public sealed record CandidateEffectDamageTransferCommand(int SourceSlot, ushort Percentage, ushort RawMode);
// Current zero-parameter7014: active instance owns linear interception.
public sealed record CandidateEffectLinearBlockCommand(int SourceSlot);
public sealed record CandidateEffectSayCommand(int Slot, string Text) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectActorCondition(int SourceSlot, ushort FirstTemplate, ushort LastTemplate, ushort TypeSelector)
{
    public ushort HpBelowPercent { get; init; }
    public ushort MaximumLevel { get; init; }
    public bool BoundToEffectLevel { get; init; }
    public bool RequiresCharmableBiology { get; init; }
    public bool MatchesHealth(uint hp, uint maximum)
        => hp > 0 && maximum > 0 && (HpBelowPercent == 0 || (ulong)hp * 100 < (ulong)maximum * HpBelowPercent);
}
public sealed record CandidateEffectResolvedHealthChange(int Slot, uint EffectId, int Change)
    : CandidateEffectOnceCommand(Slot)
{
    public CandidateEffectAttackContext? CommittedAttack { get; init; }
    internal CandidateEffectHealthResolution? Resolution { get; init; }
}
public sealed record CandidateEffectPeriodicHealthCommand(int SourceSlot, short MinimumRate, short MaximumRate,
    short MinimumAttackRate = 0, short MaximumAttackRate = 0)
{
    public bool UsesTargetMaxHp { get; init; }
    public int? CasterRecoveryRate { get; init; }
}
public sealed record CandidateEffectPeriodicHealthAction(int Slot, uint EffectId, int FormulaBasis,
    short MinimumRate, short MaximumRate, ushort Stack, CurrentTargetedSkillDefinition? Spell)
    : CandidateEffectOnceCommand(Slot)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateRetiredOwnedPeriodicSource? RetiredOwnedSource { get; init; }
    public uint EffectKind { get; init; }
    public int? FixedHealthAmount { get; init; }
    public int? FixedDamageAmount { get; init; }
    public bool TruncateMaxHpRate { get; init; }
    public short MinimumAttackRate { get; init; }
    public short MaximumAttackRate { get; init; }
    public bool UsesTargetMaxHp { get; init; }
    // Captured from this command's staged attribute graph, before later End
    // children change it again. It is neither a client value nor live mutation.
    public uint? TargetMaxHpAtExecution { get; init; }
    public int? CasterRecoveryRate { get; init; }
    public bool TopLevelSpellRecovery { get; init; }
    // Captured hit recovery, committed with the leading damage by the shared
    // scene health outlet. The siphon must not apply another damaging hit.
    public int? SiphonBudget { get; init; }
    public uint SiphonTargetHpCeiling { get; init; }
    // Retain the exact original victim after the health action targets the
    // caster. This is an immutable hit receipt, not another execution.
    public CandidateEffectAttackContext? SiphonHit { get; init; }
}
public sealed record CandidateEffectSceneEventCommand(int Slot, uint MapId, uint EventId) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectScreenMessageCommand(int Slot, uint TextId, string Text, ushort Duration)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectSummonCommand(int Slot, SceneBiologyDefinition Definition, ushort Count,
    int LifetimeTenths, bool AtCaster) : CandidateEffectOnceCommand(Slot)
{
    public int PresentationEffectId { get; init; }
    public short PresentationBone { get; init; }
    public ushort OwnedType { get; init; }
    public bool IsOwned => ResolveOwnedDefinition is not null;
    public bool PassiveFollower { get; init; }
    public bool OwnedAtTarget { get; init; }
    public bool UseCharacterLevel { get; init; } = true;
    public bool IndependentLifetime { get; init; }
    public bool UseTemplateBirthEffects { get; init; }
    public int RequiredDistinctSelections { get; init; }
    public CombatEffectEntity OwnedOwner { get; init; }
    public CombatEffectEntity LifetimeOwner { get; init; }
    public Guid? SourceInstanceId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateOwnedSummonBirthSource? BirthSource { get; init; }
    public uint SourceEffectId { get; init; }
    public uint TemplateGroup { get; init; }
    public short LevelOffset { get; init; }
    public Func<ushort, ushort, SceneBiologyDefinition>? ResolveOwnedDefinition { get; init; }
    public CandidateCombatEffectRuntime? OwnerRuntime { get; init; }
    public IReadOnlyList<int> InheritedRates { get; init; } = [];
    // A fixed finite birth-only emitter is not a level-indexed combat pet.
    public SceneMonsterSkillProfile? FixedEmitterProfile { get; init; }
}
public sealed record CandidateEffectRetireEmitterCommand(int Slot) : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal CandidateOwnedTrapRetirement? OwnedTrap { get; init; }
}
public sealed record CandidateEffectTriggeredSpellCommand(int Slot, ushort Skill,
    Func<ushort, CurrentTargetedSkillDefinition> Resolve,
    Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, CurrentUnmodifiedSpellSourceQualification?> QualifySource)
    : CandidateEffectOnceCommand(Slot)
{
    // Retain the source bit rather than guessing a current wire field or
    // using it to bypass target/control/probability admission.
    public bool NativeSecondFlag { get; init; }
    public CandidateEffectTriggeredSpellCommand? LinkedEffectSpell { get; init; }
    public CurrentSpellAdditionalRootEffect? AdditionalSelfRoot { get; init; }
    public Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, string?>? SourceQualificationDiagnostic { get; init; }
}
public sealed record CandidateEffectResonanceSequenceCommand(int Slot, CandidateResonanceCastDefinition Definition,
    Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, CurrentUnmodifiedSpellSourceQualification?> QualifySource)
    : CandidateEffectOnceCommand(Slot)
{
    public bool NativeSecondFlag { get; init; }
}
public sealed record CandidateEffectPetAttributesCommand(int Slot, IReadOnlyList<int> Rates, uint SourceEffectId)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectGroundFieldCommand(int Slot, CurrentTargetedSkillDefinition Definition,
    CandidateCombatEffectRuntime Runtime, PlayerBattleAttributeSnapshot SourceFrame,
    Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, CurrentUnmodifiedSpellSourceQualification?> QualifySource)
    : CandidateEffectOnceCommand(Slot)
{
    public CandidateEffectAttackContext? TriggeringAttack { get; init; }
}
public sealed record CandidateEffectForcedSkillCommand(int Slot, ushort Skill,
    Func<SceneBiologyDefinition, ushort, SceneMonsterSkillAction?> Resolve) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectPetAttackCommand(int Slot, ushort BirthType) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectTauntCommand(int Slot) : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
}
public sealed record CandidateEffectCharmCommand(int Slot, ushort MaximumLevel) : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
}
public sealed record CandidateEffectThreatCommand(int Slot, int Amount) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectHurtCountCommand(int Slot, int Hits, uint ChildId, int DurationTenths,
    bool AtBearer, bool ForceZeroLevel) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectFormulaHealthCommand(int Slot, uint EffectId, uint EffectKind,
    short MinimumRate, short MaximumRate, short MinimumAttackRate, short MaximumAttackRate,
    Func<ushort, int> FormulaBasis) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectDisplacementCommand(int Slot, float Distance, ushort Action,
    ushort Speed, bool MoveCaster, float Offset) : CandidateEffectOnceCommand(Slot)
{
    internal CandidateLinkedTargetAnchorScope? TargetAnchor { get; init; }
}
public sealed record CandidateEffectFloatCommand(int Slot, TimeSpan Duration) : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
}
// 1997 is active motion; 2000 retains its separate victim-control behavior.
public sealed record CandidateEffectActiveFloatCommand(int Slot, TimeSpan Duration, bool Glide)
    : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
}
// Current1997 P1=-1 is a selected-victim trace, separate from ordinary
// active flight and from2000's victim-control command. Its source is fixed by
// the real self cast; the selected actor is a read dependency, not recipient.
public sealed record CandidateEffectTraceFloatCommand(int Slot) : CandidateEffectOnceCommand(Slot)
{
    public CandidateCombatEffectRuntime? Runtime { get; init; }
    public Guid? SourceInstance { get; init; }
}
public sealed record CandidateEffectFloatDownCommand(int Slot) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectHolySwordChargeCommand(int Slot, int Delta) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectShurikenEnergyCommand(int Slot, int Delta) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectGrudgeCommand(int Slot, int Delta, ushort FirstType, ushort LastType,
    ushort RemovalMode, bool SkipPositiveInBurst) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectBloodEnergyCommand(int Slot, int Delta, ushort FirstType, ushort LastType,
    ushort RemovalMode, bool SkipPositiveInBurst) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateBloodSoulChoice(uint EffectId, int DurationTenths);
public sealed record CandidateEffectBloodSoulCommand(int Slot, byte FirstSoul,
    IReadOnlyList<CandidateBloodSoulChoice> Choices) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectFormCommand(int SourceSlot, ushort Form);
public sealed record CandidateEffectPetModifierCommand(int SourceSlot, ushort FirstTemplate, ushort LastTemplate, ushort Replacement);
public sealed record CandidateEffectDispelCommand(int Slot, uint EffectKind, int Probability, ushort Count,
    ushort FirstType, ushort LastType) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectSpellHitCommand(int SourceSlot, ushort SpellGroup, uint EffectId, int DurationTenths);
public sealed record CandidateEffectCooldownResetCommand(int Slot, IReadOnlyList<ushort> Skills) : CandidateEffectOnceCommand(Slot)
{
    public uint RequiredProfessionMask { get; init; }
    public bool ClearDestinyReleaseGate { get; init; }
}
public sealed record CandidateEffectDestinyGainCommand(int Slot, int Gain, int MaximumLifetimeTenths)
    : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectCooldownShiftCommand(int Slot, int Tenths) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateEffectDamageOnceCommand(int Slot, uint EffectId, short AttackOffset, ushort FormulaCoefficient,
    short Inaccuracy, short Element, bool UseEffectLevel, CandidateDamageOnceControl Control,
    Func<ushort, int> FormulaBasis) : CandidateEffectOnceCommand(Slot)
{
    public ushort EffectLevel { get; init; }
    public bool NaturalExpiryOnly { get; init; }
    public bool SourceWeaponElement { get; init; }
    public bool HitTrigger => CandidateDamageOnceCapabilities.HasHitTrigger(Control);
}
public sealed record CandidateEffectWorldAction(CombatEffectEntity Caster, CombatEffectEntity Target,
    CandidateEffectOnceCommand Command)
{
    public CandidateCooldownResetCommandSource? CooldownResetSource { get; init; }
}
public sealed record CandidateEffectChildCommand(int Slot, IReadOnlyList<uint> ChildIds,
    int DurationTenths, short Probability, bool RandomChoice, bool SwapParticipants,
    bool ForceZeroLevel) : CandidateEffectOnceCommand(Slot)
{
    public bool AtCaster { get; init; }
    public bool? SaveSelfEffect { get; init; }
}
public sealed record CandidateEffectChildByTypeCommand(int Slot, uint ConflictGroup, short Probability,
    uint ChildId, int DurationTenths, bool AtCaster, bool ConsumeGroup) : CandidateEffectOnceCommand(Slot);
// Mode1 selects the existing victim. Other selection modes require the
// scene's relationship/range owner and are not collapsed to this command.
public sealed record CandidateEffectTargetChildCommand(int Slot, uint ChildId, int DurationTenths,
    int? InclusiveProbability, bool OriginalCaster, bool InheritLevel) : CandidateEffectOnceCommand(Slot)
{
    internal CandidateLinkedTargetAnchorScope? TargetAnchor { get; init; }
    public byte TargetMode { get; init; } = 1;
    public byte Friendship { get; init; }
    public short Radius { get; init; }
    // Current7003 zero-time wrappers carry an End child graph. The explicit
    // local finite-source policy inherits its parent's remaining lifetime;
    // ordinary7001/7002/7004 retain their existing direct/explicit durations.
    public bool InheritFiniteParentLifetime { get; init; }
}
public sealed record CandidateEffectRemoveCommand(int Slot, IReadOnlyList<uint> EffectIds) : CandidateEffectOnceCommand(Slot)
{
    public bool AtCaster { get; init; }
}
// Current 7020 references a complete conditional child set. Iteration is a
// qualified local policy, distinct from V15/current 7011 random selection.
public sealed record CandidateEffectConditionalChildrenCommand(int Slot, IReadOnlyList<uint> ChildIds,
    int DurationTenths) : CandidateEffectOnceCommand(Slot);
public sealed record CandidateOwnedSummonConstruction(CandidateEffectTriggeredSpellCommand Command,
    IReadOnlyList<uint> RootIds);
// A qualified current self controller clears its old owned roots before its
// finite child constructs their replacements. Ordinary removal is unchanged.
public sealed record CandidateOwnedSummonControlPhases(IReadOnlyList<CandidateEffectOnceCommand> OriginalOnce,
    IReadOnlyList<CandidateEffectChildCommand> PreCleanup,
    IReadOnlyList<CandidateOwnedSummonConstruction> Constructions, string Provenance);
public sealed record CandidateCombatEffectProgram(CurrentCombatEffectDefinition Definition,
    IReadOnlyList<CandidateEnchantStackCondition> Conditions,
    IReadOnlyList<CandidateEffectElementCommand> Start,
    IReadOnlyList<CandidateEffectOnceCommand> Once, IReadOnlyList<string> Gaps)
{
    public CandidateOwnedSummonControlPhases? OwnedSummonControlPhases { get; init; }
    // Only source-qualified passive owners may install this projection. Skill
    // grants remain in their asset owner; the ordinary whole program keeps its
    // diagnostics instead of silently ignoring a grant during a normal cast.
    public CandidateCombatEffectProgram? PassiveSourceLifecycle { get; init; }
    public CandidateEffectEventProgram? EventProgram { get; init; }
    public IReadOnlyList<CandidateEffectFormCommand> Forms { get; init; } = [];
    public IReadOnlyList<CandidateRideCommand> Rides { get; init; } = [];
    public IReadOnlyList<CandidateEffectTimesShieldCommand> Shields { get; init; } = [];
    public IReadOnlyList<CandidateEffectDeathProtectionCommand> DeathProtections { get; init; } = [];
    public IReadOnlyList<CandidateEffectHealthFloorCommand> HealthFloors { get; init; } = [];
    public IReadOnlyList<CandidateEffectDamageTransferCommand> DamageTransfers { get; init; } = [];
    public IReadOnlyList<CandidateEffectLinearBlockCommand> LinearBlocks { get; init; } = [];
    public IReadOnlyList<CandidateEffectActorCondition> ActorConditions { get; init; } = [];
    public IReadOnlyList<CandidateEffectPetModifierCommand> PetModifiers { get; init; } = [];
    public IReadOnlyList<CandidateEffectOnceCommand> End { get; init; } = [];
    public IReadOnlyList<CandidateEffectSpellHitCommand> SpellHits { get; init; } = [];
    // Direct duration -1 never installs the event map. Ordinary command
    // gaps still apply; synthetic programs conservatively retain all gaps.
    public IReadOnlyList<string>? DirectGaps { get; init; }
    public IReadOnlyList<EffectMacroDiagnostic> MacroDiagnostics { get; init; } = [];
    public IReadOnlyList<CandidateEffectControlCommand> Controls { get; init; } = Array.Empty<CandidateEffectControlCommand>();
    public IReadOnlyList<CandidateEffectAttributeCommand> AttributeOverrides { get; init; } = Array.Empty<CandidateEffectAttributeCommand>();
    public IReadOnlyList<CandidateGeneratedSystemEffectCommand> GeneratedStart { get; init; }
        = Array.Empty<CandidateGeneratedSystemEffectCommand>();
    // V15's compiler-added parent policy, separate from the current raw Flags.
    public bool PreventRepeat { get; init; }
    // Explicit local ownership for raw0x10000 finite attribute event views.
    // It is not a generic permission for this unknown flag on other graphs.
    internal bool FiniteAttributeEventLifecycle { get; init; }
    // A complete finite attribute stack with qualified self-only End graph.
    // Unknown raw0x10 on any other payload remains unsupported.
    internal bool ConsumeOnOutgoingCritical { get; init; }
    // Set only after the complete current Kind0 self-cleanup event graph is
    // qualified. It owns a real finite clock/End, but no second native slot.
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool FiniteOwnerCleanupEvent { get; init; }
    public IReadOnlyList<CurrentCombatEffectMacro> BasicAttributes { get; init; } = [];
    public IReadOnlyList<ushort> GrantedSkills { get; init; } = [];
    // Current 2139 source-owned scene bar, preserving all six positions.
    public IReadOnlyList<ushort> SceneSkillBar { get; init; } = [];
    public IReadOnlyDictionary<ushort, ushort> SwappedSkills { get; init; } = new Dictionary<ushort, ushort>();
    public IReadOnlyList<CandidateLimitedSkillGrant> LimitedSkillGrants { get; init; } = [];
    public Func<ushort, IReadOnlyList<int>>? LevelAttributeBasis { get; init; }
    public int? AttributeDamageRateLimit { get; init; }
    public int? AttributeAgainstTargetRateLimit { get; init; }
    public IReadOnlyList<CandidateEffectDisplacementCommand> Movement { get; init; } = [];
    public IReadOnlyList<CandidateEffectSpellGroupCommand> SpellGroups { get; init; } = [];
    public IReadOnlyList<CandidateEffectSkillBlockCommand> SkillBlocks { get; init; } = [];
    public IReadOnlyList<CandidateEffectPeriodicHealthCommand> PeriodicHealth { get; init; } = [];
    public IReadOnlyList<CandidateEffectOnceCommand> PeriodicCommands { get; init; } = [];
    public Func<ushort, int>? PeriodicHealthBasis { get; init; }
}
public sealed record CandidateEffectEventProgram(uint Trigger, byte Probability, int DurationTenths,
    int CooldownTenths, CandidateCombatEffectProgram Program)
{
    // Qualified local state-transition policy for received-hit control roots:
    // publish the higher-priority event view, then retire its exact old source.
    public bool ReplacesSourceInstance { get; init; }
    public uint SourceReplacementEndEffectId { get; init; }
}
public sealed record CandidateCombatEffectProgramLookup(CandidateCombatEffectProgram? Program, string? Reason);

public sealed record CandidateEffectElementSnapshot(IReadOnlyDictionary<(CandidateEffectElementField Field, byte Element), short> Values)
{
    public short Get(CandidateEffectElementField field, byte element) => Values.GetValueOrDefault((field, element));
}
