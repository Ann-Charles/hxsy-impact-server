using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillDragonPuppetHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        if (((profile.ClassMask | profile.SecondaryClassMask) & ClientDragonPuppetCatalog.ClassMask) == 0
            || variables.WeaponClassMask != ClientDragonPuppetCatalog.ClassMask || variables.DefinitionSelectorRaw != selector)
            return false;
        return selector is >= 11 and <= 26 && variables.Variables.Count == 1
                && variables.Variables.GetValueOrDefault((ushort)0) is [1 or 2]
            || selector is 0 or 27 && variables.Variables.Count == 2
                && variables.Variables.GetValueOrDefault((ushort)0) is [> 0]
                && variables.Variables.GetValueOrDefault((ushort)1) is [1];
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAssessDragonPuppetLearning(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ClientSkillCatalog skills, ushort requested,
        PlayerSkillLearningContext context, ref PlayerSkillLearningAssessment learning, out string? reason)
    {
        reason = null;
        if (services.Variables.GetByClientId(requested) is not { WeaponClassMask: ClientDragonPuppetCatalog.ClassMask,
            DefinitionSelectorRaw: >= 19 and <= 26 }) return true;
        try
        {
            var catalog = services.Variables.DragonPuppet; var definition = catalog.Get(requested);
            var basis = skills.AssessLearning(definition.BaseSkillId, context);
            if (!basis.MeetsKnownConditions || basis.RegisteredRawValue is not { } rank
                || !TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || !runtime!.IsDragonPuppetEnhanced(new(source.ActorId, source.Token), definition.Mode, catalog.Markers))
            { reason = "dragon-puppet-enhanced-base-or-owned-marker-unavailable"; return false; }
            var temporary = context.RegisteredValues.ToDictionary(); temporary[requested] = rank;
            learning = skills.AssessLearning(requested, context with { RegisteredValues = temporary });
            return learning.MeetsKnownConditions;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-puppet-learning-source-unavailable: " + error.Message; return false; }
    }

    public static bool TrySelectDragonPuppetVariant(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, CurrentTargetedSkillDefinition original,
        out CurrentTargetedSkillDefinition selected, out string? reason)
    {
        selected = original; reason = null;
        if (services.Variables.GetForDefinition(original) is not { WeaponClassMask: ClientDragonPuppetCatalog.ClassMask,
            DefinitionSelectorRaw: >= 11 and <= 26 } data) return true;
        try
        {
            var catalog = services.Variables.DragonPuppet; var definition = catalog.Get(data.SkillId);
            if (definition.Enhanced)
            {
                // A hidden form and its ordinary source share one cooldown
                // owner. Its raw variant cooldown must not erase the source CD.
                var basis = services.Definitions.Get(definition.BaseSkillId, original.FormulaKey, out reason);
                if (basis is null) return false;
                selected = original with { CooldownTenths = basis.CooldownTenths };
                return true;
            }
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _))
            { reason = "dragon-puppet-variant-owner-unavailable"; return false; }
            if (!runtime!.IsDragonPuppetEnhanced(new(source.ActorId, source.Token), definition.Mode, catalog.Markers)) return true;
            var variant = services.Definitions.Get(definition.EnhancedSkillId, original.FormulaKey, out reason);
            if (variant is null || original.RegisteredFormulaSelection is not { } formula
                || variant.Kind != original.Kind || variant.WeaponMask != original.WeaponMask
                || variant.TargetMode != original.TargetMode || variant.SpellGroup != original.SpellGroup)
            { reason ??= "dragon-puppet-enhanced-definition-lineage-unavailable"; return false; }
            selected = variant with { RegisteredFormulaSelection = formula with { SkillId = variant.SkillId },
                CooldownTenths = original.CooldownTenths };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-puppet-variant-source-unavailable: " + error.Message; return false; }
    }

    public static bool TryAttachDragonPuppet(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var data = services.Variables.GetForDefinition(profile.Definition);
        if (data is not { WeaponClassMask: ClientDragonPuppetCatalog.ClassMask }) return true;
        try
        {
            var catalog = services.Variables.DragonPuppet;
            if (catalog.Find(data.SkillId) is not { } definition) return true;
            var markers = catalog.Markers; var policy = services.DragonPuppetPolicy ?? catalog.Policy;
            foreach (var id in markers.All)
                if (services.Effects.Programs.Get(id).Program is not { Gaps.Count: 0 })
                { reason = "dragon-puppet-marker-complete-graph-unavailable/" + id; return false; }
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _,
                    selfRoots: profile.Definition.EffectIds.Concat(markers.All).Distinct().ToArray())
                || runtime!.ProfessionResource(new(source.ActorId, source.Token))?.DragonPuppet is not { } state)
            { reason = "dragon-puppet-runtime-owner-unavailable"; return false; }
            var cast = new CandidateDragonPuppetCast(definition, state, markers, policy);
            if (!runtime.CanCastDragonPuppet(new(source.ActorId, source.Token), cast))
            { reason = "dragon-puppet-cast-resource-or-form-unavailable"; return false; }
            result = profile with { ProfessionRuntime = runtime, DragonPuppetCast = cast,
                CooldownOwnerSkillId = definition.IsRelease ? profile.CooldownOwnerSkillId : definition.BaseSkillId };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "dragon-puppet-cast-definition-unavailable: " + error.Message; return false; }
    }
}
