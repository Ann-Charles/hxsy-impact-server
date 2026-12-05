using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

/// <summary>
/// Resolves the actual 1082 child and its pre-execution 3103 condition from the
/// canonical Impact table. A false child condition is a successful, empty effect
/// path; unknown target state or a satisfied condition needs its effect consumer.
/// </summary>
public sealed class CurrentSkillEffectCatalog(ClientResourceCatalog resources)
{
    private readonly ConcurrentDictionary<uint, Lazy<LookupResult>> definitions = new();
    // Same hash-checked resource owner; no alternate static definition source.
    private readonly Lazy<ClientCombatEffectProgramCatalog> programs = new(() => new(new(resources), new(resources)));
    private readonly Lazy<CandidateExpertMarkerDefinitions> temporarySwapMarkers = new(() => ClientTemporarySwapMarkerCatalog.Read(resources));

    public ClientCombatEffectProgramCatalog Programs => programs.Value;
    internal CandidateExpertMarkerDefinitions TemporarySwapMarkers => temporarySwapMarkers.Value;

    private readonly ConcurrentDictionary<uint, Lazy<string?>> displayNames = new();
    public string? GetDisplayName(uint effectId) => displayNames.GetOrAdd(effectId,
        id => new(() =>
        {
            var source = resources.GetSourceInfo("T_Enchant_cn.ini");
            var rows = resources.GetByClientId("T_Enchant_cn.ini", id);
            // Current localized effect layout, shared with ClientItemBrowseCatalog.
            return source?.ColumnCount == 6 && rows.Count == 1 && rows[0].Fields.Length == 6
                && !string.IsNullOrWhiteSpace(rows[0].Fields[1]) ? rows[0].Fields[1] : null;
        })).Value;

    public ClientBiologyAttributeCatalog BiologyAttributes { get; } = new(resources);

