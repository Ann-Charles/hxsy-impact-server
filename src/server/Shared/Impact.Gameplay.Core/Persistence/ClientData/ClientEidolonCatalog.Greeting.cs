using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEidolonCatalog
{
    private EidolonSceneGreeting? GetGreeting(uint picture, out string? issue)
    {
        // Current greeting UI14084EBF0 selects action52. Using this greeting
        // at scene birth is an explicit local presentation policy. The native
        // animation's own Motion sound keys supply the voice; no extra audio
        // or subtitle text is invented from unrelated partner columns.
        const ushort greetingAction = 52;
        var motions = new ClientMotionCatalog(resources);
        var model = motions.GetBiology(picture);
        issue = model.Detail ?? $"BiologyList.ini/{picture}: current model link unavailable for greeting.";
        if (model.Definition is not { StaticModelLinkConfirmed: true } linked) return null;
        var actions = resources.GetModelAction(linked.ModelResource!.VirtualPath)?.Lookup.Definition;
        var timeline = motions.Get(linked.ModelKey, greetingAction);
        var ends = timeline.Definition?.Keys.Where(key => key.Name == "end").ToArray();
        issue = $"{linked.ModelKey}/action{greetingAction}: {timeline.Detail ?? "current greeting action/end unavailable"}.";
        if (actions?.FindAction(greetingAction) is null || ends is not { Length: 1 }
            || !float.IsFinite(ends[0].TimeSeconds) || ends[0].TimeSeconds <= 0) return null;
        issue = null;
        return new(greetingAction, TimeSpan.FromSeconds(ends[0].TimeSeconds));
    }
}
