namespace Impact.Server.Domain;

public sealed record SceneMonsterSkillPhase(sbyte HpThreshold, sbyte BattleChance,
    ushort BattleSkillId, short TimingSeconds, IReadOnlyList<ushort> TimedSkills)
{
    // Current Impact reference confirmed; its execution trigger is not recovered.
    public uint WhiffSkillId { get; init; }
    // Current DWORD layout; business triggers are explicitly V15 candidates.
    public uint StageDialogueId { get; init; }
    public uint StageEffectId { get; init; }
    public uint BattleDialogueId { get; init; }
    public uint TimedDialogueId { get; init; }
    public string? StageDialogue { get; init; }
    public string? BattleDialogue { get; init; }
    public string? TimedDialogue { get; init; }
    public bool StageEffectQualified { get; init; }
}
public sealed record SceneMonsterSkillAction(CurrentTargetedSkillDefinition Definition,
    IReadOnlyList<TimeSpan> Hits, IReadOnlyList<uint> Reactions, TimeSpan End,
    TimeSpan Cooldown, IReadOnlyList<string> EffectGaps)
{
    public static bool SupportsPlayerTarget(CurrentTargetedSkillDefinition definition) => definition.TargetMode is 4 or 5;
    public bool IsOwnedUtility => IsOwnedUtilityDefinition(Definition);
    // Explicit local capability for a finite, effect-only self action on a
    // current owned biology. The caller still owns complete roots, model hit/
    // End, current owner/source lifetime, controls and atomic effect admission.
    // In particular mode1 damage/healing and held/linked/secondary controls do
    // not become executable merely because this new target family exists.
    public static bool IsOwnedSelfUtilityDefinition(CurrentTargetedSkillDefinition spell)
    {
        if (spell is not { Kind: 2 or 18, TargetMode: 1, AreaShapeMode: 0,
                AreaShapeExtent: 0, MaximumRange: 0, AnimationSelector: > 0 and <= (uint)short.MaxValue,
                WeaponMask: 0, DefinitionFlags: 0, AdditionalRootEffects: null,
                PairedChargeEffects: null, GroundField: null }
            || !IsOwnedUtilityDefinition(spell) || spell.RawFields.Count != 87
            || spell.EffectIds.Count == 0 || spell.EffectIds.Any(id => id == 0)
            || spell.EffectIds.Distinct().Count() != spell.EffectIds.Count
            || spell.EnchantId != spell.EffectIds[0] || spell.CooldownTenths < 0
            || spell.RootEffects is not { CandidateProbabilityPercent: > 0 and <= 100,
                CandidateDurationTenths: > 0 and <= short.MaxValue }
            || spell.Damage.InaccuracyRate != 0 || spell.Damage.HitRateRevision != 0
            || spell.Damage.CriticalRateRevision != 0) return false;
        // Plain self effects have no preparation, held/repeat/ground controls,
        // additional roots, dependency, special selector or special parameters.
        // Source visuals/text, normal cooldown/group and formula basis remain.
        int[] unusedControls = [3, 32, 35, 36, 37, 42, 43, 44, 45, 46, 47, 48,
            49, 50, 51, 52, 53, 54, 66, 67, 68, 69, 70, 71, 72, 73, 74, 76,
            80, 81, 82, 83, 84, 85, 86];
        return unusedControls.All(column => spell.RawFields[column - 1] is "" or "0");
    }
    public static bool IsOwnedCenteredDamageDefinition(CurrentTargetedSkillDefinition spell)
        => spell.TargetMode == 0 && spell.AreaShapeMode == 0 && spell.AreaShapeExtent > 0
            && spell.Damage.Attribute is >= 0 and <= 6;
    public static bool IsOwnedUtilityDefinition(CurrentTargetedSkillDefinition spell)
        => spell.Damage.Attribute == 7 && spell.Damage.AttackOffset == 0
            && spell.Damage.Damage == 0 && spell.Damage.AttrPlus == 0 && spell.Damage.AttrPlusRate == 0;
    public static bool IsOwnedCenteredUtilityDefinition(CurrentTargetedSkillDefinition spell)
        => IsOwnedUtilityDefinition(spell) && spell.TargetMode == 3 && spell.AreaShapeMode == 0
            && float.IsFinite(spell.AreaShapeExtent) && spell.AreaShapeExtent > 0;
    public static bool IsOwnedTargetAreaDefinition(CurrentTargetedSkillDefinition spell)
        => SupportsPlayerTarget(spell) && !IsOwnedUtilityDefinition(spell)
            && spell.AreaShapeMode is 0 or 1 or 2 or 16 && float.IsFinite(spell.AreaShapeExtent) && spell.AreaShapeExtent > 0;
    public IReadOnlyList<bool> EffectKeys { get; init; } = [];
    // Hits is the legacy execution-offset vector. This typed provenance marks
    // its single locally scheduled End settlement; it is not a Motion hit key.
    public CandidateOwnedProjectileEndTiming? CandidateEndSettlement { get; init; }
    // Current original37 DWORD+396, native warning lifetime in tenths;
    // server pre-cast use remains an explicitly qualified candidate.
    public TimeSpan Preparation { get; init; }
}
public sealed record SceneMonsterSkillProfile(uint BiologyId, uint AiId,
    IReadOnlyList<SceneMonsterSkillPhase> Phases,
    IReadOnlyDictionary<ushort, SceneMonsterSkillAction> Actions,
    CandidatePlayerSkillAttacker? Attacker, float? BodyRadius, IReadOnlyList<string> Gaps)
{
    public SceneMonsterSkillEffectSource? Effects { get; init; }
    public IReadOnlyList<uint> CandidateBirthEffects { get; init; } = [];
    // Exact current AI with no action references. A qualified nonattacking
    // birth graph owns periodic work; retained template speeds do not install
    // a moving controller for a finite fixed-effect emitter.
    public bool BirthEffectEmitterOnly { get; init; }
    // A complete current category6 owned AI can intentionally have neither
    // actions nor a birth graph. It owns lifecycle/presentation only; absence
    // of a skill is not permission to synthesize an attack or recovery tick.
    public bool IdleOwned { get; init; }
    // Existence in C_Spell is separate from this server's executable capabilities.
    public IReadOnlySet<ushort>? KnownSkillIds { get; init; }
    // Explicit local friendly-summon policy: current source order, separate
    // skill/group deadlines and animation recovery. Empty retains AI phases.
    public IReadOnlyList<ushort> OwnedAutomaticActions { get; init; } = [];
    // Current C33936 operations101..105 refer to original partner groups,
    // not positions in a compacted list of nonempty skill groups.
    public IReadOnlyDictionary<ushort, ushort> OwnedCommandActions { get; init; } = new Dictionary<ushort, ushort>();
    // Current interaction type5 qualifies the ordinary-monster shout branch;
    // V15 native type11 is not copied into current entity classification.
    public bool OrdinaryStageShout { get; init; }
    // A source binding is not an executable AI decision. Whiff definitions
    // remain separate until their actual trigger/target policy is recovered.
    public IReadOnlyList<SceneMonsterWhiffSkillReference> WhiffSkills { get; init; } = [];
}
public sealed record SceneMonsterWhiffSkillReference(int Phase, uint SkillId,
    CurrentTargetedSkillDefinition? Definition, IReadOnlyList<string> Gaps);
public sealed record SceneMonsterSkillEffectSource(SceneCombatEffectRuntimeKey Key,
    Func<uint, CandidateCombatEffectProgramLookup> Programs);