    public bool TryQualifyOrdinaryBiologyRoot(uint biologyId, out bool eligible)
    {
        eligible = false;
        var rows = resources.GetByClientId("C_Biology.ini", biologyId);
        if (rows.Count != 1 || rows[0].Fields.Length != 71) return false;
        var raw = rows[0].Fields[11];
        if (raw.Length != 0 && !ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        var flags = raw.Length == 0 ? 0 : ulong.Parse(raw, CultureInfo.InvariantCulture);
        // Current template field12; its 0x8000 admission is a V15 candidate.
        eligible = (flags & 0x8000) == 0;
        return true;
    }

    public SceneCombatEffectRuntimeKey GetRuntimeKey(string policy)
    {
        var source = resources.GetSourceInfo("C_Enchant.ini")
            ?? throw new InvalidDataException("Current effect source is missing.");
        if (source.ColumnCount != 63) throw new InvalidDataException("Current effect source layout is unavailable.");
        return new(source.Sha256, source.ResourceHash, policy);
    }

    public bool TryQualifyUnmodifiedSpellSource(SceneKnownEnchantState state,
        out CurrentUnmodifiedSpellSourceQualification? qualification, out string? reason,
        PlayerBattleAttributeSnapshot? compiledAttributes = null, bool targetMovementOnly = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        qualification = null;
        reason = "source-spell-modifier-state-unavailable";
        if (!state.IsComplete || state.Stacks is null)
        {
            var ambiguous = state.RuntimeInstances.GroupBy(instance => SceneEnchantIdentity.Key(instance.Definition))
                .Where(group => group.Select(instance => instance.Stack).Distinct().Count() > 1)
                .Select(group => SceneEnchantIdentity.TryFromStateKey(group.Key, out var identity)
                    ? identity.ToString() : $"invalid/{group.Key}").ToArray();
            if (ambiguous.Length != 0) reason += "/same-namespace-stack-ambiguous=" + string.Join(',', ambiguous);
            return false;
        }
        foreach (var (stateKey, stack) in state.Stacks)
        {
            if (!SceneEnchantIdentity.TryFromStateKey(stateKey, out var identity) || stack == 0 || stack > short.MaxValue)
            { reason = $"effect-state-key{stateKey}: invalid-source-spell-modifier-stack"; return false; }
            var id = identity.EffectId;
            var lookup = Programs.Get(id);
            foreach (var candidate in state.Programs(stateKey, Programs.Get))
            {
                if (candidate is not { } program)
                { reason = $"effect{id}: {lookup.Reason ?? "source-effect-definition-unavailable"}"; return false; }
                if (!identity.IsEventProjection && compiledAttributes is { CanCalculateCombat: true })
                {
                    // A predicate marker can represent a fully composed passive,
                    // including passive-only level/replacement channels. Prove each
                    // consumed source slot against this frame instead of asking the
                    // active Buff decoder to own it a second time. Child reference
                    // levels are already inherited from the registered parent.
                    var passiveRows = compiledAttributes.Totals.SelectMany(total => total.Sources)
                        .Where(row => row.Source.Kind == AttributeSourceKind.Passive && row.EffectId == id).ToArray();
                    var projected = passiveRows.Where(row => row.MacroKind is not null and not (2301 or 2304))
                        .Select(row => (row.SourceSlot, Kind: row.MacroKind!.Value)).ToHashSet();
                    var projectedGrants = passiveRows.Where(row => row.MacroKind is 2301 or 2304
                        && row.Definition.Id == $"effect.marker.{id}" && row.Value == 1)
                        .Select(row => (row.SourceSlot, Kind: row.MacroKind!.Value)).ToHashSet();
                    if (passiveRows.Length != 0)
                    {
                        // The passive producer consumes legal grants/replacements
                        // into its registration vector rather than an attribute
                        // row. Validate that same shape/current spell references;
                        // an active Buff or unbacked marker gains no such exemption.
                        var remaining = program.Definition.Macros.Where(macro => !projected.Contains((macro.SourceSlot, macro.Kind))
                            && !(projectedGrants.Contains((macro.SourceSlot, macro.Kind))
                                && Programs.CommandFactory.IsValidatedPassiveSkillGrant(macro))).ToArray();
                        if (remaining.Length == 0) continue;
                        if (remaining.Length != program.Definition.Macros.Count)
                            program = Programs.CommandFactory.Compile(program.Definition with
                            {
                                Macros = remaining,
                                EventMacroSlots = program.Definition.EventMacroSlots.Where(slot => remaining.Any(macro => macro.SourceSlot == slot)).ToArray()
                            });
                    }
                }
                if (targetMovementOnly && program.SpellGroups.Count != 0 && !state.RuntimeSpellGroupEffects.Contains(id))
                { reason = $"effect{id}: target-spell-group-contribution-owner-unavailable"; return false; }
                if (program.Shields.Count != 0 && !state.RuntimeShieldEffects.Contains(id))
                { reason = $"effect{id}: times-shield-runtime-owner-unavailable"; return false; }
                if (program.DeathProtections.Count != 0 && !state.RuntimeDeathProtectionEffects.Contains(id))
                { reason = $"effect{id}: death-protection-runtime-owner-unavailable"; return false; }
                if (program.HealthFloors.Count != 0 && !state.RuntimeHealthFloorEffects.Contains(id))
                { reason = $"effect{id}: health-floor-runtime-owner-unavailable"; return false; }
                if (program.LinearBlocks.Count != 0 && !state.RuntimeLinearBlockEffects.Contains(id))
                { reason = $"effect{id}: linear-block-runtime-owner-unavailable"; return false; }
                if (program.SkillBlocks.Count != 0 && !state.RuntimeSkillBlockEffects.Contains(id))
                { reason = $"effect{id}: skill-block-runtime-owner-unavailable"; return false; }
                if (program.DamageTransfers.Count != 0 && !state.RuntimeDamageTransferEffects.Contains(id))
                { reason = $"effect{id}: damage-transfer-runtime-owner-unavailable"; return false; }
                if (program.SwappedSkills.Count != 0 && !state.RuntimeTemporarySkillsComplete)
                { reason = $"effect{id}: temporary-skill-replacement-runtime-owner-unavailable"; return false; }
                if (program.Definition.Macros.Any(macro => macro.Kind == 2301)
                    && (program.GrantedSkills.Count == 0 || !state.RuntimeTemporarySkillsComplete
                    || !state.RuntimeInstances.Any(instance => SceneEnchantIdentity.Key(instance.Definition) == stateKey)
                    || program.GrantedSkills.Any(skill => !state.RuntimeTemporarySkills.TryGetValue(skill, out var level) || level != 1)))
                { reason = $"effect{id}: temporary-skill-grant-runtime-owner-unavailable"; return false; }
                if (program.BasicAttributes.Count != 0 && !(targetMovementOnly && program.BasicAttributes.All(m => m.Kind == 2051))
                    && (compiledAttributes is not { CanCalculateCombat: true }
                    || compiledAttributes.Core?.Biology is null && compiledAttributes.Core?.PanelProfile?.AttributeBuildPlan is null
                    // PredicateState also carries complete current passive sources.
                    // Their exact EffectId is backed by the same immutable compiled
                    // frame; requiring a Buff owner rejects real road/expert sources
                    // only when a child enters this shared qualifier.
                    || !compiledAttributes.Totals.Any(t => t.Sources.Any(s => s.Source.Kind is AttributeSourceKind.Buff or AttributeSourceKind.Passive
                        && s.EffectId == id))))
                { reason = $"effect{id}: source-basic-attribute-snapshot-unavailable"; return false; }
                // Explicit command semantics: these implemented channels contain
                // no global level, group14/kind0 level, per-spell duration or group3
                // duration producer. Unknown/event commands cannot imply zero.
                // Known generated control commands have a separate runtime owner;
                // proving formula neutrality grants no hidden-child execution.
                if (program.Gaps.Count != 0 || !targetMovementOnly && !HasFormulaNeutralGeneratedCommands(program) || program.Definition.Macros.Any(macro => macro.Kind is not
                    (1002 or 1003 or 1004 or 1081 or 1082 or 1083 or 1084 or 1085 or 7001 or 7002 or 7003 or 7004 or 7011 or 7016 or 7020 or 1821 or 1823 or 1995 or 2078 or 2087 or 3101 or 3102 or 3103 or 3104 or 3105 or 3107 or 2050 or 2142 or 2164 or 3001 or 3024 or 3025 or 3027 or 3029 or 2136 or 2215 or 2217 or 2302)
                    && macro.Kind is not (1031 or 1999 or 2077 or 1080 or 3002 or 3023 or 3032 or 3033 or 3034 or 2069 or 1002 or 1072 or 7005 or 2074)
                    && macro.Kind is not (1087 or 2304 or 7021)
                    && !HasFormulaNeutralSceneCommand(program, macro)
                    && !(program.EventProgram is not null && program.Definition.EventMacroSlots.Contains(macro.SourceSlot))
                    && !program.BasicAttributes.Contains(macro)))
                { reason = $"effect{id}: source-spell-modifier-consumer-unavailable"; return false; }
            }
        }
        var snapshot = state.Freeze();
        const string provenance = "Complete current source enchant snapshot; implemented element/control/motion/override/child/remove commands contain no spell level or duration contribution";
        var duration = new CandidateSpellRootDurationModifiers(0, 0, provenance)
        {
            GroupAdditions = new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, int>((compiledAttributes?.Totals ?? [])
                .Where(t => t.Definition.Id.StartsWith("combat.spell-modifier.8.", StringComparison.Ordinal))
                .ToDictionary(t => t.Definition.Condition.SkillGroup!.Value, t => checked((int)t.Value)))
        };
        qualification = new(snapshot, new(0, 0, 0, provenance)
        {
            WeaponGroupLevels = compiledAttributes?.Skills.GroupLevels ?? new Dictionary<ushort, int>()
        }, duration);
        reason = null;
        return true;
    }

    private bool HasFormulaNeutralSceneCommand(CandidateCombatEffectProgram program, CurrentCombatEffectMacro macro)
    {
        // Successful compilation and the matching emitted source slot prove
        // these channels change scene motion/control/events, not skill level or root
        // duration. They do not grant a cast or replay their Once commands:
        // the actual scene admission still owns float/NoSkill/NoMove gates.
        var mapping = Programs.CommandFactory.Describe(macro.Kind);
        if (mapping.Status != EffectCommandMappingStatus.ExistingCandidate) return false;
        bool HasCompiledCommand(CandidateCombatEffectProgram compiled) => mapping.Family switch
        {
            EffectCommandFamily.Movement => compiled.Movement.Any(command => command.SourceSlot == macro.SourceSlot)
                || compiled.Once.Any(command => command.SourceSlot == macro.SourceSlot && command is
                    (CandidateEffectDisplacementCommand or CandidateEffectFloatCommand
                        or CandidateEffectActiveFloatCommand or CandidateEffectTraceFloatCommand or CandidateEffectFloatDownCommand)),
            // Taunt owns an exact scene AI target through its active effect
            // lifetime. Its compiled one-shot command installs that owner;
            // qualification only proves formula neutrality and never replays it.
            EffectCommandFamily.Control => compiled.Controls.Any(command => command.SourceSlot == macro.SourceSlot)
                || compiled.SkillBlocks.Any(command => command.SourceSlot == macro.SourceSlot)
                || compiled.Once.Any(command => command.SourceSlot == macro.SourceSlot
                    && command is CandidateEffectTauntCommand or CandidateEffectThreatCommand or CandidateEffectCharmCommand),
            // A successfully mapped stack predicate owns no spell level or
            // duration channel. Match its complete typed value, including
            // caster/owner/type/presence semantics; qualification never
            // evaluates, removes or replays the condition itself.
            EffectCommandFamily.Condition => compiled.ActorConditions.Any(command => command.SourceSlot == macro.SourceSlot)
                || macro.Command is { } conditionMacro
                    && TryMapStackCondition(conditionMacro, out var condition, out _)
                    && condition is not null && compiled.Conditions.Contains(condition),
            // Scene production and presentation already have typed scene
            // consumers. Their Once receipt is not a level/duration producer;
            // prove the exact macro/command slot without queueing it again or
            // exempting the holder from its independent NoMagic/NoMove gates.
            EffectCommandFamily.SceneEvent => compiled.Once.Any(command => command.SourceSlot == macro.SourceSlot
                && (macro.Kind, command) is (1076, CandidateEffectSceneEventCommand)
                    or (1077, CandidateEffectScreenMessageCommand) or (1078, CandidateEffectSayCommand)),
            // A consumed siphon Once owns HP, not later spell level/duration.
            // Prove the exact compiled slot without replaying its recovery.
            EffectCommandFamily.PeriodicHealth => compiled.Once.Any(command => command.SourceSlot == macro.SourceSlot
                && command is CandidateEffectSiphonCommand),
            EffectCommandFamily.ProfessionResource => compiled.Once.Any(command => command.SourceSlot == macro.SourceSlot
                && (macro.Kind, command) is (3036, CandidateEffectDestinyGainCommand)
                    or (3037, CandidateEffectCooldownResetCommand { RequiredProfessionMask: CandidateStarballResourceCapabilities.ClassMask })),
            // Temporary grants own registration through their exact active
            // instance; they do not contribute spell level or duration. The
            // caller has separately proved the published runtime grant owner.
            // Check the full current grant shape and this slot's emitted IDs,
            // without replaying the grant or omitting sibling predicates.
            EffectCommandFamily.SpellGroup => macro.Kind == 2301
                && Programs.CommandFactory.IsValidatedPassiveSkillGrant(macro)
                && macro.Command is { Parameters.Count: 6 } grant
                && grant.Parameters.Take(3).Where(value => value != 0)
                    .All(value => compiled.GrantedSkills.Contains((ushort)value)),
            // HP thresholds remain owned by the damage/effect lifecycle. They
            // do not modify the caster's spell level or root duration.
            EffectCommandFamily.Shield => compiled.HealthFloors.Any(command => command.SourceSlot == macro.SourceSlot)
                || compiled.DamageTransfers.Any(command => command.SourceSlot == macro.SourceSlot)
                || compiled.LinearBlocks.Any(command => command.SourceSlot == macro.SourceSlot),
            _ => false
        };
        if (HasCompiledCommand(program)) return true;
        // A trusted phase projection may have already consumed/removed a
        // one-shot scene command. Prove its formula neutrality against the
        // canonical matching macro; classification must not replay the command
        // or require it to remain in every recipient's active phase.
        return program.Definition.RuntimeProgram is not null
            && Programs.Get(program.Definition.EffectId).Program is { Gaps.Count: 0 } original
            && original.Definition.Macros.Any(candidate => candidate.SourceSlot == macro.SourceSlot
                && candidate.Kind == macro.Kind && candidate.RawParameters.SequenceEqual(macro.RawParameters))
            && HasCompiledCommand(original);
    }

    private bool HasFormulaNeutralGeneratedCommands(CandidateCombatEffectProgram program)
        => program.GeneratedStart.All(generated => generated.Kind == CandidateGeneratedSystemEffectKind.AntiStun
            && program.Definition.Macros.Any(macro => macro.SourceSlot == generated.SourceSlot
                && Programs.CommandFactory.Describe(macro.Kind).Family == EffectCommandFamily.Control
                && HasFormulaNeutralSceneCommand(program, macro))
            && program.Controls.Any(control => control.SourceSlot == generated.SourceSlot && control.Control == CandidateEffectControl.NoMove)
            && program.Controls.Any(control => control.SourceSlot == generated.SourceSlot && control.Control == CandidateEffectControl.NoAttack)
            && program.Controls.Any(control => control.SourceSlot == generated.SourceSlot && control.Control == CandidateEffectControl.NoMagic));

    public bool TryQualifyOrdinarySpellTarget(SceneKnownEnchantState state, out string? reason,
        PlayerBattleAttributeSnapshot? compiledAttributes = null)
    {
        if (TryQualifyUnmodifiedSpellSource(state, out _, out reason, compiledAttributes, targetMovementOnly: true)) return true;
        reason = reason?.StartsWith("source-", StringComparison.Ordinal) == true
            ? "target-" + reason[7..] : "target/" + reason;
        return false;
    }

    // The legacy Session damage branch handles physical spells only. Level
    // qualification alone must never grant it an unconsumed damage modifier.
    // Current 2050/2142 commands address elements1..6; their received-side,
    // self-spell and per-element critical channels do not change physical0.
    public bool TryQualifyUnmodifiedPhysicalSpellSource(SceneKnownEnchantState state,
        out CurrentUnmodifiedSpellSourceQualification? qualification, out string? reason,
        PlayerBattleAttributeSnapshot? compiledAttributes = null)
    {
        if (!TryQualifyUnmodifiedSpellSource(state, out qualification, out reason, compiledAttributes)) return false;
        foreach (var key in qualification!.State.Stacks.Keys)
        {
            foreach (var program in qualification.State.Programs(key, Programs.Get))
            {
                var id = SceneEnchantIdentity.TryFromStateKey(key, out var identity) ? identity.EffectId : 0;
                if (program is null) { qualification = null; reason = $"effect-state-key{key}: physical-spell-program-unavailable"; return false; }
                if (program.Start.Any(command => command.Value != 0 &&
                    (command.Field == CandidateEffectElementField.AttackAgainstElementRate
                        || command.Element == 0 && command.Field is
                            (CandidateEffectElementField.SelfSpellRate or CandidateEffectElementField.CriticalRate
                                or CandidateEffectElementField.CriticalDamage))))
                {
                    qualification = null;
                    reason = $"effect{id}: source-physical-spell-damage-consumer-unavailable";
                    return false;
                }
            }
        }
        return true;
    }

    public bool TryQualifyNoAppliedTargetEffect(uint rootEffectId, SceneKnownEnchantState target,
        out CurrentSkillEmptyEffectQualification? qualification, out string? reason)
    {
        qualification = null;
        if (rootEffectId == 0)
        {
            reason = target.IsComplete ? null : "unknown-target-enchant-state";
            if (reason is not null) return false;
            qualification = new(null, false, "current-spell-has-no-effect-reference");
            return true;
        }
        var result = definitions.GetOrAdd(rootEffectId,
            id => new Lazy<LookupResult>(() => Load(id))).Value;
        reason = result.Reason;
        if (result.Definition is not { } definition) return false;
        if (!definition.Condition.TryEvaluate(target, out var satisfied))
        {
            reason = "unknown-target-enchant-state";
            return false;
        }
        if (satisfied)
        {
            reason = "child-effect-condition-satisfied-needs-effect-consumer";
            return false;
        }
        qualification = new(definition, false, "child-start-condition-false-before-effects-are-registered");
        reason = null;
        return true;
    }

    // Preserve every entry in the native effect vector. An unsupported second
    // entry cannot disappear merely because the first entry has an empty path.
    public bool TryQualifyNoAppliedTargetEffects(CurrentTargetedSkillDefinition definition,
        SceneKnownEnchantState target, out string? reason)
    {
        var ids = definition.EffectIds.Count == 0 ? new[] { definition.EnchantId } : definition.EffectIds;
        foreach (var id in ids)
            if (!TryQualifyNoAppliedTargetEffect(id, target, out _, out reason))
            { reason = $"effect{id}: {reason}"; return false; }
        reason = null;
        return true;
    }

    public CurrentSkillSuppressedChildEffect? GetSuppressedChildDefinition(uint rootEffectId) =>
        definitions.GetOrAdd(rootEffectId, id => new Lazy<LookupResult>(() => Load(id))).Value.Definition;

    // Predicate mapping only. The effect dispatcher must retain the native
    // registration/once/rollback phase; a false predicate is not permission to
    // discard unrelated commands or the entire effect graph.
    public bool TryMapStackCondition(CurrentEnchantMacro macro,
        out CandidateEnchantStackCondition? condition, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(macro);
        condition = null;
        reason = null;
        if (macro.Kind is not (3103 or 3104 or 3107 or 3109))
        { reason = "unsupported-stack-condition-macro"; return false; }
        if (macro.Parameters.Count != 6 || macro.Parameters.Skip(macro.Kind == 3109 ? 4 : 3).Any(value => value != 0)
            || macro.Kind == 3109 && macro.Parameters[3] is not (0 or 1))
        { reason = "unsupported-stack-condition-controls"; return false; }
        try
        {
            var reference = Integer(macro.Parameters[0]);
            var id = checked((uint)Math.Abs((long)reference));
            var minimum = checked((short)Integer(macro.Parameters[1]));
            var maximum = checked((short)Integer(macro.Parameters[2]));
            if (minimum == 0) minimum = 1;
            if (maximum == 0) maximum = 1;
            if (id == 0 || minimum < 1 || maximum < minimum)
            { reason = "invalid-stack-condition"; return false; }
            if (resources.GetByClientId("C_Enchant.ini", id).Count != 1)
            { reason = "missing-or-ambiguous-condition-reference"; return false; }
            condition = new(id, minimum, maximum, macro.Kind == 3109 ? macro.Parameters[3] == 1 : macro.Kind != 3104, macro.Kind == 3107 || reference < 0)
                { SubjectOwner = macro.Kind == 3109 };
            return true;
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        { reason = "malformed-stack-condition-number"; return false; }
    }

    private LookupResult Load(uint rootId)
    {
        try
        {
            var source = resources.GetSourceInfo("C_Enchant.ini");
            if (source is null || source.ColumnCount != 63) return Fail("missing-enchant-layout");
            var roots = resources.GetByClientId("C_Enchant.ini", rootId);
            if (roots.Count != 1 || roots[0].Fields.Length != 63) return Fail("missing-or-ambiguous-root-effect");
            var fields = roots[0].Fields;
            if (Number(fields[37]) != 0) return Fail("unsupported-root-effect-period");
            var rootMacros = ReadMacros(fields);
            if (rootMacros.Count != 1 || rootMacros[0].Kind != 1082) return Fail("unsupported-root-effect-macros");
            var next = rootMacros[0].Parameters;
            // p4 selects this target; p5 selects literal level0. Other
            // selectors create different commands and are never silently ignored.
            if (next[0] != 100 || next[3] != 0 || next[4] is not (0 or 1) || next[5] != 0)
                return Fail("unsupported-next-effect-controls");
            var childId = checked((uint)Integer(next[1]));
            var duration = checked((int)Integer(next[2]));
            if (childId == 0 || duration < 1) return Fail("invalid-next-effect-reference");
            var children = resources.GetByClientId("C_Enchant.ini", childId);
            if (children.Count != 1 || children[0].Fields.Length != 63) return Fail("missing-or-ambiguous-child-effect");
            var childMacros = ReadMacros(children[0].Fields);
            // All child macros are retained. The pre-execution condition prevents
            // the entire child Add call, including its unsupported later macros.
            var gates = childMacros.Where(macro => macro.Kind == 3103).ToArray();
            if (gates.Length != 1) return Fail("missing-or-ambiguous-child-stack-condition");
            var gate = gates[0].Parameters;
            if (gate.Skip(3).Any(value => value != 0)) return Fail("unsupported-child-stack-controls");
            if (!TryMapStackCondition(gates[0], out var condition, out var conditionReason))
                return Fail(conditionReason!);
            return new(new(rootId, childId, 100, duration, next[4] == 1, condition!,
                childMacros, source.Sha256,
                $"Impact canonical C_Enchant {rootId}->{childId}; V15 8BEB29/8D2647/AFCA80/B4D30D/AF4D79 candidate control flow"), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return Fail("malformed-effect-number");
        }
    }

    internal static IReadOnlyList<CurrentEnchantMacro> ReadMacros(string[] fields)
    {
        if (fields.Length != 63) throw new FormatException("Expected the current 63-column effect layout.");
        var result = new List<CurrentEnchantMacro>();
        for (var index = 9; index < 37; index += 7)
        {
            var kind = checked((uint)Integer(Number(fields[index])));
            var values = Enumerable.Range(index + 1, 6).Select(i => Number(fields[i])).ToArray();
            if (kind == 0)
            {
                if (values.Any(value => value != 0)) throw new FormatException("Parameters without a macro.");
                continue;
            }
            result.Add(new(kind, Array.AsReadOnly(values)));
        }
        return result.AsReadOnly();
    }

    internal static decimal Number(string value) => value.Length == 0 ? 0 :
        decimal.Parse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture);

    internal static decimal Integer(decimal value) => value == decimal.Truncate(value) ? value :
        throw new FormatException("Expected an integral macro value.");

    private sealed record LookupResult(CurrentSkillSuppressedChildEffect? Definition, string? Reason);
    private static LookupResult Fail(string reason) => new(null, reason);
}
