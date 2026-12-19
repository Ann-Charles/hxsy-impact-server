using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// All three values are qualified runtime inputs, never values taken from a
// client cast request. Explicit zeroes qualify an absent cooldown effect/map;
// animation end does not supply the independent character cast gate.
public sealed record PlayerSkillTimingInputs(float CooldownEffectValue,
    int CooldownGroupValue, int CastGateTenths, string Provenance)
{
    public bool ProfessionPreparationQualified { get; init; }
    public uint QualifiedCastItem { get; init; }
    public ushort QualifiedFormMask { get; init; }
    public bool ContinuousPursuitQualified { get; init; }
}

public sealed class ClientPlayerSkillTimingCatalog
{
    private readonly ClientMotionCatalog motions;
    private readonly ClientModelActionCatalog actions;
    private readonly string spellSha256;
    private readonly string formulaSha256;

    // Current canonical numeric fields encode an empty source cell as zero,
    // as in the shared Spell reader. Reject malformed nonempty input before
    // either host constructs timing inputs or mutates a cast/resource owner.
    public static bool TryReadCastGateTenths(CurrentTargetedSkillDefinition definition,
        out int tenths, out string? reason)
    {
        tenths = 0; reason = "skill-cast-interval-source-unqualified";
        if (definition.RawFields.Count != 87) return false;
        var raw = definition.ClientCastIntervalTenthsRaw;
        float value = 0;
        if (raw.Length != 0 && !float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || !FiniteNonnegative(value) || value > short.MaxValue) return false;
        tenths = checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
        reason = null; return true;
    }

    public ClientPlayerSkillTimingCatalog(ClientResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        motions = new(resources);
        actions = new(resources);
        spellSha256 = resources.GetSourceInfo("C_Spell.ini")?.Sha256
            ?? throw new InvalidDataException("Current skill timing Spell provenance is missing.");
        formulaSha256 = resources.GetSourceInfo("C_SpellFormula.ini")?.Sha256
            ?? throw new InvalidDataException("Current skill timing Formula provenance is missing.");
    }

    public bool TryCreatePreparation(ReadOnlySpan<byte> appearance, PlayerSkillDefinition master,
        [NotNullWhen(true)] out ScenePlayerSkillPreparation? preparation, out string? reason)
    {
        preparation = null;
        var source = master.Source;
        if (appearance.Length < 32 || source?.SourceSha256 != spellSha256 || source.RawFields.Count != 87
            || source.RawFields[31] is not ("8" or "34") && (master.Flags & 0x400000000UL) == 0
                && !PlayerSkillPreparationPolicy.IsOrdinary(master.Kind, master.Flags, source.RawFields)
            || !CurrentSpellWarningBaseTime.TryReadTenths(source.RawFields[36], out var tenths)
            || tenths is <= 0 or > short.MaxValue
            || !int.TryParse(source.RawFields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var actionId)
            || actionId <= 0)
        { reason = "holy-sword-master-preparation-source-unavailable"; return false; }
        var body = (BinaryPrimitives.ReadUInt64LittleEndian(appearance.Slice(24, 8)) >> 36) & 3;
        var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
        if (actions.Get(path).Definition?.FindAction(actionId) is null)
        { reason = $"Current {path} has no master preparation action{actionId}."; return false; }
        // Current S40994/UI223 owns tenths and source col3 action. Using the
        // master's warning base as the local full-charge duration remains a
        // business candidate; it is not a renamed official cast-time field.
        preparation = new(master.SkillId, tenths);
        reason = null;
        return true;
    }

    // The caller supplies learned/master, weapon and active-effect eligibility.
    // Current keys remain complete and model-specific; missing models or keys
    // have no fallback. V15 GetKeyTimeLike includes auxiliary _hitN cuts.
    public bool TryCreateQualified(MainWeaponCombatCapability weapon, ReadOnlySpan<byte> appearance,
        CurrentTargetedSkillDefinition definition, float playerRadius, float targetRadius,
        PlayerSkillTimingInputs inputs,
        [NotNullWhen(true)] out ScenePlayerTargetSkillProfile? result, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        // Profile, attacker and cache describe one already-composed stage,
        // including its explicit active rates. A permanent Game profile must
        // not be paired with this Map/Fury-qualified offensive cache.
        return TryCreateQualified(weapon.Profile, appearance, definition,
            ClientMainWeaponCatalog.ComposeSkillAttacker(weapon), weapon.SourceCache,
            playerRadius, targetRadius, inputs, out result, out reason);
    }

