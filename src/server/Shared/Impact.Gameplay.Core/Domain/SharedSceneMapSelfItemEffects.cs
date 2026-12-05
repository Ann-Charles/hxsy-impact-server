using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public SceneMapPreparedEffects PrepareMapSelfItemEffectBatch(SceneMapActionReservation reservation,
        CandidateCombatEffectRuntime runtime, IReadOnlyList<CandidateCombatEffectApplication> applications,
        Func<CandidateEffectBatchResult, IReadOnlyList<CurrentEffectBuffBinding>> resolveBindings,
        bool requireItemControls = true, bool sceneEventsPersisted = true)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                var proposal = runtime.PrepareBatch(applications, elapsed);
                return PrepareMapSelfItemEffects(reservation, proposal, resolveBindings(proposal.Result), requireItemControls, sceneEventsPersisted);
            }
        });

    public SceneMapPreparedEffects PrepareMapSelfItemEffects(SceneMapActionReservation reservation,
        CandidateEffectBatchProposal proposal, IReadOnlyList<CurrentEffectBuffBinding> bindings,
        bool requireItemControls = true, bool sceneEventsPersisted = true)
        => reservation.Inspect(() =>
        {
            lock (gate)
            {
                RequireNoHealthTransaction();
                var self = new CombatEffectEntity(reservation.Source.ActorId, reservation.Source.Token);
                if (!TryPlayer(reservation.Source, out var player) || !player.Actor.IsAlive
                    || requireItemControls && (!player.CombatControls.IsComplete
                        || player.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoItem) != 0)
                    || !proposal.CanCommit || proposal.Result.Transitions.Any(change => change.Owner != self)
                    || proposal.Result.Outcomes.Any(outcome => !outcome.Accepted || outcome.Suppressed
                        || outcome.Application.Caster != self || outcome.Application.Target != self
                        || !outcome.Application.PersistSelfEffect)
                    || proposal.Result.WorldActions.Any(action => action.Caster != self || action.Target != self)
                    || !ValidateCombatEffectControlProposal(proposal))
                    throw new InvalidDataException("self-item-complete-owned-effect-cut-unavailable");
                if (!sceneEventsPersisted) RetainMapCombatEffectProduction(reservation, proposal);
                return PrepareMapEffectBatch(reservation, proposal, bindings, sceneEventsPersisted);
            }
        });

    public void ValidateMapSelfItemEffects(SceneMapPreparedEffects effects) => ValidateMapEffectBatch(effects);
    public void InstallMapSelfItemEffects(SceneMapPreparedEffects effects) => InstallMapEffectBatch(effects);
}
