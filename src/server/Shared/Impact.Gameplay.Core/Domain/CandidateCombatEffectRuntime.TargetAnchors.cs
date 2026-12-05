namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private void ExecuteAnchoredTargetChild(Work work, CandidateEffectTargetChildCommand command,
        CombatEffectEntity caster, CombatEffectEntity target, ushort level, TimeSpan now, CandidateCombatEffectInstance? parent)
    {
        var scope = command.TargetAnchor!;
        if (parent is null || publishingScene is not SharedSceneInstance scene || work.PersistSelfEffect)
            throw new Gap("linked-target-anchor-transient-parent-and-scene-required");
        var leaf = scope.ProjectLeaf(parent.Definition.EffectId, command);
        var recipients = scene.SelectLinkedTargetAnchorRecipients(scope, command, caster, target)
            ?? throw new Gap("linked-target-anchor-current-recipients-unavailable");
        foreach (var recipient in recipients)
        {
            if (!work.Owners.ContainsKey(recipient)) throw new Gap("linked-target-anchor-recipient-not-registered");
            if (command.InclusiveProbability is { } probability && Draw(100) > probability) continue;
            // Preserve the actual7004 source, probability, literal rank and
            // positive child duration. Only this fully proven immediate graph
            // folds into the same Work; ordinary area-child queues are intact.
            _ = Apply(work, command.ChildId, caster, recipient, command.InheritLevel ? level : (ushort)1,
                1, command.DurationTenths, now, programOverride: leaf);
        }
    }
}
