using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    private static bool TryAttachTargetCommand(SharedSceneInstance scene, ScenePlayerLease source,
        PlayerTargetSkillServices services, CurrentUnmodifiedSpellSourceQualification qualification,
        ScenePlayerTargetSkillProfile profile, out ScenePlayerTargetSkillProfile? result, out string? reason)
    {
        result = null; reason = "target-command-root-capability-unqualified";
        var definition = profile.Definition;
        if (!definition.IsActionlessTargetCommand || profile.Preparation is not null || !qualification.State.IsComplete
            || definition.RegisteredFormulaSelection?.Modifiers != qualification.Formula
            || !CandidateSkillTargetCommands.TrySelect(definition, services.Effects.Programs.Get, out var commands)
            || !TryPrepareRuntime(scene, source, services, out var runtime, out var keys)) return false;
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        const string provenance = "Current complete actionless targeted summon command; exact scene owner; single direct root candidate";
        result = profile with
        {
            TargetCommands = new(runtime!, commands, (target, now) =>
            {
                var eligibility = definition.EffectIds.ToDictionary(id => id,
                    _ => new CandidateSpellRootEffectEligibility(true, true, provenance));
                // This pure one-shot command has no lifetime consumers. Keep
                // original root metadata, probability and reference selection;
                // use the common direct branch rather than create a zero-time Buff.
                var applications = CandidatePlayerSpellEffectRoots.CreateRegistered(definition, caster, target,
                    qualification.Duration, eligibility).Select(application => application with
                    {
                        DurationTenths = -1,
                        RootAdmission = application.RootAdmission! with { DurationModifiers = null }
                    }).ToArray();
                return runtime!.PrepareBatch(applications, now);
            }, provenance),
            BuffNotifications = new((batch, _) => CurrentOrdinaryEffectBuffBindings.Resolve(batch,
                transition => keys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster), provenance), provenance)
        };
        reason = null; return true;
    }
}
