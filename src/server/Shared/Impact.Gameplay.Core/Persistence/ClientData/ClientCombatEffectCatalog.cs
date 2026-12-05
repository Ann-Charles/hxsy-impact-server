using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientCombatEffectCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ClientResourceSourceInfo source;
    private readonly ConcurrentDictionary<uint, CurrentCombatEffectLookup> definitions = new();

    public ClientCombatEffectCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        this.resources = resources;
        source = resources.GetSourceInfo("C_Enchant.ini")
            ?? throw new InvalidDataException("Current effect source is missing.");
        if (source.ColumnCount != 63) throw new InvalidDataException("Current effect layout differs from Impact .58.");
    }

    public CurrentCombatEffectLookup Get(uint effectId) => definitions.GetOrAdd(effectId, Load);

    private readonly ConcurrentDictionary<ushort, int> onceDamageBasis = new();
    public int ReadCandidateOnceDamageBasis(ushort level) => onceDamageBasis.GetOrAdd(level, key =>
    {
        var rows = resources.GetByClientId("C_SpellFormula.ini", key);
        if (key == 0 || resources.GetSourceInfo("C_SpellFormula.ini") is not { ColumnCount: 22 } formula
            || formula.Sha256 != ClientAccessoryStrengtheningCatalog.FormulaSourceSha256 || rows.Count != 1 || rows[0].Fields.Length != 22)
            throw new InvalidDataException($"effect-once-formula/{key}: missing-or-ambiguous-current-row");
        return int.Parse(rows[0].Fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture);
    });

    private readonly ConcurrentDictionary<ushort, IReadOnlyList<int>> levelAttributeBasis = new();
    public IReadOnlyList<int> ReadCandidateLevelAttributeBasis(ushort level) => levelAttributeBasis.GetOrAdd(level, key =>
    {
        // Current14125D250 confirms original11..16 -> DWORD+40..60.
        // Their six-axis use is the documented V152082 candidate, supported
        // by current #B11..16 descriptions; no current algorithm claim.
        var formulaSource = resources.GetSourceInfo("C_SpellFormula.ini");
        var rows = resources.GetByClientId("C_SpellFormula.ini", key);
        if (key == 0 || formulaSource is not { ColumnCount: 22 }
            || formulaSource.Sha256 != ClientAccessoryStrengtheningCatalog.FormulaSourceSha256
            || rows.Count != 1 || rows[0].Fields.Length != 22)
            throw new InvalidDataException($"effect-level-formula/{key}: missing-or-ambiguous-current-row");
        return Array.AsReadOnly(rows[0].Fields.Skip(10).Take(6).Select(value =>
            int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture)).ToArray());
    });

    private ClientParameterCatalog? attributeParameters;
    private readonly ConcurrentDictionary<ushort, int> periodicHealthBasis = new();
    public int ReadCandidatePeriodicHealthBasis(ushort level) => periodicHealthBasis.GetOrAdd(level, key =>
    {
        var formulaSource = resources.GetSourceInfo("C_SpellFormula.ini");
        var rows = resources.GetByClientId("C_SpellFormula.ini", key);
        // Current14125D250 original5 -> DWORD+16. V15 HPRatePlus mode0
        // consumes that same original5; current #B5 descriptions corroborate it.
        if (key == 0 || formulaSource is not { ColumnCount: 22 }
            || formulaSource.Sha256 != ClientAccessoryStrengtheningCatalog.FormulaSourceSha256
            || rows.Count != 1 || rows[0].Fields.Length != 22)
            throw new InvalidDataException($"effect-periodic-formula/{key}: missing-or-ambiguous-current-row");
        return int.Parse(rows[0].Fields[4], NumberStyles.Integer, CultureInfo.InvariantCulture);
    });

    private HashSet<ushort>? spellGroups;
    public bool HasCurrentSpell(ushort skill) => resources.GetByClientId("C_Spell.ini", skill) is { Count: 1 } rows
        && rows[0].Fields.Length == 87;
    private ClientTargetedSkillCatalog? triggeredSpells;
    private ClientGeneratedBiologySpellCatalog? generatedBiologySpells;
    internal bool IsGeneratedBiologySpell(ushort skill) => LazyInitializer.EnsureInitialized(ref generatedBiologySpells,
        () => new ClientGeneratedBiologySpellCatalog(resources)).IsGeneratedKind(skill);
    internal CurrentTargetedSkillDefinition ReadGeneratedBiologySpell(ushort skill, ushort level)
        => LazyInitializer.EnsureInitialized(ref generatedBiologySpells, () => new ClientGeneratedBiologySpellCatalog(resources))
            .GetDefinition(skill, level);
    internal SceneMonsterSkillAction ReadGeneratedBiologySpellAction(uint biology, ushort skill, ushort level)
        => LazyInitializer.EnsureInitialized(ref generatedBiologySpells, () => new ClientGeneratedBiologySpellCatalog(resources))
            .GetAction(biology, skill, level);
    private ClientResonanceStringCatalog? generatedResonance;
    public CandidateResonanceCastDefinition? ReadTriggeredResonanceSequence(ushort skill)
    {
        var rows = resources.GetByClientId("C_Spell.ini", skill);
        if (rows.Count != 1 || rows[0].Fields.Length != 87 || rows[0].Fields[28] != "6"
            || rows[0].Fields[33] != ClientResonanceStringCatalog.ClassMask.ToString(CultureInfo.InvariantCulture)
            || rows[0].Fields[31] != "10") return null;
        var definition = LazyInitializer.EnsureInitialized(ref generatedResonance, () => new ClientResonanceStringCatalog(resources)).Get(skill);
        return definition.TriggeredSequenceOnly ? definition
            : throw new InvalidDataException($"triggered-resonance-terminal-kind-unqualified/{skill}");
    }
    private readonly ConcurrentDictionary<(ushort Skill, ushort Level), CurrentTargetedSkillDefinition> triggeredEffectSpells = new();
    public CurrentTargetedSkillDefinition ReadTriggeredEffectOnlySpell(ushort skill, ushort level)
        => triggeredEffectSpells.GetOrAdd((skill, level), key =>
        {
            var catalog = LazyInitializer.EnsureInitialized(ref triggeredSpells, () => new ClientTargetedSkillCatalog(resources));
            // Only the typed1999 factory may opt into a separately qualified
            // caster root. Ordinary linked and biology routes retain their gate.
            var spell = catalog.GetTriggered(key.Skill, key.Level, out var reason, additionalSelfRootOwner: true);
            if (spell is null) throw new InvalidDataException($"triggered-spell/{key.Skill}/level{key.Level}: {reason}");
            var centeredDamage = spell.TargetMode == 0 && spell.AreaShapeMode == 0 && spell.AreaShapeExtent > 0
                && spell.Damage.Attribute is >= 0 and <= 6
                && (spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0);
            var groundField = spell.TargetMode == 4 && spell.AreaShapeMode == 14 && spell.Damage.Attribute is >= 0 and <= 6;
            if (spell.TargetMode is not (1 or 4) && !centeredDamage || spell.AreaShapeMode != 0 && !groundField || spell.Damage.Attribute is < 0 or > 7
                // A zero rate does not read the retained selector. Current
                // effect-only internal rows retain nonzero dormant values;
                // do not reinterpret them as an extra damage coefficient.
                || spell.Damage.AttrPlusRate != 0
                || spell.Damage.Attribute == 7 && (spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0)
                || spell.EffectIds.Any(id => Get(id).Definition is null))
                throw new InvalidDataException($"triggered-spell/{key.Skill}: effect-only-self-or-target-branch-unqualified");
            if (groundField)
                return spell with { GroundField = catalog.ResolveGroundField(spell, out var fieldReason)
                    ?? throw new InvalidDataException($"triggered-spell/{key.Skill}: {fieldReason}") };
            if (spell.EffectIds.Count == 0 && spell.Damage.AttackOffset == 0 && spell.Damage.Damage == 0)
            {
                // Current selector10/mask16384 uses paired charge markers,
                // not original63 spell roots. V15 SetLeadUniSkillBuff A9BA20.
                var f = spell.RawFields;
                int Number(int index) => f[index].Length == 0 ? 0 : int.Parse(f[index], CultureInfo.InvariantCulture);
                var first = checked((uint)Number(79)); var second = checked((uint)Number(81));
                var firstTime = Number(80); var secondTime = Number(82);
                var a = Get(first).Definition; var b = Get(second).Definition;
                if (Number(31) != 10 || spell.WeaponMask != 16384 || spell.TargetMode != 1
                    || first == 0 || second == 0 || first == second || firstTime < 0 || secondTime < 0
                    || (firstTime > 0) == (secondTime > 0) || a is not { Kind: 1, MaximumStack: 3, Macros.Count: 0 }
                    || b is not { Kind: 1, MaximumStack: 3, Macros.Count: 0 })
                    throw new InvalidDataException($"triggered-spell/{key.Skill}: paired-charge-current-input-unqualified");
                return spell with { PairedChargeEffects = new(first, firstTime, second, secondTime, a.MaximumStack) };
            }
            return spell;
        });
    public bool HasCurrentSpellGroup(ushort group) => LazyInitializer.EnsureInitialized(ref spellGroups, () =>
        resources.GetAll("C_Spell.ini").Where(r => r.Fields.Length == 87)
            .Select(r => r.Fields[74].Length == 0 ? (ushort)0
                : unchecked((ushort)int.Parse(r.Fields[74], CultureInfo.InvariantCulture))).ToHashSet()).Contains(group);
    private readonly ConcurrentDictionary<ushort, ushort?> spellGroupSelectors = new();
    // Server candidate for mixed2217 selector vectors: an existing group has
    // priority; otherwise a unique current skill can identify its original75
    // group. Raw source parameters remain untouched and missing/ambiguous
    // skills still fail instead of being replaced by a sampled neighbour.
    public ushort? ResolveCurrentSpellGroupSelector(ushort selector) => spellGroupSelectors.GetOrAdd(selector, key =>
    {
        if (key != 0 && HasCurrentSpellGroup(key)) return key;
        var rows = resources.GetByClientId("C_Spell.ini", key);
        return key != 0 && rows is { Count: 1 } && rows[0].Fields.Length == 87
            && ushort.TryParse(rows[0].Fields[74], NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            && group != 0 && HasCurrentSpellGroup(group) ? group : null;
    });
    public int AttributeDamageRateLimit => checked((int)LazyInitializer.EnsureInitialized(ref attributeParameters,
        () => new ClientParameterCatalog(resources)).GetNumericValue(439));
    public int AttributeAgainstTargetRateLimit => checked((int)LazyInitializer.EnsureInitialized(ref attributeParameters,
        () => new ClientParameterCatalog(resources)).GetNumericValue(440));

    private ClientSceneCatalog? summonBiology;
    private ClientOwnedSummonCatalog? ownedSummonBiology;
    private ClientSummonSelectionCatalog? summonSelections;
    public IReadOnlyList<uint> ReadOwnedSummonChoices(uint group)
        => LazyInitializer.EnsureInitialized(ref summonSelections, () => new ClientSummonSelectionCatalog(resources)).Choices(group);
    public int ReadOwnedSummonSelectionRequirement(CurrentCombatEffectDefinition definition, uint group)
        => LazyInitializer.EnsureInitialized(ref summonSelections, () => new ClientSummonSelectionCatalog(resources))
            .RequiredSelectionCount(definition, group);
    private ClientMonsterSkillCatalog? ownedSummonSkills;
    public SceneMonsterSkillAction? ReadOwnedSummonAction(SceneBiologyDefinition biology, ushort skill, ushort level)
        => LazyInitializer.EnsureInitialized(ref ownedSummonSkills, () => new ClientMonsterSkillCatalog(resources)).GetOwnedAction(biology, skill, level);
    public SceneBiologyDefinition ReadOwnedSummonBiology(uint group, ushort level, ushort replacement = 0)
        => LazyInitializer.EnsureInitialized(ref ownedSummonBiology, () => new ClientOwnedSummonCatalog(resources)).Resolve(group, level, replacement);
    private ClientPresentationBrowseCatalog? presentation;
    public bool HasActorPresentation(int id) => LazyInitializer.EnsureInitialized(ref presentation,
        () => new ClientPresentationBrowseCatalog(resources)).GetActorEffect(id) is not null;
    public bool HasDynamicPresentation(int id) => LazyInitializer.EnsureInitialized(ref presentation,
        () => new ClientPresentationBrowseCatalog(resources)).GetDynamicEffect(id) is not null;
    public SceneBiologyDefinition ReadSummonBiology(uint id)
    {
        var catalog = LazyInitializer.EnsureInitialized(ref summonBiology, () => new ClientSceneCatalog(resources));
        var definition = catalog.GetBiologyDefinition(id);
        if (id is < 10001 or > ushort.MaxValue || definition.TemplateMaxHp is null or 0
            || definition.TemplateLevel is null or 0 || LocalSceneAppearance.PictureId(definition) is null
            || SceneBiologyDeathCleanupProfile.Create(definition, allowToolTargets: true) is null)
            throw new InvalidDataException($"C_Biology.ini/{id}: summon birth/model/health/death inputs unqualified");
        return definition;
    }

    internal SceneMonsterSkillProfile ReadFixedEmitterProfile(SceneBiologyDefinition biology, int lifetime,
        SceneMonsterSkillEffectSource effects)
    {
        if (lifetime <= 0 || lifetime > short.MaxValue || LocalSceneInteraction.FromDefinition(biology).Type != 4
            || biology.TemplateCategory is null || biology.TemplateLevel is null or 0 || biology.TemplateMaxHp is null or 0
            || biology.RawFields.Count != 71 || biology.TemplateAiClientId is not { } aiId
            || biology.MotionModel is not { StaticModelLinkConfirmed: true } || biology.ModelActions is null
            || SceneBiologyPlayerCombatProfile.GetBodyRadius(biology) is not { } body || body <= 0)
            throw new InvalidDataException("fixed-emitter-template-level-model-body-or-lifetime-unqualified");
        var lookup = new ClientAiMovementCatalog(resources).GetFixedEmitter(aiId);
        if (lookup.IssueKind is not null || lookup.Definition is not { RawFields.Count: 48, Runtime: not null } ai)
            throw new InvalidDataException("fixed-emitter-current-ai-unqualified: " + lookup.Detail);
        var phases = Enumerable.Range(0, 3).Select(index => ClientAiRuntimeFieldEvidence.ReadPhase(ai.RawFields, index)).ToArray();
        if (phases.Any(phase => phase.BattleSkillId != 0 || phase.TimedSkills.Count != 0
            || phase.StageEffectId != 0 || phase.StageDialogueId != 0 || phase.BattleDialogueId != 0 || phase.TimedDialogueId != 0)
            || Enumerable.Range(0, 3).Any(index => ClientAiFieldEvidence.ReadWhiffSkillReference(ai.RawFields, index) != 0))
            throw new InvalidDataException("fixed-emitter-ai-action-or-stage-reference-unqualified");
        var roots = new List<uint>();
        foreach (var value in biology.RawFields.Skip(29).Take(3))
        {
            if (value.Length == 0 || value == "0") continue;
            if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
                throw new InvalidDataException("fixed-emitter-current-birth-reference-unqualified");
            roots.Add(id);
        }
        if (roots.Count == 0) throw new InvalidDataException("fixed-emitter-current-birth-empty");
        return new(biology.ClientId, aiId, phases, new Dictionary<ushort, SceneMonsterSkillAction>(), null, body, [])
        { Effects = effects, CandidateBirthEffects = roots.Distinct().ToArray(), BirthEffectEmitterOnly = true,
            KnownSkillIds = new HashSet<ushort>() };
    }

    public string? ReadScreenText(uint id)
    {
        var rows = resources.GetByClientId("T_TextIndex_cn.ini", id); var column = 1;
        if (rows.Count != 1) { rows = resources.GetByClientId("C_TextIndex.ini", id); column = 2; }
        return rows.Count == 1 && rows[0].Fields.Length == column + 1
            && rows[0].Fields[column] is { Length: > 0 and <= 1024 } text && !text.Contains('\0') && !text.Contains('%') ? text : null;
    }

    // One canonical read for module coverage tools; do not issue a query for
    // every row or maintain a parallel definition file.
    public IReadOnlyList<CurrentCombatEffectLookup> ReadAll()
    {
        var rows = resources.GetAll("C_Enchant.ini");
        var counts = rows.Where(r => r.ClientId.HasValue).GroupBy(r => r.ClientId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        return Array.AsReadOnly(rows.Select(row => row.ClientId is not { } id || id is 0 or > int.MaxValue
            || counts[id] != 1 || row.Fields.Length != 63
            ? new CurrentCombatEffectLookup(null, "missing-or-ambiguous-current-effect")
            : Parse(id, row)).ToArray());
    }

    private CurrentCombatEffectLookup Load(uint id)
    {
        if (id == 0 || id > int.MaxValue) return new(null, "invalid-effect-identity");
        var rows = resources.GetByClientId("C_Enchant.ini", id);
        if (rows.Count == 0)
        {
            // Current1411D81E0 loads both enchant tables through14121CFB0.
            // Preserve actual provenance when the ordinary table has no key.
            var mall = resources.GetSourceInfo("C_ItemMallEnchant.ini");
            var mallRows = resources.GetByClientId("C_ItemMallEnchant.ini", id);
            if (mallRows.Count == 1 && mallRows[0].Fields.Length == 63 && mall is
                {
                    ColumnCount: 63,
                    Sha256: "45400339fa3962759bf14ec7b3aeaff865b22a5394d7684f56b930fc80bcc381"
                })
                return Parse(id, mallRows[0], mall);
        }
        if (rows.Count != 1 || rows[0].Fields.Length != 63)
            return new(null, "missing-or-ambiguous-current-effect");
        return Parse(id, rows[0]);
    }

    private CurrentCombatEffectLookup Parse(uint id, ClientResourceRow row, ClientResourceSourceInfo? alternateSource = null)
    {
        var f = row.Fields;
        try
        {
            var macros = new List<CurrentCombatEffectMacro>();
            for (var slot = 0; slot < 4; slot++)
            {
                var start = 9 + slot * 7;
                var kind = Unsigned(f[start]);
                // Some commands contain resource keys (E..., s...), not
                // numbers. Keep the whole definition and original values;
                // numeric command consumers must explicitly reject this case.
                if (kind == 0) continue;
                var raw = Enumerable.Range(start + 1, 6).Select(i => f[i]).ToArray();
                var parameters = new decimal[6];
                var numeric = true;
                for (var p = 0; p < raw.Length; p++)
                    if (raw[p].Length != 0 && !decimal.TryParse(raw[p], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out parameters[p])) numeric = false;
                macros.Add(new(slot + 1, kind, Array.AsReadOnly(raw),
                    numeric ? new(kind, Array.AsReadOnly(parameters)) : null));
            }
            // Current reader14121AFC0 moves the 1-based original42 slots to
            // the event map. Preserve slots rather than indexing a compacted list.
            var eventSlots = f[41].Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => checked((int)Unsigned(s))).ToArray();
            if (eventSlots.Any(slot => slot is < 1 or > 4 || macros.All(m => m.SourceSlot != slot))
                || eventSlots.Distinct().Count() != eventSlots.Length)
                throw new FormatException("Invalid event macro slots.");
            return new(new(id, row.ClientKey, row.SourceRow, Unsigned(f[7]), Unsigned(f[8]),
                Unsigned(f[37]), Unsigned(f[38]), unchecked((byte)Unsigned(f[39])),
                unchecked((ushort)Unsigned(f[40])), macros.AsReadOnly(), Array.AsReadOnly(eventSlots),
                Unsigned(f[42]), unchecked((byte)Unsigned(f[43])), (alternateSource ?? source).Sha256, (alternateSource ?? source).ResourceHash,
                Array.AsReadOnly(f.ToArray())), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return new(null, "invalid-current-effect-input: " + error.Message);
        }
    }

    private static uint Unsigned(string value)
    {
        if (value.Length == 0) return 0;
        if (uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        return unchecked((uint)int.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
    }

}
