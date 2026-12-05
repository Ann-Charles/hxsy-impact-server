using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientTargetedSkillCatalog
{
    private readonly ClientCombatEffectProgramCatalog targetCommands;
    public CurrentSpellGroundField? ResolveGroundField(CurrentTargetedSkillDefinition definition, out string? reason)
    {
        var effect = ResolveGroundFieldEffect(definition, out reason);
        if (effect is null) return null;
        // Existing shape14 local policy, shared by linked and1999 producers.
        // Original48/49 retain their raw, unconfirmed field names.
        if (!int.TryParse(definition.RawFields[47], out var period) || period is <= 0 or > short.MaxValue
            || !int.TryParse(definition.RawFields[48], out var lifetime) || lifetime < period || lifetime > short.MaxValue
            || !float.IsFinite(definition.AreaShapeExtent) || definition.AreaShapeExtent <= 0)
        { reason = "linked-field-period-lifetime-or-radius-unqualified"; return null; }
        return new(effect, TimeSpan.FromMilliseconds(period * 100L), TimeSpan.FromMilliseconds(lifetime * 100L));
    }

    public string? ResolveGroundFieldEffect(CurrentTargetedSkillDefinition definition, out string? reason)
    {
        reason = null;
        var parts = definition.RawFields[46].Split('$');
        if (definition.AreaShapeMode != 14 || parts.Length is < 1 or > 2
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id <= 0
            || parts.Length == 2 && (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var scale) || scale <= 0))
        { reason = "linked-field-visual-original47-unqualified"; return null; }
        var effect = fieldPresentations.Value.GetActorEffect(id);
        if (effect is null)
        { reason = $"linked-field-visual-resource-unavailable: original47={id}"; return null; }
        // Preserve the compound source in RawFields. The current world-effect
        // outlet names the resource; its native scaling control remains separate.
        return effect.Key;
    }
    private readonly ClientResourceCatalog resources;
    private readonly ClientEidolonComboCatalog eidolonCombos;
    private readonly ClientDefinitionCache<ushort, ClientResourceRow?> spellRows = new();
    private readonly ClientDefinitionCache<ushort, int?> onceDamage = new();
    private readonly ClientResourceSourceInfo spellSource;
    private readonly ClientResourceSourceInfo formulaSource;
    private readonly Lazy<ClientPresentationBrowseCatalog> fieldPresentations;

    public ClientTargetedSkillCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        eidolonCombos = new(resources);
        targetCommands = new(new(resources), new(resources));
        fieldPresentations = new(() => new ClientPresentationBrowseCatalog(resources));
        spellSource = resources.GetSourceInfo("C_Spell.ini")
            ?? throw new InvalidDataException("Current Spell provenance is missing.");
        formulaSource = resources.GetSourceInfo("C_SpellFormula.ini")
            ?? throw new InvalidDataException("Current SpellFormula provenance is missing.");
        if (spellSource.ColumnCount != 87 || formulaSource.ColumnCount != 22)
            throw new InvalidDataException("Current targeted skill source layouts differ from Impact .58.");
    }

    private ClientResourceRow? ReadSpell(ushort id) => spellRows.Get(id, key =>
    {
        var rows = resources.GetByClientId("C_Spell.ini", key);
        if (rows.Count == 0) return null;
        if (key == 0 || rows.Count != 1 || rows[0].ClientId != key || rows[0].Fields.Length != 87)
            throw new InvalidDataException($"spell/{key}: current-identity-or-layout-ambiguous");
        return rows[0];
    });

    private int? ReadFormula(ushort id) => onceDamage.Get(id, key =>
    {
        var rows = resources.GetByClientId("C_SpellFormula.ini", key);
        if (rows.Count == 0) return null;
        if (key == 0 || rows.Count != 1 || rows[0].ClientId != key || rows[0].Fields.Length != 22)
            throw new InvalidDataException($"spell-formula/{key}: current-identity-or-layout-ambiguous");
        return checked((int)Number(rows[0].Fields[1]));
    });

    // This maps data; it grants neither learning, weapon, cooldown nor target eligibility.
    // The caller supplies a qualified FormulaKey, never a request value.
    public CurrentTargetedSkillDefinition? Get(ushort skillId, ushort formulaKey)
        => Get(skillId, formulaKey, out _);

    // Internal linked spells do not require a player model action or learning
    // entry. The caller must prove the current parent's explicit link first.
    public CurrentTargetedSkillDefinition? GetTriggered(ushort skillId, ushort formulaKey, out string? reason,
        bool additionalSelfRootOwner = false)
    {
        reason = "linked-skill-definition-or-formula-unavailable";
        try
        {
            if (ReadSpell(skillId) is not { } row) { reason = "linked-skill-current-definition-unavailable"; return null; }
            if (ReadFormula(formulaKey) is not { } basis) { reason = "linked-skill-current-formula-unavailable"; return null; }
            if (Number(row.Fields[28]) is not (0 or 2 or 18))
            { reason = $"linked-skill-kind{row.Fields[28]}-unqualified"; return null; }
            var definition = Map(row, skillId, formulaKey, basis, out reason, triggered: true);
            // A linked/triggered route has no qualified secondary-root phase of
            // its own yet, so accepting the definition would execute it while
            // silently omitting original66..68. Keep the old explicit refusal.
            if (!additionalSelfRootOwner && definition is not null && definition.AdditionalRootEffects is not null)
            {
                reason = $"spell/{skillId}: original66..68-additional-effect-stage-unqualified: "
                    + "linked-triggered-route-has-no-secondary-root-phase";
                return null;
            }
            return definition;
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { reason = "linked-skill-input-invalid: " + error.Message; return null; }
    }

    // Use the captured server registration, not character level or request rank.
    // The client fallback for an absent registration is a display preview only.
    public CurrentTargetedSkillDefinition? GetRegistered(ushort skillId,
        PlayerSkillLearningAssessment registration, CurrentPlayerSkillFormulaModifiers? modifiers,
        out string? reason)
    {
        if (registration.Definition is not { Source: { } source } learned
            || learned.SkillId != skillId || source.SourceTable != spellSource.Name
            || source.SourceSha256 != spellSource.Sha256 || source.RawFields.Count != 87)
        { reason = "current-skill-registration-source-mismatch"; return null; }
        if (!CurrentPlayerSkillFormula.TrySelect(registration, modifiers, out var selection, out reason)) return null;
        var definition = learned is { Kind: 4, EidolonCombo: { } combo }
            ? GetEidolonCombo(combo, selection!.FormulaKey, out reason) : Get(skillId, selection!.FormulaKey, out reason);
        if (definition is null) return null;
        if (definition.Kind != learned.Kind)
        { reason = "current-skill-registration-kind-mismatch"; return null; }
        return definition with { RegisteredFormulaSelection = selection };
    }

    private CurrentTargetedSkillDefinition? GetEidolonCombo(EidolonComboBinding binding, ushort formulaKey, out string? reason)
    {
        reason = "eidolon-combo-current-definition-or-formula-unavailable";
        var actual = eidolonCombos.GetBase(binding.PartnerClientId, binding.WeaponClassMask, out reason);
        if (actual != binding) { reason ??= "eidolon-combo-binding-mismatch"; return null; }
        reason = "eidolon-combo-current-definition-or-formula-unavailable";
        if (ReadSpell(binding.SkillId) is not { } row || Number(row.Fields[28]) != 4
            || ReadFormula(formulaKey) is not { } basis) return null;
        var definition = Map(row, binding.SkillId, formulaKey, basis, out reason);
        return definition is null ? null : definition with { EidolonCombo = binding };
    }

    public CurrentTargetedSkillDefinition? Get(ushort skillId, ushort formulaKey, out string? reason)
    {
        reason = null;
        try
        {
            if (ReadSpell(skillId) is not { } row)
            { reason = "missing-profession-skill-definition"; return null; }
            var utility = Number(row.Fields[28]) == 13 && Number(row.Fields[33]) == 0;
            var grantedCommon = Number(row.Fields[28]) is 2 or 18 && Number(row.Fields[33]) == 0;
            var commonKind18 = Number(row.Fields[28]) == 18 && Number(row.Fields[33]) == 0;
            if (!utility && !grantedCommon && (Number(row.Fields[28]) is not (2 or 18) || Number(row.Fields[33]) == 0))
            { reason = "missing-profession-or-utility-skill-definition"; return null; }
            if (ReadFormula(formulaKey) is not { } formula) { reason = "missing-authoritative-formula-key"; return null; }
            var definition = Map(row, skillId, formulaKey, formula, out reason);
            if (commonKind18 && definition is not null && (definition.DefinitionFlags & (1UL << 16)) != 0
                && !CandidateEffectSkillOrigin.IsGrantedCommonFormation(definition))
            { reason = "common-formation-source-lifecycle-unqualified"; return null; }
            if (utility && definition is not { IsSelfMovementUtility: true })
            { reason = "utility-self-movement-definition-unqualified"; return null; }
            return definition;
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { reason = "invalid-current-targeted-skill-input: " + error.Message; return null; }
    }

    private CurrentTargetedSkillDefinition? Map(ClientResourceRow row, ushort skillId,
        ushort formulaKey, int formula, out string? reason, bool biology = false, bool triggered = false)
    {
        reason = null;
        var f = row.Fields;
        // Original66 is a separately parsed vector<int> at+568 with its own
        // probability byte (original67) and duration dword (original68). Its
        // recipient and native execution stage are not yet qualified for the
        // whole column, so only the explicit single-value shape is mapped. Any
        // other non-empty shape stays an explicit refusal before cast/resource
        // debit; a silent drop would execute a definition without its secondary
        // root (the previous blanket refusal guarded the same partial-execution
        // risk). The mapped value is data only, never cast eligibility.
        var additionalRoot = MapAdditionalRootEffect(f[65], f[66], f[67], out var additionalReason);
        if (additionalReason is not null)
        { reason = $"spell/{row.ClientKey}: {additionalReason}"; return null; }
        var mode = Number(f[ClientSpellFieldEvidence.TargetModeIndex]) switch { 7 => 4u, 8 => 5u, var value => value };
        if (mode > 4 && !(mode == 5 && (biology || triggered && Number(f[ClientSpellFieldEvidence.ShapeModeIndex]) == 14)))
        { reason = "target-mode-needs-separate-cast-handler"; return null; }
        // Parser1411EC750: col4 -> DWORD+36 (0 becomes FFFFFFFF), col34 -> DWORD+384,
        // col38 -> DWORD+400, col39 -> DWORD+404, col40/41 -> float+408/+412.
        var actionRaw = f[ClientSpellRootFieldEvidence.SkillActionIndex];
        // Empty/-1 both describe an absent release action. Keep the normal
        // actionless self/command qualification below; a held master can still
        // have a distinct, positively qualified preparation action (col3).
        var animation = actionRaw is "" or "-1" ? 0 : Number(actionRaw);
        var attribute = SignedWord(f[ClientSpellFieldEvidence.ElementIndex]);
        // Current 1407B0240 proves col56*attackInput and col59*Formula.record+4;
        // 14125D250 proves Formula original col2 -> record+4.
        // Remaining words retain their current layout and explicitly V15 candidate names.
        var damage = new CandidatePlayerSkillDamageInputs(SignedWord(f[ClientSpellRootFieldEvidence.AttackCoefficientIndex]),
            unchecked((ushort)SignedWord(f[ClientSpellRootFieldEvidence.FormulaCoefficientIndex])), formula, SignedWord(f[59]), attribute,
            SignedWord(f[56]), SignedWord(f[57]), unchecked((ushort)SignedWord(f[60])), unchecked((ushort)SignedWord(f[61])))
            { SkillAspect = checked((byte)Number(f[86])), SkillWeaponMask = checked((uint)Number(f[33])) };
        var effects = f[ClientSpellRootFieldEvidence.RootEffectIdsIndex].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        var result = new CurrentTargetedSkillDefinition(skillId, checked((uint)Number(f[33])), checked((uint)animation),
            unchecked((ushort)SignedWord(f[74])), unchecked((int)Number(f[ClientSpellRootFieldEvidence.BaseCooldownIndex])), // original75 spell_group_key_raw
            checked((uint)Number(f[ClientSpellFieldEvidence.ShapeModeIndex])), NativeFloat(f[ClientSpellRootFieldEvidence.BaseMaxCastDistanceIndex]), NativeFloat(f[ClientSpellFieldEvidence.ShapeExtentIndex]),
            effects.FirstOrDefault(), formulaKey, damage,
            spellSource.Sha256, formulaSource.Sha256, Array.AsReadOnly(f.ToArray()))
        {
            // Current own-player 51501/51502 S8941 have Field56=0 and the
            // first notification Field57=1. The timing catalog supplies each
            // Motion key's explicit reaction selector and subsequent tail0.
            Presentation = new(0, 0, 1),
            Kind = Number(f[28]),
            CombatEffectCategory = Number(f[ClientSpellFieldEvidence.CombatEffectCategoryIndex]),
            ClientDependencySkillId = Number(f[ClientSpellFieldEvidence.ClientDependencySkillIndex]),
            DefinitionFlags = f[30].Length == 0 ? 0 : ulong.Parse(f[30], NumberStyles.None, CultureInfo.InvariantCulture),
            TargetMode = mode,
            EffectIds = Array.AsReadOnly(effects),
            RootEffects = new(unchecked((byte)Number(f[63])), Number(f[64]),
                $"Impact .58 C_Spell original64 BYTE+560/original65 DWORD+564; sha256={spellSource.Sha256}"),
            AdditionalRootEffects = additionalRoot,
            NativePresentationFields = new(f[ClientSpellFieldEvidence.ExecutionImpactVisualIndex],
                f[ClientSpellFieldEvidence.ExecutionImpactDelayIndex], f[ClientSpellFieldEvidence.ExecutionImpactSecondaryVisualIndex],
                f[ClientSpellFieldEvidence.TargetHitVisualIndex], f[ClientSpellFieldEvidence.TargetHitSecondaryVisualIndex],
                f[ClientSpellFieldEvidence.TargetHitSoundIndex], f[ClientSpellFieldEvidence.CastPreparationColorIdsIndex],
                f[ClientSpellFieldEvidence.ExecutionSourceSecondaryVisualIndex],
                f[ClientSpellFieldEvidence.TargetHitActionIndex], f[ClientSpellFieldEvidence.SkillCutsceneKeyIndex],
                f[ClientSpellFieldEvidence.IconResourceNamesIndex]),
            // 51501's own-player capture explicitly has selector0 even where
            // its Motion key differs. Other actions use the mapped current
            // per-key selector as a candidate, as already exercised by 51502.
            ReactionFromMotion = skillId != 51501,
            PresentationProvenance = skillId is 51501 or 51502
                ? "Impact .58 own-player result capture; Motion per-cut selector for 51502"
                : "Impact .58 Motion original9 -> current S8941 reaction-selector candidate; Field56=0/first Field57=1 candidate"
        };
        if (!triggered && animation == 0 && CandidateSkillTargetCommands.TrySelect(result, targetCommands.Get, out _))
            result = result with { IsActionlessTargetCommand = true };
        if (!triggered && (animation == 0 && !result.IsActionlessSelfEffect && !result.IsActionlessTargetCommand || animation > short.MaxValue))
        { reason = "invalid-current-skill-action"; return null; }
        return result;
    }

    // Original AI spell IDs bypass profession/weapon admission. Formula level
    // is supplied by the server's biology profile, never by a cast request.
    public CurrentTargetedSkillDefinition? GetForBiology(ushort skillId, ushort formulaKey, out string? reason)
    {
        reason = null;
        try
        {
            if (ReadSpell(skillId) is not { } row) { reason = "missing-biology-spell-definition"; return null; }
            if (ReadFormula(formulaKey) is not { } formula) { reason = "missing-biology-formula-key"; return null; }
            var definition = Map(row, skillId, formulaKey, formula, out reason, biology: true);
            // Biology/AI routes have no qualified caster self-root phase for the
            // secondary root; refuse instead of executing it partially.
            if (definition is not null && definition.AdditionalRootEffects is not null)
            {
                reason = $"spell/{skillId}: original66..68-additional-effect-stage-unqualified: "
                    + "biology-route-has-no-secondary-root-phase";
                return null;
            }
            return definition;
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { reason = "invalid-current-biology-spell-input: " + error.Message; return null; }
    }

    // Current original66..68 shape qualification. An empty or all-zero vector
    // means the spell has no secondary root and maps to null without a reason.
    // Any other vector must be exactly one positive effect id (current C_Enchant
    // client keys exceed the 16-bit range, e.g. 122649, so the native id width
    // is 32-bit) with probability exactly 100 and duration 0..32767 tenths;
    // everything else (multiple ids, non-numeric text, negative/out-of-range
    // values, a probability below 100) keeps an explicit diagnostic because its
    // native stage/recipient or roll owner is not qualified. A low probability
    // is never clamped to certain acceptance.
    public static CurrentSpellAdditionalRootEffect? MapAdditionalRootEffect(
        string raw66, string raw67, string raw68, out string? reason)
    {
        reason = null;
        var ids = raw66.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length == 0 || ids.All(IsZeroDword)) return null;
        var raw = $"raw66={raw66}, raw67={raw67}, raw68={raw68}";
        if (ids.Length != 1
            || !uint.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var effectId)
            || effectId == 0)
        {
            reason = "original66..68-additional-effect-stage-unqualified: " + raw
                + "; requires-exactly-one-positive-effect-id";
            return null;
        }
        if (!ushort.TryParse(raw67, NumberStyles.None, CultureInfo.InvariantCulture, out var probability)
            || probability != 100)
        {
            reason = "original66..68-additional-effect-stage-unqualified: " + raw
                + "; requires-probability-100";
            return null;
        }
        if (!int.TryParse(raw68, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var duration)
            || duration is < 0 or > 32767)
        {
            reason = "original66..68-additional-effect-stage-unqualified: " + raw
                + "; requires-duration-0..32767-tenths";
            return null;
        }
        return new(effectId, probability, duration,
            "Impact .58 C_Spell original66 vector<int>+568 / original67 BYTE+592 / "
            + "original68 DWORD+596; single-effect/probability-100/duration-in-range shape; "
            + "caster recipient and cast phase remain local candidates; "
            + $"sha256={ClientSpellRootFieldEvidence.SourceSha256}");
    }

    private static bool IsZeroDword(string text)
        => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value == 0;

    private static uint Number(string text)
    {
        if (text.Length == 0) return 0;
        if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return value;
        return unchecked((uint)int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
    }

    private static short SignedWord(string text)
    {
        var value = text.Length == 0 ? 0 : int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (value is < short.MinValue or > ushort.MaxValue) throw new InvalidDataException("Current skill word exceeds its native width.");
        return unchecked((short)(ushort)value);
    }

    private static float NativeFloat(string text)
    {
        var value = text.Length == 0 ? 0 : float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        return float.IsFinite(value) && value >= 0 ? value : throw new InvalidDataException("Current skill range is invalid.");
    }
}
