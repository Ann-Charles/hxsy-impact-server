using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillResonanceStringHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        if (((profile.ClassMask | profile.SecondaryClassMask) & ClientResonanceStringCatalog.ClassMask) == 0
            || variables.WeaponClassMask != ClientResonanceStringCatalog.ClassMask || variables.DefinitionSelectorRaw != selector)
            return false;
        return selector == 10 && variables.Variables.Count == 1 && variables.First(0) is >= 1 and <= 3
            && variables.Variables.Values.All(value => value.Count == 1)
            || selector == 27 && variables.Variables.Count == 3 && Enumerable.Range(0, 3).All(key =>
                variables.Variables.GetValueOrDefault((ushort)key) is [{ } note] && note is >= 1 and <= 3);
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryAssessResonanceLearning(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ClientSkillCatalog skills, ushort requested,
        PlayerSkillLearningContext context, ref PlayerSkillLearningAssessment learning, out string? reason)
    {
        reason = null;
        if (services.Variables.GetByClientId(requested) is not
            { WeaponClassMask: ClientResonanceStringCatalog.ClassMask, DefinitionSelectorRaw: 27 }) return true;
        try
        {
            var definition = services.Variables.Resonance.Get(requested);
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || runtime!.ProfessionResource(new(source.ActorId, source.Token))?.Resonance is not { } state
                || !state.Notes.SequenceEqual(definition.Notes))
            { reason = "resonance-release-note-pattern-unavailable"; return false; }
            var controls = services.Variables.Resonance.ReleaseControllers(requested)
                .Select(id => skills.AssessLearning(id, context)).Where(value => value.MeetsKnownConditions).ToArray();
            if (controls.Length != 1 || controls[0].RegisteredRawValue is not { } rank)
            { reason = "resonance-release-controller-registration-unavailable"; return false; }
            var temporary = context.RegisteredValues.ToDictionary(); temporary[requested] = rank;
            learning = skills.AssessLearning(requested, context with { RegisteredValues = temporary });
            return learning.MeetsKnownConditions;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "resonance-release-definition-unavailable: " + error.Message; return false; }
    }

    public static bool TryAttachResonance(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        if (services.Variables.GetForDefinition(profile.Definition) is not
            { WeaponClassMask: ClientResonanceStringCatalog.ClassMask, DefinitionSelectorRaw: 10 or 27 } data) return true;
        try
        {
            var definition = services.Variables.Resonance.Get(data.SkillId);
            if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
                || runtime!.ProfessionResource(new(source.ActorId, source.Token))?.Resonance is not { } state)
            { reason = "resonance-runtime-owner-unavailable"; return false; }
            var cast = new CandidateResonanceCast(definition, state);
            if (!runtime.CanCastResonance(new(source.ActorId, source.Token), cast))
            { reason = "resonance-cast-resource-unavailable"; return false; }
            result = profile with { ProfessionRuntime = runtime, ResonanceCast = cast };
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "resonance-cast-definition-unavailable: " + error.Message; return false; }
    }
}