    // A self movement utility has no weapon requirement or damage target.
    // Use the qualified empty-hand equipment projection; never fabricate a
    // weapon or allow ordinary offensive skills through this path.
    public bool TryCreateQualified(PlayerWeaponResourceReceipt equipment, ReadOnlySpan<byte> appearance,
        CurrentTargetedSkillDefinition definition, float playerRadius, float targetRadius,
        PlayerSkillTimingInputs inputs,
        [NotNullWhen(true)] out ScenePlayerTargetSkillProfile? result, out string? reason)
    {
        result = null; reason = "skill-empty-hand-source-unqualified";
        if (!ClientMainWeaponCatalog.TryComposeSkillSource(equipment, definition, out var attacker, out var cache))
            return false;
        return TryCreateQualified(equipment.Profile, appearance, definition, attacker, cache,
            playerRadius, targetRadius, inputs, out result, out reason);
    }

    public bool TryCreateQualified(CharacterInitialProfile profile, ReadOnlySpan<byte> appearance,
        CurrentTargetedSkillDefinition definition, CandidatePlayerSkillAttacker attacker,
        PlayerOffensiveCacheSnapshot cache, float playerRadius, float targetRadius,
        PlayerSkillTimingInputs inputs,
        [NotNullWhen(true)] out ScenePlayerTargetSkillProfile? result, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(inputs);
        result = null;
        if (!PlayerOffensiveCacheSnapshot.TryCreate(profile, out var observedCache))
        { reason = "skill-timing-source-profile-unqualified"; return false; }
        if (observedCache != cache)
        { reason = "skill-timing-source-cache-mismatch"; return false; }
        if (profile.Level is < 1 or >= 100 || attacker.Level != profile.Level || cache.Speed is < 0 or > 99999
            || definition.Presentation is null || definition.AnimationSelector > 32767u
            || definition.AnimationSelector == 0 && !definition.IsActionlessSelfEffect && !definition.IsActionlessTargetCommand
            || definition.SpellSha256 != spellSha256 || definition.FormulaSha256 != formulaSha256
            || definition.RawFields.Count != 87 || !Zero(definition.RawFields[4])
            || !Zero(definition.RawFields[5]) || definition.Kind is not (2 or 18) && !definition.IsSelfMovementUtility
                && !(definition.Kind == 4 && definition.EidolonCombo?.SkillId == definition.SkillId)
            || !Zero(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex]) && !(inputs.QualifiedFormMask != 0
                && ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var requiredForm) && requiredForm == inputs.QualifiedFormMask)
            || !Zero(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex])
                && !(inputs.QualifiedCastItem != 0 && uint.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var item) && item == inputs.QualifiedCastItem)
            || !Zero(definition.RawFields[36]) && !(inputs.ProfessionPreparationQualified
                && (definition.RawFields[31] is "8" or "34" || (definition.DefinitionFlags & 0x400000000UL) != 0
                    || definition.HasOrdinaryPreparation)
                && CurrentSpellWarningBaseTime.TryReadTenths(definition.RawFields[36], out var preparation)
                && preparation is > 0 and <= short.MaxValue))
        {
            reason = "Current qualified low-level cache, mapped presentation, profession kind and zero pre-cast/special-consumption fields are required.";
            return false;
        }
        if (appearance.Length < 32 || !FiniteNonnegative(playerRadius) || !FiniteNonnegative(targetRadius)
            || !FiniteNonnegative(definition.MaximumRange) || !float.IsFinite(inputs.CooldownEffectValue)
            || inputs.CastGateTenths is < 0 or > short.MaxValue || string.IsNullOrWhiteSpace(inputs.Provenance)
            || definition.CooldownTenths is < 0 or > short.MaxValue)
        {
            reason = "Current body bits, finite actor radii and explicit qualified cooldown/gate inputs are required.";
            return false;
        }
        // Impact 1411EC750 original col10 -> float +112, independently mapped
        // from V15 C1CD40/8C50AD/AA4DA2/AA5160. The caller qualifies the business
        // interpretation, while the explicit tenths must agree with this source.
        if (!TryReadCastGateTenths(definition, out var sourceGate, out _)
            || sourceGate != inputs.CastGateTenths)
        {
            reason = "The explicit cast gate must agree with current Spell original col10 under the V15 lroundf candidate.";
            return false;
        }
        if (definition.IsActionlessSelfEffect || definition.IsActionlessTargetCommand)
        {
            // There is no missing Motion to substitute. The public root graph
            // owns the periodic strikes and its own actor presentation; admit
            // one immediate effect application with the ordinary cooldown.
            float selfDemand = Math.Clamp((profile.Level * profile.Level + 30f) / 20f, 0, 280);
            float selfRecover = Math.Clamp(cache.Speed / selfDemand, 0f, 50f);
            float selfEffect = Math.Clamp(inputs.CooldownEffectValue / 10f, -50f, 9999f);
            float selfRate = PlayerSkillMacroTiming.HasFixedCooldown(definition.DefinitionFlags)
                ? 0 : Math.Clamp(selfRecover + selfEffect, 0f, 50f) - (float)inputs.CooldownGroupValue;
            float selfCooldown = MathF.Max(0, MathF.Truncate(definition.CooldownTenths * (100f - selfRate) / 100f));
            if (!float.IsFinite(selfCooldown) || selfCooldown > short.MaxValue)
            { reason = "actionless-self-effect-cooldown-unqualified"; return false; }
            result = new(definition, attacker, cache, new[] { TimeSpan.Zero }, (int)selfCooldown,
                inputs.CastGateTenths, definition.MaximumRange + playerRadius + targetRadius + 2.5f,
                "Current Impact qualified actionless root; one immediate graph application; local common cooldown policy")
            { EffectKeys = new[] { true }, CutPresentations = new[] { definition.Presentation } };
            reason = null;
            return true;
        }
        var body = (BinaryPrimitives.ReadUInt64LittleEndian(appearance.Slice(24, 8)) >> 36) & 3;
        var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
        var actionId = (int)definition.AnimationSelector;
        var model = actions.Get(path);
        if (model.Definition is null || model.Definition.FindAction(actionId) is null)
        {
            reason = model.Detail ?? $"Current {path} has no action{actionId} registry entry.";
            return false;
        }
        var motion = motions.Get(model.Definition.Source.Prefix.ModelKey, actionId);
        if (motion.Definition is null) { reason = motion.Detail; return false; }
        var timeline = motion.Definition;
        if (timeline.DeclaredKeyCount != timeline.Keys.Count
            || timeline.Keys.Any(key => key is null || !FiniteNonnegative(key.TimeSeconds)))
        {
            reason = "Current skill timeline must contain every declared finite text key.";
            return false;
        }
        var hits = timeline.Keys.Where(key => key.Name.Contains("hit", StringComparison.Ordinal))
            .OrderBy(key => key.TimeSeconds).ToArray();
        var ends = timeline.Keys.Where(key => key.Name == "end").ToArray();
        bool selfBuff = definition.IsSelfEffectCast && (definition.Damage.Attribute == 7 || definition.IsEffectOnlySelf);
        if (selfBuff && hits.Length == 0 && ends.Length == 1) hits = ends;
        if (hits.Length == 0 || ends.Length != 1 || hits[^1].TimeSeconds > ends[0].TimeSeconds
            || ends[0].TimeSeconds <= 0 || ends[0].TimeSeconds > 600
            || hits.Any(key => key.RawFields.Count != 19
                || !uint.TryParse(key.RawFields[8], NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            reason = "A complete hit-like/end timeline with explicit current per-key reaction selectors is required.";
            return false;
        }

        // V15 986F90/982CF0 low-level DemandParam applies separate float32 operations;
        // growth/equipment qualification is supplied by the caller, independently
        // of the registered Formula key. Level100+ needs the high-level branch.
        // the unknown high-level C_Level divisor is never silently substituted.
        float level = profile.Level;
        float square = level * level;
        float numerator = square + 30f;
        float demand = MathF.Min(280f, MathF.Max(0f, numerator / 20f));
        float recover = Math.Clamp((float)cache.Speed / demand, 0f, 50f);
        float effect = Math.Clamp(inputs.CooldownEffectValue / 10f, -50f, 9999f);
        float normalRate = Math.Clamp(recover + effect, 0f, 50f);
        float combinedRate = PlayerSkillMacroTiming.HasFixedCooldown(definition.DefinitionFlags)
            ? 0 : normalRate - (float)inputs.CooldownGroupValue;
        float remainingPercent = 100f - combinedRate;
        // V15 97ECA6 mulss precedes 97ECAA divss. Do not rewrite this as
        // B * ((100-rate)/100): the float32 rounding order is observable.
        float product = (float)definition.CooldownTenths * remainingPercent;
        float corrected = product / 100f;
        // Impact .58 truncates this value; it does not round it. Spell original
        // col38 -> skill DWORD+400 is read by 14053BA30 and converted by the
        // CoolDownInfo caller 140C42DD0 as `(int)(value * 0.1)`, i.e. a C
        // float-to-int cast that truncates toward zero. V15 97EC00's lroundf is
        // the older-reference reading and is NOT what the current client shows:
        // rounding 0.8 up to one tenth produced the persistent 0.1s cooldown on
        // the Tachi burst-only skill 52409 (col38=1, qualified rate 80%).
        float rounded = MathF.Max(0, MathF.Truncate(corrected));
        if (!float.IsFinite(rounded) || rounded is < 0 or > short.MaxValue)
        {
            reason = "The qualified cooldown does not fit the supported positive signed-word UI/runtime path.";
            return false;
        }
        float maximumRange = definition.MaximumRange + playerRadius + targetRadius + 2.5f;
        if (!float.IsFinite(maximumRange))
        {
            reason = "The qualified current skill range overflows after explicit actor radii.";
            return false;
        }
        // V15 Integration56A510/GetKeyTimeLike5685C0 selects names containing
        // hit, sorts by time and preserves each hurt_id. D0DF90's exact-name
        // flag controls effects; AA2350 still consumes damage on _hitN keys.
        // Current Motion seconds -> local V15-event tenths truncation, then
        // CheckMultiEffect expansion. Ordinary interval-4 budget/scale is absent.
        if (!CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var executionKeys, out reason))
            return false;
        var formKeeping = (definition.DefinitionFlags & 0x20000000000UL) != 0 && inputs.QualifiedFormMask != 0;
        var pursuit = (definition.DefinitionFlags & 0x1000000000UL) != 0
            && (inputs.ContinuousPursuitQualified || definition.RawFields[31] == "0");
        int maximumKeepingTenths = 0;
        // Current bit36 also covers stationary keeping (scythe/bow/grimoire),
        // without a displacement macro. V15 OnBlast AA106E..AA10CA reads
        // key0's first value as max_keeping_time. Root qualification remains
        // in the common execution adapter, independently of motion support.
        if (pursuit && (!int.TryParse(definition.RawFields[79].Split(';')[0], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out maximumKeepingTenths) || maximumKeepingTenths is < 1 or > short.MaxValue))
        { reason = "continuous-pursuit-maximum-duration-unqualified"; return false; }
        var keeping = formKeeping || pursuit;
        // A keeping clip repeats at its Motion end time. Preserve the matching
        // Motion hit precision instead of shifting every key to truncated tenths.
        var offsets = Array.AsReadOnly(executionKeys.Select(key => keeping
            ? TimeSpan.FromSeconds(key.Source.TimeSeconds)
            : TimeSpan.FromMilliseconds(key.Tenths * 100L)).ToArray());
        // The continuing cuts belong to one cast, not separate cooldowns.
        result = new(definition, attacker, cache, offsets, formKeeping ? 0 : (int)rounded, inputs.CastGateTenths,
            maximumRange, $"Impact58 {path} action{actionId}; KFM SHA256={model.Definition.Source.Sha256}; "
            + $"Motion SHA256={timeline.SourceSha256}; Spell SHA256={spellSha256}; Formula SHA256={formulaSha256}; "
            + $"{hits.Length} current hit-like keys -> {executionKeys.Count} execution cuts; "
            + $"damage allocation={executionKeys[0].DamageAllocation}; "
            + $"V15 0x569320 multi-effect candidate from current col39/42/46; truncated tenths; "
            + $"V15 0xAA1129/0xD0E360/0xD0DF90 original-key scheduling; 0x97EC00 float32 cooldown candidate; "
            + $"RecoverRate={recover.ToString(CultureInfo.InvariantCulture)}; E={inputs.CooldownEffectValue.ToString(CultureInfo.InvariantCulture)}; "
            + $"group10={inputs.CooldownGroupValue}; explicit cast gate={inputs.CastGateTenths}; "
            + $"0xAB8980 source/target radii +2.5 candidate; {inputs.Provenance}")
        {
            DamageAllocation = executionKeys[0].DamageAllocation,
            AnimationDuration = TimeSpan.FromSeconds(ends[0].TimeSeconds),
            // Current bit41 and required-form control describe this candidate
            // continuous melee family. V15 keeping cycles use motion end,
            // not cooldown or the special-resource delta as their period.
            KeepingInterval = keeping
                ? TimeSpan.FromSeconds(ends[0].TimeSeconds) : null,
            KeepingMaximumDuration = pursuit ? TimeSpan.FromMilliseconds(maximumKeepingTenths * 100L) : null,
            EffectKeys = Array.AsReadOnly(executionKeys.Select(key => selfBuff || CandidatePlayerSkillEffectTiming.IsEffectKey(key.Name)).ToArray()),
            CutPresentations = Array.AsReadOnly(executionKeys.Select((key, index) =>
                new CurrentSkillResultPresentation(definition.ReactionFromMotion
                    ? uint.Parse(key.Source.RawFields[8], CultureInfo.InvariantCulture)
                    : definition.Presentation.ReactionSelector,
                    definition.Presentation.Field56, index == 0 ? definition.Presentation.Field57 : (byte)0)).ToArray())
        };
        reason = null;
        return true;
    }

    private static bool FiniteNonnegative(float value) => float.IsFinite(value) && value >= 0;
    private static bool Zero(string text) => text.Length == 0
        || uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value == 0;
}
