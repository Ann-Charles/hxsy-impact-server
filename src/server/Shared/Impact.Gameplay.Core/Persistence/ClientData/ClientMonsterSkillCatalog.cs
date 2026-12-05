using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current 141238660 groups32+64*i, original11+10*i..20+10*i.
// Phase/chance/queue semantics adapt V15 A76180/A763A0/A76690. Unknown
// group members remain in the canonical original row; no invented meaning.
public sealed class ClientMonsterSkillCatalog
{
    private readonly ClientTargetedSkillCatalog spells;
    private readonly ClientResourceCatalog resources;
    private readonly ClientMotionCatalog motions;
    private readonly ClientCombatEffectProgramCatalog effects;
    private readonly CurrentSkillEffectCatalog effectSources;
    private readonly ConcurrentDictionary<uint, SceneMonsterSkillProfile> profiles = new();
    private readonly Action<string>? log;

    public ClientMonsterSkillCatalog(ClientResourceCatalog resources, Action<string>? log = null)
    {
        this.resources = resources;
        spells = new(resources);
        motions = new(resources);
        effectSources = new(resources);
        effects = effectSources.Programs;
        this.log = log;
    }

    public SceneMonsterSkillProfile? Get(SceneBiologyDefinition biology)
    {
        if (LocalSceneInteraction.FromDefinition(biology).Type != 5) return null;
        return profiles.GetOrAdd(biology.ClientId, _ => Create(biology));
    }
    public SceneMonsterSkillProfile? GetOwned(SceneBiologyDefinition biology)
        => LocalSceneInteraction.FromDefinition(biology).Type == 4
            ? profiles.GetOrAdd(biology.ClientId, _ => Create(biology)) : null;
    public SceneMonsterSkillProfile? GetSceneProfile(SceneBiologyDefinition biology)
        => LocalSceneInteraction.FromDefinition(biology).Type == 4 ? GetOwned(biology) : Get(biology);
    public SceneMonsterSkillAction? GetOwnedAction(SceneBiologyDefinition biology, ushort skill, ushort level)
    {
        var spell = spells.GetForBiology(skill, level, out _);
        if (spell is null || !SceneMonsterSkillAction.SupportsPlayerTarget(spell)
                && !SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(spell)
                && !(LocalSceneInteraction.FromDefinition(biology).Type == 4
                    && SceneMonsterSkillAction.IsOwnedSelfUtilityDefinition(spell)) || !OwnedActionDamageQualified(spell)
            || biology.MotionModel is not { StaticModelLinkConfirmed: true } model || biology.ModelActions is null) return null;
        var timeline = motions.Get(model.ModelKey, checked((int)spell.AnimationSelector)).Definition;
        var hits = timeline?.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray();
        var ends = timeline?.Keys.Where(k => k.Name == "end").ToArray();
        if (timeline is not null && hits is { Length: 0 }
            && CandidateOwnedProjectileEndTiming.TryCreate(biology, spell, timeline, out var endTiming, out _)
            && endTiming is { } candidate)
            return new(spell, Array.AsReadOnly(new[] { candidate.SettlementAt }), Array.AsReadOnly(new uint[] { 0 }),
                candidate.SettlementAt, TimeSpan.FromMilliseconds(spell.CooldownTenths * 100L), [])
                { EffectKeys = Array.AsReadOnly(new[] { false }), CandidateEndSettlement = candidate };
        if (hits is null or { Length: 0 } || ends is not { Length: 1 } || !float.IsFinite(ends[0].TimeSeconds) || ends[0].TimeSeconds <= 0
            || hits.Any(k => !float.IsFinite(k.TimeSeconds) || k.TimeSeconds < 0 || k.TimeSeconds > ends[0].TimeSeconds)
            || biology.ModelActions.FindAction(checked((int)spell.AnimationSelector)) is null) return null;
        return new(spell, Array.AsReadOnly(hits.Select(k => TimeSpan.FromSeconds(k.TimeSeconds)).ToArray()),
            Array.AsReadOnly(hits.Select(k => uint.Parse(k.RawFields[8], CultureInfo.InvariantCulture)).ToArray()),
            TimeSpan.FromSeconds(ends[0].TimeSeconds), TimeSpan.FromMilliseconds(spell.CooldownTenths * 100L), [])
            { EffectKeys = Array.AsReadOnly(hits.Select(k => CandidatePlayerSkillEffectTiming.IsEffectKey(k.Name)).ToArray()) };
    }

