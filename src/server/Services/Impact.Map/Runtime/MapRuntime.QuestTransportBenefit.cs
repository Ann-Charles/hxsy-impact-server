using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private void ReconcileQuestTransportBenefit(ActorEntry actor, CharacterInitialProfile profile)
    {
        var world = actor.Scene.Definition.World;
        var policy = gameplay!.QuestTransport;
        var effect = policy.BenefitEffect;
        var enabled = policy.Eligible(profile.Level, actor.QuestTransportUnlocked);
        var current = world.CaptureCommittedPlayerEnchants(actor.Lease);
        if (!current.IsComplete || (current.Stacks.GetValueOrDefault(effect) > 0) == enabled) return;
        if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, gameplay.TargetSkills, out var runtime, out var keys))
            throw new InvalidDataException("Quest transport benefit runtime unavailable.");
        var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
        var now = world.ReadSceneElapsed();
        var proposal = enabled ? runtime!.PrepareBatch([new(effect, self, self, profile.Level, 1, -2)], now)
            : runtime!.PrepareRemovals([(self, new[] { effect })], now);
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result,
            transition => keys!.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
            "Current Parameter1200/1201/1204 novice quest transport benefit; map lifetime");
        if (!world.TryCommitCombatEffectState(proposal, bindings))
            throw new InvalidDataException("Quest transport benefit commit rejected.");
    }
}
