using System.Collections.Frozen;

namespace Impact.Server.Domain;

/// <summary>An authoritative, incarnation-bound view supplied by the effect owner.</summary>
public sealed record SceneKnownEnchantState(bool IsComplete,
    IReadOnlyDictionary<uint, ushort> Stacks)
{
    // Stacks uses SceneEnchantIdentity.StateKey: an event's signed-negative
    // key must be decoded before any canonical resource lookup. Same-namespace
    // unequal source stacks remain incomplete; cross-namespace stacks differ
    // legitimately and must not poison the complete owner view.
    internal IReadOnlyDictionary<uint, CandidateCombatEffectProgram> EquipmentEventPrograms { get; init; }
        = new Dictionary<uint, CandidateCombatEffectProgram>();
    // Complete runtime instances retain caster/incarnation, stack, phase and
    // pinned command provenance even when a scalar stack lookup is ambiguous.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<CandidateCombatEffectInstance> RuntimeInstances { get; internal init; } = [];
    internal CandidateCombatEffectProgram? Program(uint stateKey, Func<uint, CandidateCombatEffectProgramLookup> lookup)
    {
        if (!SceneEnchantIdentity.TryFromStateKey(stateKey, out var identity)) return null;
        if (EquipmentEventPrograms.TryGetValue(stateKey, out var pinned))
            return pinned.Definition.EffectId == identity.EffectId
                && pinned.Definition.IsEventProjection == identity.IsEventProjection ? pinned : null;
        var ordinary = lookup(identity.EffectId).Program;
        return identity.IsEventProjection ? ordinary?.EventProgram?.Program : ordinary;
    }
    internal IEnumerable<CandidateCombatEffectProgram?> Programs(uint stateKey,
        Func<uint, CandidateCombatEffectProgramLookup> lookup)
    {
        var matches = RuntimeInstances.Where(instance => SceneEnchantIdentity.Key(instance.Definition) == stateKey).ToArray();
        if (matches.Length == 0) { yield return Program(stateKey, lookup); yield break; }
        foreach (var instance in matches)
        {
            var ordinary = lookup(instance.Definition.EffectId).Program;
            yield return instance.Definition.RuntimeProgram
                ?? (instance.Definition.IsEventProjection ? ordinary?.EventProgram?.Program : ordinary);
        }
    }
    public IReadOnlyDictionary<uint, ushort> TypeStacks { get; init; } = new Dictionary<uint, ushort>();
    public bool TypesComplete { get; init; } = Stacks.Count == 0;
    // Only Runtime publication establishes kind18 contribution ownership.
    public IReadOnlySet<uint> RuntimeSpellGroupEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeShieldEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeDeathProtectionEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeHealthFloorEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeDamageTransferEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeLinearBlockEffects { get; init; } = FrozenSet<uint>.Empty;
    public IReadOnlySet<uint> RuntimeSkillBlockEffects { get; init; } = FrozenSet<uint>.Empty;
    // Exact runtime publication distinguishes a depleted macro2006 source
    // from the same still-present effect before its uses were consumed.
    public bool RuntimeTemporarySkillsComplete { get; init; }
    public IReadOnlyDictionary<ushort, ushort> RuntimeTemporarySkills { get; init; } = FrozenDictionary<ushort, ushort>.Empty;
    public IReadOnlyDictionary<ushort, ushort> RuntimeTemporarySkillReplacements { get; init; } = FrozenDictionary<ushort, ushort>.Empty;
    public static SceneKnownEnchantState KnownEmpty { get; } = new(true,
        new System.Collections.ObjectModel.ReadOnlyDictionary<uint, ushort>(
            new Dictionary<uint, ushort>()));
    public SceneKnownEnchantState Freeze() => this with
    {
        Stacks = Stacks.ToFrozenDictionary(), TypeStacks = TypeStacks.ToFrozenDictionary(),
        RuntimeTemporarySkills = RuntimeTemporarySkills.ToFrozenDictionary(),
        RuntimeTemporarySkillReplacements = RuntimeTemporarySkillReplacements.ToFrozenDictionary(),
        RuntimeSpellGroupEffects = RuntimeSpellGroupEffects.ToFrozenSet(),
        RuntimeShieldEffects = RuntimeShieldEffects.ToFrozenSet(),
        RuntimeDeathProtectionEffects = RuntimeDeathProtectionEffects.ToFrozenSet(),
        RuntimeHealthFloorEffects = RuntimeHealthFloorEffects.ToFrozenSet(),
        RuntimeDamageTransferEffects = RuntimeDamageTransferEffects.ToFrozenSet(),
        RuntimeLinearBlockEffects = RuntimeLinearBlockEffects.ToFrozenSet(),
        RuntimeSkillBlockEffects = RuntimeSkillBlockEffects.ToFrozenSet(),
        EquipmentEventPrograms = EquipmentEventPrograms.ToFrozenDictionary(),
        RuntimeInstances = Array.AsReadOnly(RuntimeInstances.ToArray())
    };
}

