using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEidolonCatalog
{
    private readonly ClientDefinitionCache<(uint Partner, ushort Level, byte Star), EidolonSceneAppearance> combatAppearances = new();
    private readonly ClientEidolonGrowthCatalog combatGrowth = new(resources);

    public EidolonGrowthDefinition GetGrowth(uint partner, ushort level, byte star)
        => combatGrowth.Get(partner, level, star);

    // The six growth attributes follow the current native getters. Model,
    // action and remaining combat policies retain their own evidence bounds.
    public EidolonSceneAppearance GetCombatAppearance(uint partner, ushort level, byte star)
        => combatAppearances.Get((partner, level, star), key => CreateCombatAppearance(key.Partner, key.Level, key.Star));

    private EidolonSceneAppearance CreateCombatAppearance(uint partner, ushort level, byte star)
    {
        if (level is < 1 or > 100 || star is < 1 or > 4)
            throw new InvalidDataException($"C_Partner.ini/{partner}: local eidolon combat requires level1..100/star1..4; actual={level}/{star}.");
        var growth = combatGrowth.Get(partner, level, star);
        var appearance = GetSceneAppearance(partner);
        var row = resources.GetByClientId("C_Partner.ini", partner).Single();
        var parameters = new ClientParameterCatalog(resources);
        var criticalDamage = checked((int)parameters.GetNumericValue(10));
        var hit = checked((int)parameters.GetNumericValue(11));
        var biology = sceneDefinitions.Value.GetBiologyDefinition(EidolonPackets.ActorTemplate);
        var combatSource = biology.CandidateCombat
            ?? throw new InvalidDataException("C_Biology.ini/63500: current identity for the common biology attribute factory unavailable.");
        var baseline = new CandidateBiologyAttributes(combatSource, level,
            growth.Attack.Value, growth.Critical.Value, criticalDamage, hit, growth.Speed.Value, growth.Defence.Value);
        var motions = new ClientMotionCatalog(resources);
        var motion = motions.GetBiology(appearance.PictureId);
        var model = motion.Definition;
        if (model is not { StaticModelLinkConfirmed: true })
            throw new InvalidDataException($"C_Partner.ini/{partner}/original3: {motion.Detail ?? "current model link unavailable"}.");
        var modelActions = resources.GetModelAction(model.ModelResource!.VirtualPath)?.Lookup.Definition
            ?? throw new InvalidDataException($"C_Partner.ini/{partner}: current KFM actions unavailable for {model.ModelKey}.");
        var bounds = new ClientModelBoundsCatalog(resources).Get(appearance.PictureId);
        var radius = bounds.Definition?.CandidateRadius;
        if (radius is null || !float.IsFinite(radius.Value) || radius < 0)
            throw new InvalidDataException($"C_Partner.ini/{partner}: {bounds.Detail ?? "current selected-model radius unavailable"}.");
        var spellCatalog = new ClientTargetedSkillCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var actions = new Dictionary<ushort, SceneMonsterSkillAction>();
        var order = new List<ushort>();
        var commands = new Dictionary<ushort, ushort>();
        // Current 1404F3AF0 reads five vectors at PartnerDefinition+168,
        // proficiency/10 chooses a member. No persisted proficiency exists
        // yet, so the base member is explicit, not a sample-ID fallback.
        for (var column = 60; column <= 62; column++)
        {
            var entries = row.Fields[column - 1].Split(';', StringSplitOptions.RemoveEmptyEntries);
            if (entries.Length == 0) continue;
            var id = checked((ushort)RequiredNumber(entries[0], $"C_Partner.ini/{partner}/original{column}/base"));
            var spell = spellCatalog.GetForBiology(id, level, out var reason)
                ?? throw new InvalidDataException($"C_Partner.ini/{partner}/original{column}/spell{id}: {reason}.");
            var utility = SceneMonsterSkillAction.IsOwnedUtilityDefinition(spell);
            if ((!utility && !SceneMonsterSkillAction.SupportsPlayerTarget(spell)
                    && !SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(spell))
                || !utility && spell.Damage.Attribute is < 0 or > 6
                || utility && spell.TargetMode is not (1 or 3 or 4)
                || utility && spell.TargetMode == 3 && !SceneMonsterSkillAction.IsOwnedCenteredUtilityDefinition(spell)
                || !utility && spell.AreaShapeExtent > 0 && !SceneMonsterSkillAction.IsOwnedCenteredDamageDefinition(spell)
                    && !SceneMonsterSkillAction.IsOwnedTargetAreaDefinition(spell))
                throw new InvalidDataException($"C_Partner.ini/{partner}/spell{id}: target mode or damage attribute is unsupported.");
            var timeline = motions.Get(model.ModelKey, checked((int)spell.AnimationSelector));
            var hits = timeline.Definition?.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal))
                .OrderBy(k => k.TimeSeconds).ToArray();
            var end = timeline.Definition?.Keys.Where(k => k.Name == "end").ToArray();
            if (modelActions.FindAction(checked((int)spell.AnimationSelector)) is null
                || hits is null or { Length: 0 } || end is not { Length: 1 }
                || !float.IsFinite(end[0].TimeSeconds) || end[0].TimeSeconds <= 0
                || hits.Any(k => !float.IsFinite(k.TimeSeconds) || k.TimeSeconds < 0 || k.TimeSeconds > end[0].TimeSeconds))
                throw new InvalidDataException($"C_Partner.ini/{partner}/spell{id}/{model.ModelKey}/action{spell.AnimationSelector}: {timeline.Detail ?? "qualified hit/end timeline unavailable"}.");
            var gaps = spell.EffectIds.Where(id => id != 0).SelectMany(id =>
            {
                var lookup = effects.Programs.Get(id);
                return lookup.Program is null ? [$"effect{id}: {lookup.Reason}"]
                    : lookup.Program.Gaps.Select(gap => $"effect{id}: {gap}").ToArray();
            }).ToArray();
            if (gaps.Length != 0)
                throw new InvalidDataException($"C_Partner.ini/{partner}/spell{id}: {string.Join(';', gaps)}.");
            actions.TryAdd(id, new(spell, Array.AsReadOnly(hits.Select(k => TimeSpan.FromSeconds(k.TimeSeconds)).ToArray()),
                Array.AsReadOnly(hits.Select(k => uint.Parse(k.RawFields[8], CultureInfo.InvariantCulture)).ToArray()),
                TimeSpan.FromSeconds(end[0].TimeSeconds), TimeSpan.FromMilliseconds(spell.CooldownTenths * 100L), [])
                { EffectKeys = Array.AsReadOnly(hits.Select(k => CandidatePlayerSkillEffectTiming.IsEffectKey(k.Name)).ToArray()) });
            order.Add(id);
            commands.Add(checked((ushort)(101 + column - 60)), id);
        }
        if (actions.Count == 0) throw new InvalidDataException($"C_Partner.ini/{partner}/original60..62: current base combat skills unavailable.");
        var attacker = new CandidatePlayerSkillAttacker(checked((byte)level), checked((short)level), baseline.FinalAttack, baseline.FinalCritical,
            baseline.FinalCriticalDamagePercent, baseline.FinalHitRatePercent, 0);
        var profile = new SceneMonsterSkillProfile(EidolonPackets.ActorTemplate, 0, [], actions, attacker, radius, [])
        {
            Effects = new(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), effects.Programs.Get),
            KnownSkillIds = actions.Keys.ToHashSet(), OwnedAutomaticActions = order.AsReadOnly(), OwnedCommandActions = commands
        };
        var attributes = new SceneBiologyPlayerCombatProfile(new(checked((byte)level), checked((short)level), baseline.FinalDefence, growth.Evasion.Value),
            checked((uint)growth.Evasion.Value), false, EidolonPackets.ActorTemplate, growth.GrowSourceSha256)
            { TemplateAttributes = baseline, BodyRadius = radius };
        return appearance with { TemplateHp = checked((uint)growth.MaxHp.Value), Combat = new(profile, attributes) };
    }

    private static int RequiredNumber(string value, string source)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 0
            ? number : throw new InvalidDataException($"{source}: nonnegative original integer required; actual='{value}'.");
}
