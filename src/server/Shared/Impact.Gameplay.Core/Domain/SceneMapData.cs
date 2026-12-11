namespace Impact.Server.Domain;

// .58 C_Biology column 21 -> definition+0xF4 at 0x14120FF0B (DWORD).
// TemplateMaxHp is a birth baseline; runtime HP remains scene-owned.
public sealed record SceneBiologyDefinition(uint ClientId, string NameBase, string? NameCn,
    string CategoryRaw, IReadOnlyList<string> RawFields, uint? TemplateMaxHp = null, byte? TemplateLevel = null,
    uint? TemplateAiClientId = null, CandidateAiMovementDefinition? CandidateAiMovement = null,
    float? TemplateAttackRange = null, bool TemplateAttackRangeWasEmpty = false,
    int? TemplateCategory = null, bool TemplateCategoryWasEmpty = false,
    ulong? TemplateFlags = null, bool TemplateFlagsWasEmpty = false,
    CandidateModelBoundsDefinition? CandidateModelBounds = null,
    CandidateBiologyCombatDefinition? CandidateCombat = null,
    BiologyMotionDefinition? MotionModel = null,
    IReadOnlyList<MotionTimelineDefinition>? ModelMeleeTimelines = null,
    ModelActionDefinition? ModelActions = null)
{
    public const int InteractionTypeSourceIndex = 10;
    public uint? TemplateInteractionType => RawFields.Count > InteractionTypeSourceIndex
        && uint.TryParse(RawFields[InteractionTypeSourceIndex], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var type) ? type : null;
    public CurrentBiologyTemplateAttribute? TemplateAttribute { get; init; }
    public IReadOnlyList<string> MapIconKeys { get; init; } = [];
    public string DisplayName => string.IsNullOrEmpty(NameCn) ? NameBase : NameCn;

    // .58 column 9 -> template byte+0xD4 at 0x14120FD64, zero-extended to actorData+12
    // at 0x14045E0FF. Templates 63499/63500 explicitly skip this ordinary initialization.
    public static bool SupportsTemplateLevel(uint biologyClientId) => biologyClientId is not (63499 or 63500);
}

// C_Biology .58 column 28 -> definition DWORD+296. Current C_Ai source columns
// 4/7 are read by original AI key; Walk/Run meanings are V15 business candidates.
// Biology column 15 is an attack-range candidate and must not supply these speeds.
public sealed record CandidateAiMovementDefinition(uint AiClientId, float WalkSpeed, float RunSpeed,
    string ClientKey, int SourceRow, string SourceTable, string SourceVersion, string SourceSha256,
    IReadOnlyList<string> RawFields, CandidateAiRuntimeDefinition? Runtime = null)
{
    public string Interpretation => "Current C_Ai prefix layout confirmed; Walk/Run are V15 business candidates.";
}

// .58 parser 0x141238660 confirms source columns 2/3/5/6/8/9/10 and
// native float empty -> 0. Roam/Scan/Search/Guard meanings are V15 candidates.
// Field9/10 keep neutral names; gameplay policy must interpret signed chances
// and the zero Guard default separately from the source's actual byte/float types.
public sealed record CandidateAiRuntimeDefinition(uint AiClientId, byte RoamChance,
    float RoamRange, bool RoamRangeWasEmpty, byte ScanChance, float SearchRadius,
    bool SearchRadiusWasEmpty, float GuardRadius, bool GuardWasEmpty, byte Field9, byte Field10,
    string ClientKey, int SourceRow, string SourceTable, string SourceVersion, string SourceSha256,
    IReadOnlyList<string> RawFields)
{
    // V15 A727B0 interprets current original9's mapped BYTE as signed.
    // The ordinary controller uses the shared, collision-qualified retreat adapter.
    public sbyte KeepDistanceChance => unchecked((sbyte)Field9);
    public IReadOnlyList<sbyte>? PhaseHpThresholds { get; init; }
    public string Interpretation => "Current C_Ai prefix layout confirmed; AI behavior is a V15 business candidate.";
}