public sealed record CurrentEnchantMacro(uint Kind, IReadOnlyList<decimal> Parameters);

// V15 3103 becomes EnchantStack(id,min,max,requirePresent=true,subjectCaster=false).
// Empty source min/max are native zero and the command initializer changes each to one.
public sealed record CandidateEnchantStackCondition(uint EffectId, short MinimumStack,
    short MaximumStack, bool RequirePresent, bool SubjectCaster)
{
    public bool ByType { get; init; }
    public bool SubjectOwner { get; init; }
    // Only a compiler-qualified event's exact self-absence predicate may use
    // the live event-instance view, excluding permanent registration markers.
    internal bool ActiveEventInstanceOnly { get; init; }
    public bool TryEvaluate(SceneKnownEnchantState target, out bool satisfied)
    {
        satisfied = false;
        return !SubjectCaster && !SubjectOwner && TryEvaluateSubject(target, out satisfied);
    }

    public bool TryEvaluate(SceneKnownEnchantState target, SceneKnownEnchantState caster,
        out bool satisfied)
    {
        satisfied = false;
        return !SubjectOwner && TryEvaluateSubject(SubjectCaster ? caster : target, out satisfied);
    }

    public bool TryEvaluate(SceneKnownEnchantState target, SceneKnownEnchantState caster,
        SceneKnownEnchantState? owner, out bool satisfied)
    {
        satisfied = false;
        // A non-pet or departed owner fails the predicate, including the absent branch.
        return SubjectOwner ? owner is null || TryEvaluateSubject(owner, out satisfied)
            : TryEvaluate(target, caster, out satisfied);
    }

    private bool TryEvaluateSubject(SceneKnownEnchantState subject, out bool satisfied)
    {
        satisfied = false;
        if (!subject.IsComplete || ByType && !subject.TypesComplete || EffectId == 0 || MinimumStack < 1 ||
            MaximumStack < MinimumStack) return false;
        var stacks = ByType ? subject.TypeStacks.ToDictionary(p => (uint)p.Key, p => p.Value) : subject.Stacks;
        var inRange = stacks.TryGetValue(EffectId, out var stack) &&
            stack >= MinimumStack && stack <= MaximumStack;
        satisfied = RequirePresent ? inRange : !inRange;
        return true;
    }
}

public sealed record CurrentSkillSuppressedChildEffect(uint RootEffectId, uint ChildEffectId,
    short ProbabilityPercent, int DurationTenths, bool ForceZeroLevel,
    CandidateEnchantStackCondition Condition, IReadOnlyList<CurrentEnchantMacro> ChildMacros,
    string SourceSha256, string Provenance);

public sealed record CurrentSkillEmptyEffectQualification(CurrentSkillSuppressedChildEffect? Definition,
    bool ChildConditionSatisfied, string Detail);
