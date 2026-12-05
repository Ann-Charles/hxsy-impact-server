namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    internal Guid? ReadEffectClockGeneration(CombatEffectEntity owner, Guid instance)
        => owners.TryGetValue(owner, out var value) ? value.Clock.ReadGeneration(instance) : null;

    private IEnumerable<CombatEffectEntity> EffectActionParticipants(CandidateEffectWorldAction action)
    {
        if (action.Command is CandidateEffectPeriodicHealthAction { RetiredOwnedSource: { } source }
            && source.Runtime == this && source.Source == action.Caster && source.Target == action.Target
            && source.Instance.Definition.EffectId == ((CandidateEffectPeriodicHealthAction)action.Command).EffectId)
        {
            // Hold the actual live recipient and original player lease. The
            // removed biology is immutable provenance, never a fake runtime
            // owner and never a participant that can be re-created for a tick.
            yield return action.Target;
            yield return new(source.Owner.ActorId, source.Owner.Token);
            yield break;
        }
        yield return action.Caster;
        yield return action.Target;
    }
}