// The patrol key and its complete source fields are confirmed. Mode, timing and
// the remaining numeric fields deliberately have no inferred gameplay names.
public sealed record ScenePatrolDefinition(string ClientKey, uint? ClientId, int SourceRow,
    IReadOnlyList<string> RawFields, string? RawText);

public sealed record SceneBiologyPlacement(string ClientKey, uint? ClientId, int SourceRow,
    uint BiologyClientId, string PatrolClientKey, float X, float Y,
    SceneBiologyDefinition Definition, ScenePatrolDefinition? Patrol,
    IReadOnlyList<string> RawFields, string? RawText, SceneSpawnDefinition? SpawnDefinition = null);

public enum SceneLoadIssueKind
{
    InvalidBiologyId,
    InvalidPosition,
    MissingBiologyDefinition,
    AmbiguousBiologyDefinition,
    MissingPatrol,
    AmbiguousPatrol,
    AmbiguousTranslation,
    InvalidTemplateMaxHp,
    InvalidTemplateLevel,
    UnsupportedSpecialTemplateLevel,
    InvalidTemplateAiClientId,
    MissingAiMovementSource,
    UnsupportedAiMovementLayout,
    MissingAiMovementDefinition,
    AmbiguousAiMovementDefinition,
    InvalidAiMovementSpeed,
    InvalidAiRuntimeDefinition,
    InvalidTemplateAttackRange,
    InvalidTemplateCategory,
    InvalidTemplateFlags,
    UnavailableModelBoundsDefinition,
    InvalidTemplateCombatInputs,
    UnavailableMotionDefinition
}

public sealed record SceneLoadIssue(SceneLoadIssueKind Kind, string Section, string ClientKey,
    int SourceRow, uint? BiologyClientId, string Detail);

// Biology contains usable placements only. Every skipped placement is included
// in Issues; missing patrol data leaves an otherwise valid fixed position usable.
public sealed record SceneMapData(uint MapClientId, string Name, string SceneKey,
    IReadOnlyList<SceneBiologyPlacement> Biology,
    IReadOnlyList<ScenePatrolDefinition> Patrols,
    IReadOnlyList<SceneLoadIssue> Issues)
{
    public SceneMapPlayerEffectSource? PlayerEffects { get; init; }
    public SceneCollisionMap? Collision { get; init; }
    public string? CollisionIssue { get; init; }
    public IReadOnlyList<SceneScriptEventSource> Events { get; init; } = [];
    public Func<uint, SceneGeneratorEventGraph?>? GeneratorEvents { get; init; }
    public Func<uint, string?>? GeneratorEventDiagnostic { get; init; }
    public SceneScriptEffectSource? ScriptEffects { get; init; }
    public IReadOnlyDictionary<uint, string> CandidateDialogueTexts { get; init; } = new Dictionary<uint, string>();
}

// Original43 is a current player-state effect vector under an explicit server
// candidate. Its SQL/dictionary meaning remains unverified. Original42 is
// retained for evidence and supplies no Boolean, level or duration here.
public sealed record SceneMapPlayerEffectSource(uint MapClientId, int SourceRow,
    string SourceSha256, string ResourceHash, string NeighborRaw, string VectorRaw,
    IReadOnlyList<uint> EffectIds, string? Diagnostic = null)
{
    public const int OriginalColumn = 43;
    public const string Policy = "current-node43-player-map-source-candidate-v1";
}

public sealed record SceneMapPlayerEffectFlags(uint EffectId, uint RawFlags, string SourceSha256);
public sealed record SceneMapPlayerEffectPlan(SceneMapPlayerEffectSource Source,
    IReadOnlyList<SceneMapPlayerEffectFlags> EffectFlags);

public sealed record SceneScriptEffectSource(SceneCombatEffectRuntimeKey Key,
    Func<uint, CandidateCombatEffectProgramLookup> Programs);

public sealed record SceneScriptEventSource(string ClientKey, IReadOnlyList<string> Fields);

public sealed record SceneMapReference(uint MapClientId, string Name, string SceneKey);