    // Current attribute7 with all damage coefficients empty is an effect-only
    // action, not an unsupported damage element coerced to physical damage.
    private static bool OwnedActionDamageQualified(CurrentTargetedSkillDefinition spell)
        => spell.Damage.Attribute is >= 0 and <= 6 || SceneMonsterSkillAction.IsOwnedUtilityDefinition(spell);

    private SceneMonsterSkillProfile Create(SceneBiologyDefinition b)
    {
        var gaps = new List<string>();
        var phases = new List<SceneMonsterSkillPhase>();
        var actions = new Dictionary<ushort, SceneMonsterSkillAction>();
        var knownSkillIds = new HashSet<ushort>();
        CandidatePlayerSkillAttacker? attacker = null;
        var ai = b.CandidateAiMovement;
        // Category6 owned stationary emitters execute their current birth
        // graph, not a fabricated walking/melee action. Movement lookup rightly
        // omits a 0/0 speed row; qualify that exact static AI independently.
        if (ai is null && LocalSceneInteraction.FromDefinition(b).Type == 4 && b.TemplateCategory == 6
            && b.TemplateAiClientId is { } stationaryAi && b.RawFields.Count == 71
            && b.RawFields.Skip(29).Take(3).Any(value => uint.TryParse(value, NumberStyles.None,
                CultureInfo.InvariantCulture, out var effect) && effect != 0))
        {
            var lookup = new ClientAiMovementCatalog(resources).GetStationaryOwned(stationaryAi);
            if (lookup.IssueKind is null) ai = lookup.Definition;
            else gaps.Add("biology-stationary-owned-ai-unqualified: " + lookup.Detail);
        }
        if (ai?.RawFields.Count != 48 || b.TemplateLevel is not (>= 1 and <= 100)
            || b.CandidateCombat is not { SupportsOrdinaryTemplate: true } combat
            || LocalSceneInteraction.FromDefinition(b).Type != 4 && combat.WaveRaw != 0
            || b.MotionModel is not { StaticModelLinkConfirmed: true } model || b.ModelActions is null
            || SceneBiologyPlayerCombatProfile.GetBodyRadius(b) is null)
            gaps.Add("biology-ai-level-combat-or-model-capability-unavailable");
        else
        {
            try
            {
                var attributes = CandidateBiologyAttributeCalculator.Calculate(combat, b.TemplateLevel.Value,
                    CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects, CandidateBiologyAttributeParameters.V15Defaults);
                // V15 biology GetSpellLv forwards GetLevel; alternate forms/high-level
                // branches require another qualified profile, never a level1 fallback.
                attacker = new(b.TemplateLevel.Value, b.TemplateLevel.Value, attributes.FinalAttack,
                    attributes.FinalCritical, attributes.FinalCriticalDamagePercent, attributes.FinalHitRatePercent, 0);
                for (var i = 0; i < 3; i++)
                {
                    var phase = ClientAiRuntimeFieldEvidence.ReadPhase(ai.RawFields, i);
                    var stageEffect = phase.StageEffectId == 0 ? null : effects.Get(phase.StageEffectId);
                    var qualified = stageEffect?.Program is { Gaps.Count: 0, Definition.Kind: 1 or 2 };
                    if (phase.StageEffectId != 0 && !qualified)
                        gaps.Add($"ai-group{i + 1}-effect{phase.StageEffectId}: " + (stageEffect?.Program is { } program
                            ? $"kind={program.Definition.Kind}; {string.Join(';', program.Gaps)}" : stageEffect?.Reason));
                    phases.Add(phase with { StageEffectQualified = qualified,
                        StageDialogue = Dialogue(phase.StageDialogueId, i), BattleDialogue = Dialogue(phase.BattleDialogueId, i),
                        TimedDialogue = Dialogue(phase.TimedDialogueId, i) });
                }
                foreach (var id in phases.SelectMany(p => p.TimedSkills.Append(p.BattleSkillId)).Where(id => id != 0).Distinct())
                {
                    if (resources.GetByClientId("C_Spell.ini", id) is { Count: 1 }) knownSkillIds.Add(id);
                    var spell = spells.GetForBiology(id, b.TemplateLevel.Value, out var reason);
                    if (spell is null) { gaps.Add($"spell{id}: {reason}"); continue; }
                    // This dispatcher resolves current mode4/5 player targets.
                    // A mode0 area/location definition must not be silently
                    // turned into a primary-player-centered cast.
                    if (!SceneMonsterSkillAction.SupportsPlayerTarget(spell)
                        && !(LocalSceneInteraction.FromDefinition(b).Type == 4
                            && (SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(spell)
                                || SceneMonsterSkillAction.IsOwnedSelfUtilityDefinition(spell))))
                    { gaps.Add($"spell{id}: monster-target-mode{spell.TargetMode}-unqualified"); continue; }
                    if (spell.Kind is not (2 or 6 or 18) || !(spell.Damage.Attribute is >= 0 and <= 6
                        || LocalSceneInteraction.FromDefinition(b).Type == 4 && SceneMonsterSkillAction.IsOwnedUtilityDefinition(spell))
                        || spell.Damage.AttrPlus != 0 || spell.Damage.AttrPlusRate != 0)
                    { gaps.Add($"spell{id}: spell-kind-or-damage-channel-unavailable"); continue; }
                    var timeline = motions.Get(model.ModelKey, checked((int)spell.AnimationSelector)).Definition;
                    var hits = timeline?.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray();
                    var end = timeline?.Keys.Where(k => k.Name == "end").ToArray();
                    CandidateOwnedProjectileEndTiming? endTiming = null;
                    string? endTimingReason = null;
                    if (LocalSceneInteraction.FromDefinition(b).Type == 4 && timeline is not null && hits is { Length: 0 })
                        CandidateOwnedProjectileEndTiming.TryCreate(b, spell, timeline, out endTiming, out endTimingReason);
                    if (b.ModelActions.FindAction(checked((int)spell.AnimationSelector)) is null || timeline is null
                        || hits is null || hits.Length == 0 && endTiming is null || end is not { Length: 1 }
                        || !float.IsFinite(end[0].TimeSeconds) || end[0].TimeSeconds <= 0 || hits.Any(k => !float.IsFinite(k.TimeSeconds) || k.TimeSeconds < 0 || k.TimeSeconds > end[0].TimeSeconds))
                    { gaps.Add($"spell{id}: model={model.ModelKey}/action{spell.AnimationSelector} hit/end unavailable"
                        + (endTimingReason is null ? "" : "; " + endTimingReason)); continue; }
                    var effectGaps = spell.EffectIds.Where(v => v != 0).SelectMany(v =>
                    {
                        var program = effects.Get(v);
                        return program.Program is null ? new[] { $"effect{v}: {program.Reason}" }
                            : program.Program.Gaps.Select(g => $"effect{v}: {g}");
                    }).ToArray();
                    // Model seconds are current data; no melee key or fixed hit-delay substitution.
                    var delays = endTiming is null
                        ? hits.Select(k => TimeSpan.FromMilliseconds(MathF.Truncate(k.TimeSeconds * 10) * 100)).ToArray()
                        : new[] { endTiming.SettlementAt };
                    var reactions = endTiming is null ? hits.Select(k => checked((uint)Integer(k.RawFields[8]))).ToArray() : new uint[] { 0 };
                    var demand = Math.Clamp((b.TemplateLevel.Value * b.TemplateLevel.Value + 30f) / 20f, 0, 280);
                    var recover = Math.Clamp(attributes.FinalRecover / demand, 0, 50);
                    var cooldown = MathF.Round(spell.CooldownTenths * (100f - recover) / 100f, MidpointRounding.AwayFromZero);
                    if (cooldown < 0 || !float.IsFinite(cooldown)) { gaps.Add($"spell{id}: cooldown unavailable"); continue; }
                    if (!CurrentSpellWarningBaseTime.TryReadTenths(spell.RawFields[36], out var preparation)
                        || preparation is < 0 or > short.MaxValue)
                    { gaps.Add($"spell{id}: original37-preparation-domain-unavailable"); continue; }
                    actions.Add(id, new(spell, Array.AsReadOnly(delays), Array.AsReadOnly(reactions),
                        TimeSpan.FromSeconds(end[0].TimeSeconds), TimeSpan.FromMilliseconds(cooldown * 100), effectGaps)
                    {
                        Preparation = TimeSpan.FromMilliseconds(preparation * 100L),
                        EffectKeys = Array.AsReadOnly(endTiming is null
                            ? hits.Select(k => CandidatePlayerSkillEffectTiming.IsEffectKey(k.Name)).ToArray() : new[] { false }),
                        CandidateEndSettlement = endTiming
                    });
                    if (endTiming is not null)
                        log?.Invoke(FormattableString.Invariant($"monster owned action-end candidate: biology={b.ClientId}, spell={id}, model={model.ModelKey}, action={spell.AnimationSelector}, endSeconds={endTiming.SettlementAt.TotalSeconds:R}, projectile={endTiming.ProjectileVisualRaw}, visualSpeed={endTiming.VisualSpeed:R}; one settlement, no native hit-key or flight claim"));
                    gaps.AddRange(effectGaps.Select(g => $"spell{id}: {g}"));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or FormatException or OverflowException)
            { gaps.Add("invalid-monster-skill-source: " + error.Message); actions.Clear(); }
        }
        // Candidate originals30..32 are C_Enchant references, not same-number
        // C_Spell actions. Current summon rows and V15 BornPet agree;
        // the current native consumer is not yet confirmed, so retain ordinal.
        var birthEffects = new List<uint>();
        if (LocalSceneInteraction.FromDefinition(b).Type is 4 or 5 && b.RawFields.Count == 71)
            for (int ordinal = 30; ordinal <= 32; ordinal++)
            {
                if (string.IsNullOrEmpty(b.RawFields[ordinal - 1])) continue;
                if (uint.TryParse(b.RawFields[ordinal - 1], NumberStyles.None, CultureInfo.InvariantCulture, out var effect))
                { if (effect != 0) birthEffects.Add(effect); }
                else gaps.Add($"biology-original{ordinal}-effect-reference-unqualified");
            }
        foreach (var effect in birthEffects)
        {
            var program = effects.Get(effect);
            if (program.Program is null) gaps.Add($"biology-birth-effect{effect}: {program.Reason}");
            else gaps.AddRange(program.Program.Gaps.Select(g => $"biology-birth-effect{effect}: {g}"));
        }
        var whiffSkills = new List<SceneMonsterWhiffSkillReference>();
        for (var phase = 0; ai?.RawFields.Count == 48 && phase < 3; phase++)
        {
            uint id;
            try { id = ClientAiFieldEvidence.ReadWhiffSkillReference(ai.RawFields, phase); }
            catch (Exception error) when (error is FormatException or OverflowException)
            { gaps.Add($"ai-group{phase + 1}-whiff-reference-invalid: {error.Message}"); continue; }
            if (id == 0) continue;
            var reasons = new List<string> { "trigger-unqualified: current-consumer-unavailable; v15-group-has-no-whiff-slot" };
            CurrentTargetedSkillDefinition? definition = null;
            if (id > ushort.MaxValue) reasons.Add("skill-reference-exceeds-current-cast-id-width");
            else if (b.TemplateLevel is not (>= 1 and <= 100)) reasons.Add("biology-formula-level-unqualified");
            else
            {
                definition = spells.GetForBiology(checked((ushort)id), b.TemplateLevel.Value, out var reason);
                if (definition is null) reasons.Add(reason ?? "whiff-definition-unavailable");
                else if (!SceneMonsterSkillAction.SupportsPlayerTarget(definition)) reasons.Add($"monster-target-mode{definition.TargetMode}-unqualified");
            }
            whiffSkills.Add(new(phase, id, definition, reasons.AsReadOnly()));
            gaps.AddRange(reasons.Select(reason => $"ai-group{phase + 1}-whiff-skill{id}: {reason}"));
        }
        if (LocalSceneInteraction.FromDefinition(b).Type == 4 && b.TemplateCategory == 6
            && birthEffects.Count == 0 && actions.Count == 0 && knownSkillIds.Count == 0 && whiffSkills.Count == 0
            && ai is not { RawFields.Count: 48, Runtime.PhaseHpThresholds.Count: 3 })
            gaps.Add("owned-idle-ai-runtime-source-unqualified");
        var profile = new SceneMonsterSkillProfile(b.ClientId, ai?.AiClientId ?? 0, phases.AsReadOnly(),
            new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, SceneMonsterSkillAction>(actions), attacker,
            SceneBiologyPlayerCombatProfile.GetBodyRadius(b), gaps.AsReadOnly())
        { Effects = new(effectSources.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), effects.Get),
            CandidateBirthEffects = birthEffects.AsReadOnly(), KnownSkillIds = knownSkillIds.ToFrozenSet(),
            BirthEffectEmitterOnly = LocalSceneInteraction.FromDefinition(b).Type == 4 && b.TemplateCategory == 6
                && ai is { WalkSpeed: 0, RunSpeed: 0 } && gaps.Count == 0 && birthEffects.Count != 0 && actions.Count == 0
                && knownSkillIds.Count == 0 && whiffSkills.Count == 0
                && phases.All(phase => phase.BattleSkillId == 0 && phase.TimedSkills.Count == 0),
            IdleOwned = LocalSceneInteraction.FromDefinition(b).Type == 4 && b.TemplateCategory == 6
                && ai is { RawFields.Count: 48, Runtime.PhaseHpThresholds.Count: 3 }
                && ai.AiClientId == b.TemplateAiClientId && phases.Count == 3 && gaps.Count == 0
                && birthEffects.Count == 0 && actions.Count == 0 && knownSkillIds.Count == 0 && whiffSkills.Count == 0
                && phases.All(phase => phase.BattleSkillId == 0 && phase.TimedSkills.Count == 0 && phase.WhiffSkillId == 0
                    && phase.StageEffectId == 0 && phase.StageDialogueId == 0
                    && phase.BattleDialogueId == 0 && phase.TimedDialogueId == 0),
            OrdinaryStageShout = LocalSceneInteraction.FromDefinition(b).Type == 5, WhiffSkills = whiffSkills.AsReadOnly() };
        if (phases.Any(p => p.BattleSkillId != 0 || p.TimedSkills.Count != 0) || gaps.Count != 0)
            log?.Invoke($"monster skills: biology={b.ClientId}, ai={profile.AiId}, actions={actions.Count}, gaps={string.Join(';', gaps)}");
        return profile;

        string? Dialogue(uint id, int group)
        {
            if (id == 0) return null;
            var text = ClientSceneDialogue.Read(resources, id);
            if (text is null) gaps.Add($"ai-group{group + 1}-dialogue{id}-missing-ambiguous-or-format-unqualified");
            return text;
        }
    }

    private static int Integer(string value) => value.Length == 0 ? 0 : int.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}
