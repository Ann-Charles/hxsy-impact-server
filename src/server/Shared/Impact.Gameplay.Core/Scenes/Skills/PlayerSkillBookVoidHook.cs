using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed class PlayerSkillBookVoidHook(uint selector) : IPlayerSkillProfessionHook
{
    public uint Selector => selector;
    public bool TryPrepare(CharacterInitialProfile profile, ClientSpellVariableData variables,
        bool furyOwnerQualified, out int furyDelta)
    {
        furyDelta = 0;
        return ((profile.ClassMask | profile.SecondaryClassMask) & 64) != 0
            && variables.WeaponClassMask == 64 && variables.DefinitionSelectorRaw == selector
            && (selector == 2 && variables.Variables.Count == 1
                && variables.Variables.TryGetValue(0, out var gain) && gain.Count == 1
                && gain[0] is >= 0 and <= short.MaxValue
                || selector == 3 && variables.Variables.Count == 0);
    }
}

public static partial class PlayerSkillExecutionAdapter
{
    // Generated bit37 skills are intentionally absent from ordinary S4480
    // registration. The exact live queue grants one temporary use, with the
    // registered release control's rank; it never modifies learned assets.
    public static bool TryAssessBookVoidLearning(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ClientSkillCatalog skills, ushort requested,
        PlayerSkillLearningContext context, ref PlayerSkillLearningAssessment learning, out string? reason)
    {
        reason = null;
        if (services.Variables.GetByClientId(requested)?.DefinitionSelectorRaw != 3) return true;
        CurrentBookVoidDefinition definition;
        try { definition = services.Variables.BookVoid.Definition; }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "book-void-generation-definition-unavailable: " + error.Message; return false; }
        if (definition.UnresolvedGenerationReason(requested) is { } generationGap)
        { reason = generationGap; return false; }
        if (scene.ReadPlayerBookVoid(source) is not { Skills.Count: > 0 } state
            || state.Skills[^1] != requested || !definition.GeneratedSkills.Contains(requested))
        { reason = "book-void-request-is-not-current-tail"; return false; }
        if (learning.MeetsKnownConditions) return true;
        var controls = definition.ReleaseControls.Select(id => skills.AssessLearning(id, context))
            .Where(value => value.MeetsKnownConditions).ToArray();
        if (controls.Length != 1 || controls[0].RegisteredRawValue is not { } rank)
        { reason = "book-void-release-control-registration-unavailable"; return false; }
        var temporary = context.RegisteredValues.ToDictionary();
        temporary[requested] = rank;
        learning = skills.AssessLearning(requested, context with { RegisteredValues = temporary });
        if (!learning.MeetsKnownConditions)
        { reason = $"book-void-temporary-skill-learning-{learning.Status}"; return false; }
        return true;
    }

    public static bool TryAttachBookVoid(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, ScenePlayerTargetSkillProfile profile,
        out ScenePlayerTargetSkillProfile result, out string? reason)
    {
        result = profile; reason = null;
        var variables = services.Variables.GetForDefinition(profile.Definition);
        if (variables?.DefinitionSelectorRaw is not (2 or 3)) return true;
        if (!TryPrepareRuntime(scene, source, services, out var runtime, out _)
            || runtime!.ProfessionResource(new(source.ActorId, source.Token)) is not { } resource
            || (resource.ClassMask & 64) == 0)
        { reason = "book-void-resource-owner-unavailable"; return false; }
        CurrentBookVoidDefinition definition;
        try { definition = services.Variables.BookVoid.Definition; }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = "book-void-generation-definition-unavailable: " + error.Message; return false; }
        var cast = new CandidateBookVoidCast(variables.DefinitionSelectorRaw, variables.First(0) ?? 0,
            profile.Definition.SkillId, resource.BookVoid.Revision, definition);
        if (cast.Selector == 3 && definition.UnresolvedGenerationReason(cast.SkillId) is { } generationGap)
        { reason = generationGap; return false; }
        if (cast.Selector == 3 && (resource.BookVoid.Skills.Count == 0 || resource.BookVoid.Skills[^1] != cast.SkillId))
        { reason = "book-void-request-is-not-current-tail"; return false; }
        result = profile with { ProfessionRuntime = runtime, BookVoidCast = cast };
        return true;
    }
}
