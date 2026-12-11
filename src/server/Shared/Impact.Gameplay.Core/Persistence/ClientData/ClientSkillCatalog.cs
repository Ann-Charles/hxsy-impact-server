using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

/// <summary>Read-only .58 profession definitions; learned state is sent separately in S4480.</summary>
public sealed class ClientSkillCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly IReadOnlyDictionary<ushort, PlayerSkillDefinition> definitions;
    private readonly IReadOnlyList<PlayerSkillDefinition> levelCommonSpecialSkills;
    private readonly Lazy<IReadOnlyList<InitialPlayerAbility>> initialAirSkills;
    private readonly ClientDefinitionCache<ushort, PlayerSkillDefinition?> commonDefinitions = new();
    public IReadOnlyList<PlayerSkillDefinition> Definitions { get; }
    public IReadOnlyList<PlayerSkillClass> Classes { get; }
    public IReadOnlyList<SkillTargetingLoadIssue> TargetingIssues { get; }
    private readonly Lazy<ClientGatherSkillCatalog> gathering;
    private readonly Lazy<ClientAdventureRoadEffectCatalog> adventureRoad;
    public ClientGatherSkillCatalog Gathering => gathering.Value;
    public ClientEidolonComboCatalog EidolonCombos { get; }
    public AdventureRoadEffectProjection ProjectAdventureRoadSkills(CharacterInitialProfile profile)
        => adventureRoad.Value.Project(profile, new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));

    public ClientSkillCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        initialAirSkills = new(ReadInitialAirSkills);
        EidolonCombos = new(resources);
        gathering = new(() => new(resources));
        adventureRoad = new(() => new(resources));
        var names = Text(resources.GetAll("T_Spell_cn.ini"));
        var labels = Text(resources.GetAll("T_TextIndex_cn.ini"));
        var source = resources.GetSourceInfo("C_Spell.ini")
            ?? throw new InvalidDataException("The current skill source provenance is missing.");
        if (source.ColumnCount != 87)
            throw new InvalidDataException("Skill source layout differs from Impact .58.");
        var targetingIssues = new List<SkillTargetingLoadIssue>();
        var skills = new Dictionary<ushort, PlayerSkillDefinition>();
        var commonSpecial = new List<PlayerSkillDefinition>();
        foreach (var row in resources.GetAll("C_Spell.ini"))
        {
            if (row.Fields.Length != 87 || row.ClientId is null or 0 or > ushort.MaxValue)
                throw new InvalidDataException("Skill source identity or layout differs from Impact .58.");
            var f = row.Fields;
            var id = checked((ushort)row.ClientId.Value);
            var kind = checked((uint)Number(f[28]));
            var mask = checked((uint)Number(f[33]));
            // Level-gated common special skills (Kind 13, ClassMask 0, MainRequiredLevel > 0,
            // without flag0x2000000020 quest/hidden marker — e.g. 62047 Lv.2, 62032 Lv.27)
            // auto-activate once the character meets MainRequiredLevel.
            if (kind == 13 && mask == 0)
            {
                var flags = Number(f[30]);
                var reqLevel = checked((ushort)Number(f[69]));
                if (reqLevel > 0 && (flags & 0x2000000020UL) == 0)
                {
                    commonSpecial.Add(new(id, names.GetValueOrDefault(id, f[ClientSpellFieldEvidence.NameIndex]),
                        kind, flags, 0, reqLevel, checked((ushort)Number(f[70])),
                        checked((ushort)Number(f[71])), checked((ushort)Number(f[72])),
                        ReadTargeting(id, row, source, targetingIssues))
                    {
                        Source = new(row.ClientKey, row.SourceRow, source.Name, source.Version,
                            source.Sha256, source.ResourceHash, Array.AsReadOnly(f.ToArray()))
                    });
                }
                continue;
            }
            // Other skill families have different/invalid learning columns (e.g. literal '.').
            // Keep them in the resource database; this catalog covers profession panel kinds 2/18.
            if (kind is not (2 or 18) || (mask == 0 && id is not (62005 or 62006 or 62009 or 62029))) continue;
            var definition = new PlayerSkillDefinition(id, names.GetValueOrDefault(id, f[ClientSpellFieldEvidence.NameIndex]),
                kind, Number(f[30]), mask,
                checked((ushort)Number(f[69])), checked((ushort)Number(f[70])),
                checked((ushort)Number(f[71])), checked((ushort)Number(f[72])),
                ReadTargeting(id, row, source, targetingIssues))
            {
                Source = new(row.ClientKey, row.SourceRow, source.Name, source.Version,
                    source.Sha256, source.ResourceHash, Array.AsReadOnly(f.ToArray()))
            };
            if (!skills.TryAdd(id, definition)) throw new InvalidDataException("Ambiguous client skill ID.");
        }
        definitions = skills;
        levelCommonSpecialSkills = Array.AsReadOnly(commonSpecial.OrderBy(s => s.SkillId).ToArray());
        Definitions = Array.AsReadOnly(skills.Values.OrderBy(s => s.SkillId).ToArray());
        TargetingIssues = targetingIssues.AsReadOnly();
        var classes = new List<PlayerSkillClass>();
        foreach (var row in resources.GetAll("C_WeaponSkill.ini"))
        {
            if (row.Fields.Length != 45) throw new InvalidDataException("Weapon skill source layout differs.");
            var mask = checked((uint)Number(row.Fields[1]));
            if (mask == 0 || mask > 0x100000 || (mask & (mask - 1)) != 0 || classes.Any(c => c.ClassMask == mask))
                throw new InvalidDataException("Invalid or ambiguous profession mask.");
            // .58 0x1405596F0 -> 0x140559820 maps bit index to T_TextIndex labels.
            var bit = System.Numerics.BitOperations.TrailingZeroCount(mask);
            var textId = bit < 8 ? 1162u + (uint)bit : bit < 12 ? 1175u + (uint)(bit - 8) : 4267u + (uint)(bit - 12);
            if (!labels.TryGetValue(textId, out var name)) throw new InvalidDataException("Missing profession label.");
            classes.Add(new(mask, name, skills.Values.Where(s => s.ClassMask == mask)
                .OrderBy(s => s.Kind).ThenBy(s => s.MainRequiredLevel).ThenBy(s => s.SkillId).ToArray()));
        }
        Classes = classes.OrderBy(c => c.ClassMask).ToArray();
    }

    public PlayerSkillDefinition? GetByClientId(ushort id) => definitions.GetValueOrDefault(id)
        ?? commonDefinitions.Get(id, CommonDefinition);

    // Granted common Kind18 spells (including formation skills) are valid
    // definitions without being profession-panel or initial registrations.
    // AssessLearning still requires the actual positive registered value;
    // their complete target/effect/item-cost graph is qualified at execution.
    private PlayerSkillDefinition? CommonDefinition(ushort id)
    {
        var rows = resources.GetByClientId("C_Spell.ini", id);
        if (rows.Count == 0) return null;
        if (id == 0 || rows.Count != 1 || rows[0].ClientId != id || rows[0].Fields.Length != 87)
            throw new InvalidDataException($"common-skill-source/{id}");
        var row = rows[0]; var f = row.Fields;
        var kind = checked((uint)Number(f[28]));
        if (kind is not (2 or 13 or 18) && !(kind == 4 && EidolonCombos.ReferencesSkill(id)) || Number(f[33]) != 0) return null;
        var source = resources.GetSourceInfo("C_Spell.ini")!;
        var translated = resources.GetByClientId("T_Spell_cn.ini", id);
        return new(id, translated.Count == 1 ? translated[0].Fields[1] : f[ClientSpellFieldEvidence.NameIndex], kind,
            Number(f[30]), 0, checked((ushort)Number(f[69])), checked((ushort)Number(f[70])),
            checked((ushort)Number(f[71])), checked((ushort)Number(f[72])), ReadTargeting(id, row, source, []))
        { Source = new(row.ClientKey, row.SourceRow, source.Name, source.Version, source.Sha256, source.ResourceHash, Array.AsReadOnly(f.ToArray())) };
    }

    public PlayerSkillDefinition? GetQuestAbility(ushort id)
        => GetByClientId(id) is { ClassMask: 0, Kind: 2 or 13 or 18 } utility ? utility : null;

    // V15 SetWeaponType A0754D/A07588: formula parameter150 minimum level,
    // parameter535 cooldown minutes. Values always come from the current catalog.
    public (ushort MinimumLevel, long CooldownMilliseconds) WeaponClassPolicy()
    {
        if (resources.GetSourceInfo("C_Parameter.ini") is not { ColumnCount: 3 } source
            || source.Sha256 != "6013d971fe4310af761288dc54af56c84d255d7d0c310a35f9643f27a9d3d8d7")
            throw new InvalidDataException("Weapon class selection requires current parameters.");
        ulong Parameter(uint key)
        {
            var rows = resources.GetByClientId("C_Parameter.ini", key);
            return rows.Count == 1 && rows[0].Fields.Length == 3 ? Number(rows[0].Fields[1])
                : throw new InvalidDataException($"Missing class selection parameter client_id={key}.");
        }
        return (checked((ushort)Parameter(150)), checked((long)Parameter(535) * 60000));
    }

    public PlayerSkillLearningAssessment AssessLearning(ushort skillId, PlayerSkillLearningContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.RegisteredValues);
        if (GetByClientId(skillId) is not { } definition)
            return new(null, null, null, null, PlayerSkillLearningStatus.UnknownDefinition);
        // Combo availability belongs to the current Map partner, never an old
        // permanent registration or a client-provided learned rank.
        if (definition.Kind == 4)
            return new(definition, null, null, null, PlayerSkillLearningStatus.NotRegistered);
        if (!context.RegisteredValues.TryGetValue(skillId, out var value) || value == 0)
            return new(definition, null, null, null, PlayerSkillLearningStatus.NotRegistered);
        if (definition.ClassMask == 0)
            return AtLevel(PlayerSkillWeaponSeat.Common, definition.MainRequiredLevel);

        bool KnownWeapon(uint mask, bool allowEmpty) => allowEmpty && mask == 0
            || Classes.Any(profession => profession.ClassMask == mask);
        if (!KnownWeapon(context.MainWeaponMask, false)
            || context.SubWeaponMask is { } sub && !KnownWeapon(sub, true))
            return new(definition, value, null, null, PlayerSkillLearningStatus.InvalidWeaponMask);
        // Current SkillMainWnd compares one weapon profession mask per seat;
        // never treat a combined/unknown mask as an automatic match.
        if (definition.ClassMask == context.MainWeaponMask)
            return AtLevel(PlayerSkillWeaponSeat.Main, definition.MainRequiredLevel);
        if (context.SubWeaponMask is null)
            return new(definition, value, null, null, PlayerSkillLearningStatus.SubWeaponStateUnavailable);
        if (definition.ClassMask == context.SubWeaponMask)
            return AtLevel(PlayerSkillWeaponSeat.Sub, definition.SubRequiredLevel);
        return new(definition, value, null, null, PlayerSkillLearningStatus.OtherProfession);

        PlayerSkillLearningAssessment AtLevel(PlayerSkillWeaponSeat seat, ushort requiredLevel) =>
            new(definition, value, seat, requiredLevel, context.Level >= requiredLevel
                ? PlayerSkillLearningStatus.KnownConditionsMet : PlayerSkillLearningStatus.BelowRequiredLevel);
    }

    // Historical entry point retained for existing combat/audit consumers. Only the axe
    // and common values are capture-observed; GetInitialAbilities also includes candidates.
    public IReadOnlyList<InitialPlayerAbility> GetObservedInitialAbilities(CharacterInitialProfile profile) =>
        GetInitialAbilities(profile);

    // Ordinary main/sub-weapon auto-registration candidate, recovered from the
    // persisted profession/level on every entry. Ordinary base levels follow
    // the character; modifiers still belong to the formula consumer. This does not grant
    // hidden variants or the separate flag0x20 family.
    public IReadOnlyList<InitialPlayerAbility> GetLevelAbilities(CharacterInitialProfile profile,
        IEnumerable<ushort>? registeredSkillIds = null)
    {
        if (profile.Level is < 1 or > 100)
            throw new InvalidDataException("Normal skill base levels require a qualified character level 1..100.");
        var result = GetInitialAbilities(profile).Where(a => definitions.GetValueOrDefault(a.SkillId)?.ClassMask != profile.ClassMask).ToList();
        var registered = registeredSkillIds?.ToHashSet();
        // An administrative downgrade also updates previously learned ordinary
        // skills. AssessLearning still refuses those below their learning gate.
        foreach (var mask in new[] { profile.ClassMask, profile.SecondaryClassMask }.Where(m => m != 0))
        {
            var profession = Classes.Single(c => c.ClassMask == mask);
            result.AddRange(profession.Skills.Where(s => s.Kind == 2
                && (mask == profile.ClassMask ? s.MainRequiredLevel : s.SubRequiredLevel) > 0
                && ((mask == profile.ClassMask ? s.MainRequiredLevel : s.SubRequiredLevel) <= profile.Level
                    || registered?.Contains(s.SkillId) == true)
                && ((s.Flags & 0x2000000020UL) == 0 || IsWheelRelease(s)))
                .Select(s => new InitialPlayerAbility(s.SkillId, checked((byte)profile.Level))));
        }
        foreach (var skill in levelCommonSpecialSkills)
        {
            if (skill.MainRequiredLevel <= profile.Level)
                result.Add(new InitialPlayerAbility(skill.SkillId, 1));
        }
        return result.DistinctBy(s => s.SkillId).OrderBy(s => s.SkillId).ToArray();
    }

    // A zero entry is a withdrawal, never evidence of previous learning.
    // Growth/class/GM callers retain the positive history needed for a real
    // administrative downgrade without reviving withdrawn/locked skills.
    public IReadOnlyList<InitialPlayerAbility> GetLevelAbilities(CharacterInitialProfile profile,
        IReadOnlyDictionary<ushort, ushort> registeredValues)
        => GetLevelAbilities(profile, registeredValues.Where(pair => pair.Value != 0).Select(pair => pair.Key));

    public IReadOnlyList<InitialPlayerAbility> GetInitialAbilities(CharacterInitialProfile profile)
    {
        var result = InitialPlayerAbilities.LocalBaseline.ToList();
        if (profile.UtilityAbilities.Select(a => a.SkillId).Distinct().Count() != profile.UtilityAbilities.Count)
            throw new InvalidDataException("duplicate-persisted-utility-ability");
        foreach (var ability in profile.UtilityAbilities)
        {
            var utility = GetQuestAbility(ability.SkillId);
            if (ability.RawValue == 0 || utility is null || utility.MainRequiredLevel > profile.Level)
                throw new InvalidDataException($"persisted-utility-ability-unqualified/{ability.SkillId}");
            result.Add(ability);
        }
        result.AddRange(initialAirSkills.Value);
        // Own stream2477 confirms these common registrations with byte=1.
        // Their gameplay handlers remain separate from the learned-state initialization.
        foreach (var id in new ushort[] { 62009, 62029 })
        {
            if (!definitions.TryGetValue(id, out var skill) || skill.ClassMask != 0 || skill.Kind != 2)
                throw new InvalidDataException("Observed common skill definition is missing or differs.");
            result.Add(new(id, 1));
        }
        // V15 DoSkillLevelUp (0x9DA18A -> 0x5F4FE0) separates flag0x20 skills from
        // ordinary weapon registrations. Apply that candidate policy to current .58 definitions;
        // the current panel (0x140C94EB0) also omits flag0x2000000000 definitions.
        // Only level-one main-weapon definitions are granted here. RawValue=1 is observed
        // for the axe; other professions use it as a candidate, not official-capture evidence.
        // Field72 remains uninterpreted and must not gate registration.
        if (profile.Level >= 1)
        {
            var profession = Classes.SingleOrDefault(c => c.ClassMask == profile.ClassMask)
                ?? throw new InvalidDataException("Initial skills require a known current profession mask.");
            var initial = profession.Skills
                .Where(s => s.Kind == 2 && s.MainRequiredLevel == 1
                    && ((s.Flags & 0x2000000020UL) == 0 || IsWheelRelease(s)))
                .OrderBy(s => s.SkillId).ToArray();
            result.InsertRange(0, initial.Select(s => new InitialPlayerAbility(s.SkillId, 1)));
        }
        return result.DistinctBy(ability => ability.SkillId).ToArray();
    }

    // Level-one self glide/descent utilities are baseline skills. Resolve their
    // current effect families so old and new characters share the same registration.
    private IReadOnlyList<InitialPlayerAbility> ReadInitialAirSkills()
    {
        var candidates = resources.GetAll("C_Spell.ini")
            .Where(row => Number(row.Fields[28]) == 13 && Number(row.Fields[33]) == 0
                && Number(row.Fields[69]) <= 1)
            .Select(row => checked((ushort)row.ClientId!.Value)).ToArray();
        if (candidates.Length == 0) return [];
        var targeted = new ClientTargetedSkillCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var result = new List<InitialPlayerAbility>();
        foreach (var id in candidates)
        {
            if (targeted.Get(id, 1) is not { IsSelfMovementUtility: true } definition) continue;
            var programs = definition.EffectIds.Select(effect => effects.Programs.Get(effect).Program).ToArray();
            if (programs.Any(program => program is not { Gaps.Count: 0 })) continue;
            var commands = programs.SelectMany(program => program!.Once).ToArray();
            var active = commands.OfType<CandidateEffectActiveFloatCommand>().ToArray();
            var descent = commands.OfType<CandidateEffectFloatDownCommand>().ToArray();
            if (active is [{ Glide: true }] && descent.Length == 0 || active.Length == 0 && descent.Length == 1)
                result.Add(new(id, 1));
        }
        return result.AsReadOnly();
    }

    // Current starball selector35 rows (C_Spell raw32) are the six learned
    // base star-release wheel entries. They carry bit37/flag0x2000000020 and no
    // data-driven grant exists, while the expert 2304 swaps (53310->53318 etc.)
    // deliberately address them as already-learned bases. The client wheel needs
    // these registrations; selector36 advanced variants stay unregistered and are
    // reached only through the expert replacements. Category is raw32==35 plus
    // kind2, never a skill-ID list.
    private static bool IsWheelRelease(PlayerSkillDefinition skill)
        => skill.Kind == 2 && skill.Source is { } source
            && Number(source.RawFields[31]) == 35;

    private static ulong Number(string value) => value.Length == 0 ? 0 :
        ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);

    private static SkillTargetingDefinition? ReadTargeting(ushort id, ClientResourceRow row,
        ClientResourceSourceInfo source, List<SkillTargetingLoadIssue> issues)
    {
        var fields = row.Fields;
        var validMode = fields[ClientSpellFieldEvidence.TargetModeIndex].Length == 0
            || uint.TryParse(fields[ClientSpellFieldEvidence.TargetModeIndex], NumberStyles.None, CultureInfo.InvariantCulture, out _);
        var validMaximum = NativeFloat(fields[ClientSpellRootFieldEvidence.BaseMaxCastDistanceIndex], out var maximum) && maximum >= 0;
        // Current warning geometry uses a shape-dependent extent; target inclusion remains a separate policy.
        var validAreaShapeExtent = NativeFloat(fields[ClientSpellFieldEvidence.ShapeExtentIndex], out var shapeExtent);
        if (!validMode) issues.Add(new(id, row.ClientKey, row.SourceRow, 33, fields[ClientSpellFieldEvidence.TargetModeIndex],
            "Target mode is not a strict uint32; the targeting definition was omitted."));
        if (!validMaximum) issues.Add(new(id, row.ClientKey, row.SourceRow, 40, fields[ClientSpellRootFieldEvidence.BaseMaxCastDistanceIndex],
            "Base maximum range is not a finite nonnegative float; the targeting definition was omitted."));
        if (!validAreaShapeExtent) issues.Add(new(id, row.ClientKey, row.SourceRow, 41, fields[ClientSpellFieldEvidence.ShapeExtentIndex],
            "Area shape extent is not a finite float; the targeting definition was omitted."));
        if (!validMode || !validMaximum || !validAreaShapeExtent) return null;
        var rawMode = fields[ClientSpellFieldEvidence.TargetModeIndex].Length == 0 ? 0 : uint.Parse(fields[ClientSpellFieldEvidence.TargetModeIndex], CultureInfo.InvariantCulture);
        // Current parser 0x1411EDCF9/0x1411EDD07 rewrites source 7/8 to 4/5.
        var mode = rawMode switch { 7 => 4u, 8 => 5u, _ => rawMode };
        return new(rawMode, mode, maximum, fields[ClientSpellRootFieldEvidence.BaseMaxCastDistanceIndex].Length == 0, shapeExtent, fields[ClientSpellFieldEvidence.ShapeExtentIndex].Length == 0,
            row.ClientKey, row.SourceRow, source.Name, source.Version, source.Sha256, source.ResourceHash,
            Array.AsReadOnly(fields.ToArray()));
    }

    private static bool NativeFloat(string value, out float parsed)
    {
        parsed = 0;
        return value.Length == 0 || float.TryParse(value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsed) && float.IsFinite(parsed);
    }

    private static Dictionary<uint, string> Text(IReadOnlyList<ClientResourceRow> rows) => rows
        .Where(r => r.ClientId is not null && r.Fields.Length >= 2)
        .GroupBy(r => r.ClientId!.Value).ToDictionary(g => g.Key, g => g.First().Fields[1]);
}
