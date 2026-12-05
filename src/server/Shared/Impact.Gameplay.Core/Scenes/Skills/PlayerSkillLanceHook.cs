using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillLanceHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 16384) != 0
            && variables.WeaponClassMask == 16384 && variables.DefinitionSelectorRaw == selector
            && variables.Variables.Count == 4 && variables.Variables.All(pair => pair.Key <= 3 && pair.Value.Count == 1);
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAssessLanceLearning(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ClientSkillCatalog skills, ushort requested,
        PlayerSkillLearningContext context, ref PlayerSkillLearningAssessment learning, out string? reason)
    {
        reason = null;
        if (services.Variables.GetByClientId(requested) is not { WeaponClassMask: 16384, DefinitionSelectorRaw: 27 }) return true;
        try
        {
            var catalog = services.Variables.Lance;
            var definition = catalog.Get(requested);
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || runtime!.ReadLanceCharges(new(source.ActorId, source.Token), definition.Markers) is not { } state
                || state.First != definition.FirstRequired || state.Second != definition.SecondRequired)
            { reason = "lance-release-marker-combination-unavailable"; return false; }
            // Only a positively registered current selector28 controller may
            // lend its rank to one of its exact current choices. Hidden release
            // definitions are never permanently added to the learned vector.
            var controllers = context.RegisteredValues.Where(pair => pair.Value != 0
                && services.Variables.GetByClientId(pair.Key)?.DefinitionSelectorRaw == 28)
                .Where(pair => catalog.ReleaseChoices(pair.Key).Contains(requested))
                .Select(pair => skills.AssessLearning(pair.Key, context)).Where(value => value.MeetsKnownConditions).ToArray();
            if (controllers.Length != 1 || controllers[0].RegisteredRawValue is not { } rank)
            { reason = "lance-release-controller-registration-unavailable"; return false; }
            var temporary = context.RegisteredValues.ToDictionary(); temporary[requested] = rank;
            learning = skills.AssessLearning(requested, context with { RegisteredValues = temporary });
            return learning.MeetsKnownConditions;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "lance-release-definition-unavailable: " + error.Message; return false; }
    }

    public static bool TryAttachLance(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables is not { WeaponClassMask: 16384, DefinitionSelectorRaw: 10 or 27 }) return true;
        try
        {
            var definition = services.Variables.Lance.Get(variables.SkillId);
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || runtime!.ReadLanceCharges(new(source.ActorId, source.Token), definition.Markers) is not { } charges)
            { reason = "lance-marker-runtime-owner-unavailable"; return false; }
            result = profile with { ProfessionRuntime = runtime, LanceCast = new(definition, charges) };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "lance-cast-definition-unavailable: " + error.Message; return false; }
    }
}
